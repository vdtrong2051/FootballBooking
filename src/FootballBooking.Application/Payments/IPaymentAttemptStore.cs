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
    /// <summary>Attempts staff still have to act on come first, then the newest.</summary>
    Task<IReadOnlyList<(PaymentAttempt Attempt, string BookingCode, BookingStatus BookingStatus)>> ListRecentAttemptsAsync(int take, CancellationToken ct);
    Task<PagedResult<(PaymentAttempt Attempt, string BookingCode, BookingStatus BookingStatus)>> ListRecentAttemptsPagedAsync(int page, int pageSize, CancellationToken ct)
        => ListRecentAttemptsPagedDefaultAsync(page, pageSize, ct);
    /// <summary>Reported transfers past their deadline, or whose booking was cancelled meanwhile.</summary>
    Task<IReadOnlyList<PaymentAttempt>> ListOverdueTransfersAsync(DateTimeOffset now, CancellationToken ct);
    Task<bool> IsReferenceUsedAsync(string reference, Guid exceptAttemptId, CancellationToken ct);
    void AddAttempt(PaymentAttempt attempt);
    void AddPayment(PaymentRecord payment);

    private async Task<PagedResult<(PaymentAttempt Attempt, string BookingCode, BookingStatus BookingStatus)>> ListRecentAttemptsPagedDefaultAsync(int page, int pageSize, CancellationToken ct)
    {
        var all = await ListRecentAttemptsAsync(200, ct);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var safePage = Math.Max(1, page);
        return new PagedResult<(PaymentAttempt Attempt, string BookingCode, BookingStatus BookingStatus)>(all.Skip((safePage - 1) * safeSize).Take(safeSize).ToArray(), safePage, safeSize, all.Count);
    }
}
