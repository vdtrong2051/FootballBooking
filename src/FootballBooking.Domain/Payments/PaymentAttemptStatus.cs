namespace FootballBooking.Domain.Payments;

public enum PaymentAttemptStatus
{
    Pending = 1,
    Succeeded = 2,
    Failed = 3,
    Expired = 4,
    NeedsReconciliation = 5,
    Cancelled = 6,
    /// <summary>The customer says the transfer was made; staff have not checked the bank yet.</summary>
    TransferReported = 7,
    /// <summary>The booking was lost before staff confirmed; the money has to go back.</summary>
    RefundPending = 8,
    Refunded = 9,
    /// <summary>Staff checked the bank: there is no money to return.</summary>
    TransferNotFound = 10
}
