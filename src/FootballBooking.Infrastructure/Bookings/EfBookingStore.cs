using FootballBooking.Application.Bookings;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Fields;
using FootballBooking.Domain.Payments;
using FootballBooking.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Infrastructure.Bookings;

public sealed class EfBookingStore(ApplicationDbContext dbContext) : IBookingStore
{
    public Task<Field?> GetFieldForBookingAsync(Guid fieldId, CancellationToken cancellationToken)
        => QueryField()
            .FirstOrDefaultAsync(field => field.Id == fieldId, cancellationToken);

    public Task<Field?> GetFieldForBookingBySlugAsync(string slug, CancellationToken cancellationToken)
        => QueryField()
            .FirstOrDefaultAsync(field => field.Slug == slug, cancellationToken);

    public async Task<IReadOnlyList<ServiceItem>> ListActiveServicesAsync(CancellationToken cancellationToken)
        => await dbContext.Services
            .AsNoTracking()
            .Where(service => service.IsActive)
            .OrderBy(service => service.SortOrder)
            .ThenBy(service => service.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ServiceItem>> ListServicesAsync(CancellationToken cancellationToken)
        => await dbContext.Services
            .AsNoTracking()
            .OrderBy(service => service.SortOrder)
            .ThenBy(service => service.Name)
            .ToListAsync(cancellationToken);

    public Task<ServiceItem?> GetServiceAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.Services.FirstOrDefaultAsync(service => service.Id == id, cancellationToken);

    public Task<ServiceItem?> GetServiceByCodeAsync(string code, CancellationToken cancellationToken)
        => dbContext.Services.FirstOrDefaultAsync(service => service.Code == code.Trim().ToUpper(), cancellationToken);

    public async Task<IReadOnlyList<PromoCode>> ListPromotionsAsync(CancellationToken cancellationToken)
    {
        var promotions = await dbContext.PromoCodes
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return promotions
            .OrderByDescending(promotion => promotion.StartsAtUtc)
            .ThenBy(promotion => promotion.Code)
            .ToArray();
    }

    public Task<PromoCode?> GetPromotionAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.PromoCodes.FirstOrDefaultAsync(promotion => promotion.Id == id, cancellationToken);

    public Task<PromoCode?> GetPromotionByCodeAsync(string code, CancellationToken cancellationToken)
        => dbContext.PromoCodes.FirstOrDefaultAsync(promotion => promotion.Code == code.Trim().ToUpper(), cancellationToken);

    public Task<int> CountPromotionUsagesAsync(Guid promoCodeId, string? phoneNormalized, CancellationToken cancellationToken)
    {
        var query = dbContext.PromoCodeUsages.Where(usage => usage.PromoCodeId == promoCodeId);
        if (!string.IsNullOrWhiteSpace(phoneNormalized))
        {
            query = query.Where(usage => usage.CustomerPhoneNormalized == phoneNormalized);
        }

        return query.CountAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Booking>> ListBookingsForFieldDateAsync(Guid fieldId, DateOnly bookingDate, CancellationToken cancellationToken)
        => await dbContext.Bookings
            .Where(booking => booking.FieldId == fieldId && booking.BookingDate == bookingDate)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BookingSummaryDto>> ListBookingsAsync(DateOnly? bookingDate, Guid? fieldId, BookingStatus? status, CancellationToken cancellationToken)
    {
        var paged = await ListBookingsPagedAsync(bookingDate, fieldId, status, 1, 100, cancellationToken);
        return paged.Items;
    }

    public async Task<PagedResult<BookingSummaryDto>> ListBookingsPagedAsync(DateOnly? bookingDate, Guid? fieldId, BookingStatus? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var safePage = Math.Max(1, page);

        var query = dbContext.Bookings
            .AsNoTracking()
            .Include(booking => booking.Field)
            .AsQueryable();

        if (bookingDate is not null)
        {
            query = query.Where(booking => booking.BookingDate == bookingDate.Value);
        }

        if (fieldId is not null)
        {
            query = query.Where(booking => booking.FieldId == fieldId.Value);
        }

        if (status is not null)
        {
            query = query.Where(booking => booking.Status == status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)safeSize));
        var effectivePage = Math.Min(safePage, totalPages);

        var bookings = await query
            .OrderByDescending(booking => booking.BookingDate)
            .ThenBy(booking => booking.StartMinute)
            .ThenBy(booking => booking.BookingCode)
            .Skip((effectivePage - 1) * safeSize)
            .Take(safeSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<BookingSummaryDto>(bookings.Select(ToSummaryDto).ToArray(), effectivePage, safeSize, totalCount);
    }

    public async Task<IReadOnlyList<BookingSummaryDto>> ListCustomerBookingsAsync(Guid customerUserId, string? customerPhoneNormalized, CancellationToken cancellationToken)
    {
        var paged = await ListCustomerBookingsPagedAsync(customerUserId, 1, 50, cancellationToken);
        return paged.Items;
    }

    public async Task<PagedResult<BookingSummaryDto>> ListCustomerBookingsPagedAsync(Guid customerUserId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var safePage = Math.Max(1, page);

        var query = dbContext.Bookings
            .AsNoTracking()
            .Include(booking => booking.Field)
            .Where(booking => booking.CustomerUserId == customerUserId);

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)safeSize));
        var effectivePage = Math.Min(safePage, totalPages);

