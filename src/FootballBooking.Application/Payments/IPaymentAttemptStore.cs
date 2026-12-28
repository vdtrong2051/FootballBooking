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
    /// <summary>Reported transfers past their deadline, or whose booking was cancelled meanwhile.</summary>
    Task<IReadOnlyList<PaymentAttempt>> ListOverdueTransfersAsync(DateTimeOffset now, CancellationToken ct);
    Task<bool> IsReferenceUsedAsync(string reference, Guid exceptAttemptId, CancellationToken ct);
    void AddAttempt(PaymentAttempt attempt);
    void AddPayment(PaymentRecord payment);
}
