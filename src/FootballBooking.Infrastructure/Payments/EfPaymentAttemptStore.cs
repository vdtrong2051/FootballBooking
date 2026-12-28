using FootballBooking.Application.Bookings;
using FootballBooking.Application.Payments;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;
using FootballBooking.Infrastructure.Bookings;
using FootballBooking.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Infrastructure.Payments;

public sealed class EfPaymentAttemptStore(ApplicationDbContext dbContext)
    : EfBookingWorkStore(dbContext), IPaymentAttemptStore
{
    public Task<Booking?> GetBookingWithPaymentsAsync(Guid bookingId, CancellationToken ct)
        => Db.Bookings.Include(x => x.Payments).FirstOrDefaultAsync(x => x.Id == bookingId, ct);

    public Task<PaymentAttempt?> FindAttemptSnapshotAsync(Guid attemptId, CancellationToken ct)
        => Db.PaymentAttempts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == attemptId, ct);

    public Task<PaymentAttempt?> GetAttemptAsync(Guid attemptId, CancellationToken ct)
        => Db.PaymentAttempts.FirstOrDefaultAsync(x => x.Id == attemptId, ct);

    public async Task<IReadOnlyList<PaymentAttempt>> ListAttemptsForUpdateAsync(Guid bookingId, CancellationToken ct)
        => await Db.PaymentAttempts.Where(x => x.BookingId == bookingId)
            .OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct);

    public async Task<IReadOnlyList<PaymentAttempt>> ListLatestAttemptsAsync(Guid bookingId, int take, CancellationToken ct)
        => await Db.PaymentAttempts.AsNoTracking().Where(x => x.BookingId == bookingId)
            .OrderByDescending(x => x.CreatedAtUtc).Take(take).ToListAsync(ct);

    public async Task<IReadOnlyList<(PaymentAttempt Attempt, string BookingCode, BookingStatus BookingStatus)>> ListRecentAttemptsAsync(int take, CancellationToken ct)
    {
        var paged = await ListRecentAttemptsPagedAsync(1, take, ct);
        return paged.Items;
    }

    public async Task<PagedResult<(PaymentAttempt Attempt, string BookingCode, BookingStatus BookingStatus)>> ListRecentAttemptsPagedAsync(int page, int pageSize, CancellationToken ct)
    {
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var safePage = Math.Max(1, page);
        var query =
            from attempt in Db.PaymentAttempts.AsNoTracking()
            join booking in Db.Bookings.AsNoTracking() on attempt.BookingId equals booking.Id
            select new { Attempt = attempt, booking.BookingCode, booking.Status };

        var total = await query.CountAsync(ct);
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)safeSize));
        var effectivePage = Math.Min(safePage, totalPages);

        var rows = await query
            .OrderByDescending(x => x.Attempt.Status == PaymentAttemptStatus.TransferReported
                || x.Attempt.Status == PaymentAttemptStatus.RefundPending
                || x.Attempt.Status == PaymentAttemptStatus.NeedsReconciliation)
            .ThenByDescending(x => x.Attempt.CreatedAtUtc)
            .ThenByDescending(x => x.Attempt.Id)
            .Skip((effectivePage - 1) * safeSize)
            .Take(safeSize)
            .ToListAsync(ct);

        return new PagedResult<(PaymentAttempt Attempt, string BookingCode, BookingStatus BookingStatus)>(
            rows.Select(x => (x.Attempt, x.BookingCode, x.Status)).ToArray(),
            effectivePage,
            safeSize,
            total);
    }

    public async Task<IReadOnlyList<PaymentAttempt>> ListOverdueTransfersAsync(DateTimeOffset now, CancellationToken ct)
        => await (
            from attempt in Db.PaymentAttempts.AsNoTracking()
            join booking in Db.Bookings.AsNoTracking() on attempt.BookingId equals booking.Id
            where attempt.Status == PaymentAttemptStatus.TransferReported
                && (attempt.ExpiresAtUtc <= now || booking.Status != BookingStatus.PendingPayment)
            select attempt).ToListAsync(ct);

    public async Task<bool> IsReferenceUsedAsync(string reference, Guid exceptAttemptId, CancellationToken ct)
        => await Db.PaymentAttempts.AnyAsync(x => x.Id != exceptAttemptId && x.ExternalReference == reference, ct)
            || await Db.Payments.AnyAsync(x => x.TransactionCode == reference && x.Status == PaymentRecordStatus.Succeeded, ct);

    public void AddAttempt(PaymentAttempt attempt) => Db.PaymentAttempts.Add(attempt);

    public void AddPayment(PaymentRecord payment) => Db.Payments.Add(payment);
}
