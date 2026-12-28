namespace FootballBooking.Application.Payments;

/// <summary>
/// Returning deposits that no longer pay for a booking. The site cannot move money: staff transfer it
/// back in their banking app, then record it here.
/// </summary>
public interface ITransferRefundService
{
    /// <summary>Turns reported transfers that staff did not confirm in time into refunds and frees their fields.</summary>
    Task ProcessOverdueAsync(CancellationToken ct = default);

    /// <summary>Where the customer wants the money sent.</summary>
    Task<PaymentAttemptResult> SetRefundAccountAsync(Guid bookingId, string? bankName, string? accountNumber,
        string? accountName, CancellationToken ct = default);

    Task<PaymentAttemptResult> CompleteAsync(Guid attemptId, string? refundReference, long amount, Guid? actorId, CancellationToken ct = default);

    /// <summary>Staff found no money in the bank account, so there is nothing to return.</summary>
    Task<PaymentAttemptResult> CloseAsNotReceivedAsync(Guid attemptId, Guid? actorId, CancellationToken ct = default);
}
