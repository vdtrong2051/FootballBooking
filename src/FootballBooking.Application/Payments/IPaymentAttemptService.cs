using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Application.Payments;

public sealed record PaymentAttemptDto(Guid Id, Guid BookingId, string BookingCode,
    PaymentMethod Method, long Amount, string RequestCode, PaymentAttemptStatus Status,
    DateTimeOffset ExpiresAtUtc, DateTimeOffset CreatedAtUtc,
    string? ExternalReference, long? ReportedAmount, string? Note = null, BookingStatus? BookingStatus = null)
{
    public static PaymentAttemptDto From(PaymentAttempt x, string bookingCode, BookingStatus? bookingStatus = null)
        => new(x.Id, x.BookingId, bookingCode, x.Method, x.Amount, x.RequestCode, x.Status, x.ExpiresAtUtc,
            x.CreatedAtUtc, x.ExternalReference, x.ReportedAmount, x.Note, bookingStatus);

    /// <summary>The transfer note to look for on the bank statement; null when no transfer is involved.</summary>
    public string? TransferContent => Method is PaymentMethod.VietQr or PaymentMethod.BankTransfer
        ? VietQrInstructions.TransferContent(BookingCode) : null;
}

public sealed record PaymentAttemptResult(bool Succeeded, string? Error, PaymentAttemptDto? Attempt)
{
    public static PaymentAttemptResult Fail(string error) => new(false, error, null);
    public static PaymentAttemptResult Ok(PaymentAttemptDto attempt) => new(true, null, attempt);
}

public interface IPaymentAttemptService
{
    Task<PaymentAttemptResult> StartAsync(Guid bookingId, PaymentMethod method, CancellationToken ct = default);
    /// <summary>The customer says the transfer is done: hold the field while staff check the bank.</summary>
    Task<PaymentAttemptResult> ReportTransferAsync(Guid bookingId, CancellationToken ct = default);
    Task<IReadOnlyList<PaymentAttemptDto>> ListForBookingAsync(Guid bookingId, CancellationToken ct = default);
    Task<IReadOnlyList<PaymentAttemptDto>> ListRecentAsync(int count = 100, CancellationToken ct = default);
    Task<PaymentAttemptResult> ConfirmAsync(Guid attemptId, string reference, long receivedAmount, Guid? actorId, CancellationToken ct = default);
}
