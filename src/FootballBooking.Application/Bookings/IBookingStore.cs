using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Fields;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Application.Bookings;

public interface IBookingStore
{
    Task<Field?> GetFieldForBookingAsync(Guid fieldId, CancellationToken cancellationToken);
    Task<Field?> GetFieldForBookingBySlugAsync(string slug, CancellationToken cancellationToken);
    Task<IReadOnlyList<ServiceItem>> ListActiveServicesAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<ServiceItem>> ListServicesAsync(CancellationToken cancellationToken);
    Task<ServiceItem?> GetServiceAsync(Guid id, CancellationToken cancellationToken);
    Task<ServiceItem?> GetServiceByCodeAsync(string code, CancellationToken cancellationToken);
    Task<IReadOnlyList<PromoCode>> ListPromotionsAsync(CancellationToken cancellationToken);
    Task<PromoCode?> GetPromotionAsync(Guid id, CancellationToken cancellationToken);
    Task<PromoCode?> GetPromotionByCodeAsync(string code, CancellationToken cancellationToken);
    Task<int> CountPromotionUsagesAsync(Guid promoCodeId, string? phoneNormalized, CancellationToken cancellationToken);
    Task<IReadOnlyList<Booking>> ListBookingsForFieldDateAsync(Guid fieldId, DateOnly bookingDate, CancellationToken cancellationToken);
    Task<IReadOnlyList<BookingSummaryDto>> ListBookingsAsync(DateOnly? bookingDate, Guid? fieldId, BookingStatus? status, CancellationToken cancellationToken);
    Task<PagedResult<BookingSummaryDto>> ListBookingsPagedAsync(DateOnly? bookingDate, Guid? fieldId, BookingStatus? status, int page, int pageSize, CancellationToken cancellationToken)
        => ListBookingsPagedDefaultAsync(bookingDate, fieldId, status, page, pageSize, cancellationToken);
    Task<IReadOnlyList<BookingSummaryDto>> ListCustomerBookingsAsync(Guid customerUserId, string? customerPhoneNormalized, CancellationToken cancellationToken);
    Task<PagedResult<BookingSummaryDto>> ListCustomerBookingsPagedAsync(Guid customerUserId, int page, int pageSize, CancellationToken cancellationToken)
        => ListCustomerBookingsPagedDefaultAsync(customerUserId, page, pageSize, cancellationToken);
    Task<IReadOnlyList<BookingSummaryDto>> ListScheduleWorkBookingsAsync(DateOnly fromDate, DateOnly toDateExclusive, Guid? fieldId, BookingStatus? status, CancellationToken cancellationToken)
        => ListScheduleBookingsAsync(fromDate, toDateExclusive, fieldId, cancellationToken);
    Task<IReadOnlyList<BookingSummaryDto>> ListScheduleBookingsAsync(DateOnly startDate, DateOnly endDateExclusive, Guid? fieldId, CancellationToken cancellationToken);

    private async Task<PagedResult<BookingSummaryDto>> ListBookingsPagedDefaultAsync(DateOnly? bookingDate, Guid? fieldId, BookingStatus? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        var all = await ListBookingsAsync(bookingDate, fieldId, status, cancellationToken);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var safePage = Math.Max(1, page);
        return new PagedResult<BookingSummaryDto>(all.Skip((safePage - 1) * safeSize).Take(safeSize).ToArray(), safePage, safeSize, all.Count);
    }

    private async Task<PagedResult<BookingSummaryDto>> ListCustomerBookingsPagedDefaultAsync(Guid customerUserId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var all = await ListCustomerBookingsAsync(customerUserId, null, cancellationToken);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var safePage = Math.Max(1, page);
        return new PagedResult<BookingSummaryDto>(all.Skip((safePage - 1) * safeSize).Take(safeSize).ToArray(), safePage, safeSize, all.Count);
    }
    Task<IReadOnlyList<ScheduleBlockDto>> ListScheduleBlocksAsync(DateOnly startDate, DateOnly endDateExclusive, Guid? fieldId, CancellationToken cancellationToken);
    Task<BookingDetailDto?> GetBookingDetailByCodeAsync(string bookingCode, CancellationToken cancellationToken);
    Task<BookingDetailDto?> GetBookingDetailByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<Booking?> GetBookingForUpdateAsync(Guid id, CancellationToken cancellationToken);
    Task<Booking?> GetBookingForPaymentAsync(Guid id, CancellationToken cancellationToken);
    Task AddServiceAsync(ServiceItem service, CancellationToken cancellationToken);
    Task AddPromotionAsync(PromoCode promotion, CancellationToken cancellationToken);
    Task AddBookingAsync(Booking booking, CancellationToken cancellationToken);
    /// <summary>Payment instructions still waiting for money, newest first.</summary>
    Task<IReadOnlyList<PaymentAttempt>> ListOpenPaymentAttemptsAsync(Guid bookingId, CancellationToken cancellationToken);
    Task AddPaymentAsync(PaymentRecord payment, CancellationToken cancellationToken);
    Task AddPromotionUsageAsync(PromoCodeUsage usage, CancellationToken cancellationToken);
    Task<bool> BookingCodeExistsAsync(string bookingCode, CancellationToken cancellationToken);
    Task<bool> SuccessfulPaymentReferenceExistsAsync(string transactionCode, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