        var bookings = await query
            .OrderByDescending(booking => booking.BookingDate)
            .ThenByDescending(booking => booking.StartMinute)
            .ThenByDescending(booking => booking.CreatedAtUtc)
            .ThenByDescending(booking => booking.Id)
            .Skip((effectivePage - 1) * safeSize)
            .Take(safeSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<BookingSummaryDto>(bookings.Select(ToSummaryDto).ToArray(), effectivePage, safeSize, totalCount);
    }

    public async Task<IReadOnlyList<BookingSummaryDto>> ListScheduleWorkBookingsAsync(DateOnly fromDate, DateOnly toDateExclusive, Guid? fieldId, BookingStatus? status, CancellationToken cancellationToken)
    {
        var query = dbContext.Bookings
            .AsNoTracking()
            .Include(booking => booking.Field)
            .Where(booking => booking.BookingDate >= fromDate && booking.BookingDate < toDateExclusive)
            .Where(booking => booking.Status == BookingStatus.PendingPayment
                || booking.Status == BookingStatus.Confirmed
                || booking.Status == BookingStatus.CheckedIn
                || booking.Status == BookingStatus.InProgress);

        if (fieldId is not null)
        {
            query = query.Where(booking => booking.FieldId == fieldId.Value);
        }

        if (status is not null)
        {
            query = query.Where(booking => booking.Status == status.Value);
        }

        var bookings = await query
            .OrderBy(booking => booking.BookingDate)
            .ThenBy(booking => booking.StartMinute)
            .Take(200)
            .ToListAsync(cancellationToken);

        return bookings.Select(ToSummaryDto).ToArray();
    }

    public async Task<IReadOnlyList<BookingSummaryDto>> ListScheduleBookingsAsync(DateOnly startDate, DateOnly endDateExclusive, Guid? fieldId, CancellationToken cancellationToken)
    {
        var query = dbContext.Bookings
            .AsNoTracking()
            .Include(booking => booking.Field)
            .Where(booking => booking.BookingDate >= startDate && booking.BookingDate < endDateExclusive)
            .AsQueryable();

        if (fieldId is not null)
        {
            query = query.Where(booking => booking.FieldId == fieldId.Value);
        }

        var bookings = await query
            .OrderBy(booking => booking.BookingDate)
            .ThenBy(booking => booking.StartMinute)
            .ToListAsync(cancellationToken);

        return bookings.Select(ToSummaryDto).ToArray();
    }

    public async Task<IReadOnlyList<ScheduleBlockDto>> ListScheduleBlocksAsync(DateOnly startDate, DateOnly endDateExclusive, Guid? fieldId, CancellationToken cancellationToken)
    {
        var query = dbContext.FieldBlocks
            .AsNoTracking()
            .Include(block => block.Field)
            .Where(block => block.BlockDate >= startDate && block.BlockDate < endDateExclusive)
            .AsQueryable();

        if (fieldId is not null)
        {
            query = query.Where(block => block.FieldId == fieldId.Value);
        }

        var blocks = await query
            .OrderBy(block => block.BlockDate)
            .ThenBy(block => block.StartMinute)
            .ToListAsync(cancellationToken);

        return blocks
            .Select(block => new ScheduleBlockDto(block.Id, block.FieldId, block.Field.Name, block.BlockDate, block.StartMinute, block.EndMinute, block.Reason))
            .ToArray();
    }

    public async Task<BookingDetailDto?> GetBookingDetailByCodeAsync(string bookingCode, CancellationToken cancellationToken)
    {
        var booking = await QueryBookingDetail()
            .FirstOrDefaultAsync(booking => booking.BookingCode == bookingCode, cancellationToken);

        return booking is null ? null : ToDetailDto(booking);
    }

    public async Task<BookingDetailDto?> GetBookingDetailByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var booking = await QueryBookingDetail()
            .FirstOrDefaultAsync(booking => booking.Id == id, cancellationToken);

