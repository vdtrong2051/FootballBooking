using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Application.Payments;

/// <summary>Where a booking stands from the customer's point of view.</summary>
public enum PaymentStage
{
    ChooseMethod = 1,
    AwaitingPayment = 2,
    AwaitingConfirmation = 3,
    Confirmed = 4,
    HoldExpired = 5,
    Cancelled = 6,
    RefundPending = 7,
    Refunded = 8,
    TransferNotFound = 9
}

public sealed record PaymentProgress(PaymentStage Stage, PaymentAttemptDto? Attempt)
{
    /// <summary>Changes whenever an open checkout page has something new to show.</summary>
    public string Token => $"{Stage}-{Attempt?.Status}";

    /// <param name="attempts">Newest first.</param>
    public static PaymentProgress Of(BookingStatus status, DateTimeOffset? holdExpiresAtUtc,
        IReadOnlyList<PaymentAttemptDto> attempts, DateTimeOffset now)
    {
        if (status is BookingStatus.Confirmed or BookingStatus.CheckedIn or BookingStatus.InProgress
            or BookingStatus.Completed or BookingStatus.NoShow)
            return new(PaymentStage.Confirmed, attempts.FirstOrDefault());

        var held = status == BookingStatus.PendingPayment && holdExpiresAtUtc > now;
        foreach (var attempt in attempts)
        {
            // An overdue report counts as a refund at once, even before staff open their page.
            PaymentStage? stage = attempt.Status switch
            {
                PaymentAttemptStatus.TransferReported => held && attempt.ExpiresAtUtc > now
                    ? PaymentStage.AwaitingConfirmation : PaymentStage.RefundPending,
                PaymentAttemptStatus.RefundPending or PaymentAttemptStatus.NeedsReconciliation => PaymentStage.RefundPending,
                PaymentAttemptStatus.Refunded => PaymentStage.Refunded,
                PaymentAttemptStatus.TransferNotFound => PaymentStage.TransferNotFound,
                _ => null
            };
            if (stage is not null) return new(stage.Value, attempt);
        }

        var latest = attempts.FirstOrDefault();
        if (held)
            return latest is { Status: PaymentAttemptStatus.Pending } && latest.ExpiresAtUtc > now
                ? new(PaymentStage.AwaitingPayment, latest) : new(PaymentStage.ChooseMethod, latest);
        return new(status == BookingStatus.Cancelled ? PaymentStage.Cancelled : PaymentStage.HoldExpired, latest);
    }
}
