using FootballBooking.Application.Bookings;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Application.Payments;

public interface IPaymentAttemptStore : IBookingWorkStore
{
    Task<Booking?> GetBookingWithPaymentsAsync(Guid bookingId, CancellationToken ct);
    Task<PaymentAttempt?> FindAttemptSnapshotAsync(Guid attemptId, CancellationToken ct);
    Task<PaymentAttempt?> GetAttemptAsync(Guid attemptId, CancellationToken ct);
    Task<IReadOnlyList<PaymentAttempt>> ListAttemptsForUpdateAsync(Guid bookingId, CancellationToken ct);
    Task<IReadOnlyList<PaymentAttempt>> ListLatestAttemptsAsync(Guid bookingId, int take, CancellationToken ct);
    Task<IReadOnlyList<(PaymentAttempt Attempt, string BookingCode)>> ListRecentAttemptsAsync(int take, CancellationToken ct);
    Task<PagedResult<(PaymentAttempt Attempt, string BookingCode)>> ListRecentAttemptsPagedAsync(int page, int pageSize, CancellationToken ct)
        => ListRecentAttemptsPagedDefaultAsync(page, pageSize, ct);
    Task<bool> IsReferenceUsedAsync(string reference, Guid exceptAttemptId, CancellationToken ct);
    void AddAttempt(PaymentAttempt attempt);
    void AddPayment(PaymentRecord payment);

    private async Task<PagedResult<(PaymentAttempt Attempt, string BookingCode)>> ListRecentAttemptsPagedDefaultAsync(int page, int pageSize, CancellationToken ct)
    {
        var all = await ListRecentAttemptsAsync(200, ct);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var safePage = Math.Max(1, page);
        return new PagedResult<(PaymentAttempt Attempt, string BookingCode)>(all.Skip((safePage - 1) * safeSize).Take(safeSize).ToArray(), safePage, safeSize, all.Count);
    }
}
