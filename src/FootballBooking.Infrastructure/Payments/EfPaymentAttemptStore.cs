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
        var rows = await (
            from attempt in Db.PaymentAttempts.AsNoTracking()
            join booking in Db.Bookings.AsNoTracking() on attempt.BookingId equals booking.Id
            orderby attempt.Status == PaymentAttemptStatus.TransferReported
                || attempt.Status == PaymentAttemptStatus.RefundPending
                || attempt.Status == PaymentAttemptStatus.NeedsReconciliation descending, attempt.CreatedAtUtc descending
            select new { Attempt = attempt, booking.BookingCode, booking.Status })
            .Take(take).ToListAsync(ct);
        return rows.Select(x => (x.Attempt, x.BookingCode, x.Status)).ToArray();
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