        return booking is null ? null : ToDetailDto(booking);
    }

    public Task<Booking?> GetBookingForUpdateAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.Bookings.FirstOrDefaultAsync(booking => booking.Id == id, cancellationToken);

    public Task<Booking?> GetBookingForPaymentAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.Bookings
            .Include(booking => booking.ServiceLines)
            .Include(booking => booking.Payments)
            .FirstOrDefaultAsync(booking => booking.Id == id, cancellationToken);

    public async Task AddServiceAsync(ServiceItem service, CancellationToken cancellationToken)
        => await dbContext.Services.AddAsync(service, cancellationToken);

    public async Task AddPromotionAsync(PromoCode promotion, CancellationToken cancellationToken)
        => await dbContext.PromoCodes.AddAsync(promotion, cancellationToken);

    public async Task AddBookingAsync(Booking booking, CancellationToken cancellationToken)
        => await dbContext.Bookings.AddAsync(booking, cancellationToken);

    public async Task<IReadOnlyList<PaymentAttempt>> ListOpenPaymentAttemptsAsync(Guid bookingId, CancellationToken cancellationToken)
        => await dbContext.PaymentAttempts
            .Where(attempt => attempt.BookingId == bookingId
                && (attempt.Status == PaymentAttemptStatus.Pending || attempt.Status == PaymentAttemptStatus.TransferReported))
            .OrderByDescending(attempt => attempt.CreatedAtUtc).ToListAsync(cancellationToken);

    public async Task AddPaymentAsync(PaymentRecord payment, CancellationToken cancellationToken)
        => await dbContext.Payments.AddAsync(payment, cancellationToken);

    public async Task AddPromotionUsageAsync(PromoCodeUsage usage, CancellationToken cancellationToken)
        => await dbContext.PromoCodeUsages.AddAsync(usage, cancellationToken);

    public Task<bool> BookingCodeExistsAsync(string bookingCode, CancellationToken cancellationToken)
        => dbContext.Bookings.AnyAsync(booking => booking.BookingCode == bookingCode, cancellationToken);

    public Task<bool> SuccessfulPaymentReferenceExistsAsync(string transactionCode, CancellationToken cancellationToken)
        => dbContext.Payments.AnyAsync(payment => payment.TransactionCode == transactionCode
            && payment.Status == PaymentRecordStatus.Succeeded, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);

    private IQueryable<Field> QueryField()
        => dbContext.Fields
            .Include(field => field.Zone)
            .Include(field => field.OperatingHours)
            .Include(field => field.Blocks)
            .Include(field => field.PricingRules);

    private IQueryable<Booking> QueryBookingDetail()
        => dbContext.Bookings
            .AsNoTracking()
            .Include(booking => booking.Field)
            .ThenInclude(field => field.PricingRules)
            .Include(booking => booking.ServiceLines)
            .Include(booking => booking.Payments)
            .Include(booking => booking.Session)
            .Include(booking => booking.ExtraCharges)
            .AsSplitQuery();

    private static BookingSummaryDto ToSummaryDto(Booking booking)
        => new(
            booking.Id,
            booking.BookingCode,
            booking.Field.Name,
            booking.BookingDate,
            booking.StartMinute,
            booking.EndMinute,
            booking.CustomerName,
            booking.CustomerPhone,
            booking.Status,
            booking.PaymentStatus,
            booking.TotalAmount,
            booking.CreatedAtUtc,
            booking.FieldId);

    private static BookingDetailDto ToDetailDto(Booking booking)
        => new(
            booking.Id,
            booking.BookingCode,
            booking.FieldId,
            booking.Field.Name,
            booking.Field.Slug,
            booking.BookingDate,
            booking.StartMinute,
            booking.EndMinute,
            booking.CustomerName,
            booking.CustomerPhone,
            booking.CustomerEmail,
            booking.Source,
            booking.Status,
            booking.PaymentStatus,
            booking.CourtAmount,
            booking.ServiceAmount,
            booking.DiscountAmount,
            booking.CancellationFeeAmount,
            booking.RefundedAmount,
            booking.TotalAmount,
            booking.PaidAmount,
            booking.PromoCodeSnapshot,
            booking.CancellationReason,
            booking.ExpiresAtUtc,
            booking.Note,
            booking.CreatedAtUtc,
            [],
            booking.ServiceLines
                .OrderBy(line => line.ServiceNameSnapshot)
                .Select(line => new BookingServiceLineDto(line.ServiceCodeSnapshot, line.ServiceNameSnapshot, line.UnitNameSnapshot, line.UnitPrice, line.Quantity, line.LineTotal))
                .ToArray(),
            booking.Payments
                .OrderByDescending(payment => payment.CreatedAtUtc)
                .Select(payment => new PaymentRecordDto(payment.Id, payment.PaymentType, payment.Method, payment.Amount, payment.Status, payment.TransactionCode, payment.Note, payment.ProcessedAtUtc, payment.CreatedAtUtc))
                .ToArray(),
            booking.CustomerUserId,
            booking.Session is null ? null : new BookingSessionDto(
                booking.Session.OriginalEndMinute, booking.Session.EffectiveEndMinute,
                booking.Session.CheckedInAtUtc, booking.Session.CheckedInByName,
                booking.Session.CheckedInByRole, booking.Session.StartedAtUtc,
                booking.Session.StartedByName, booking.Session.StartedByRole,
                booking.Session.EndedAtUtc, booking.Session.EndedByName,
                booking.Session.EndedByRole, booking.Session.OvertimeMinutes,
                booking.Session.BilledOvertimeMinutes, booking.Session.OvertimeAmount,
                booking.Session.OvertimeRatePerHour, booking.Session.GraceMinutes,
                booking.Session.BillingStepMinutes),
            booking.ExtraCharges.OrderBy(x => x.CreatedAtUtc)
                .Select(x => new BookingExtraChargeDto(x.Id, x.Kind, x.FromMinute,
                    x.ToMinute, x.BilledMinutes, x.Amount, x.Note, x.CreatedAtUtc))
                .ToArray());
}
