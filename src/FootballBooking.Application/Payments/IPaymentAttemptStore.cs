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
    Task<bool> IsReferenceUsedAsync(string reference, Guid exceptAttemptId, CancellationToken ct);
    void AddAttempt(PaymentAttempt attempt);
    void AddPayment(PaymentRecord payment);
}
