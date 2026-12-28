using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Application.Payments;

public sealed record CustomerPaymentLedgerRow(string BookingCode, Guid BookingId,
    PaymentRecordType PaymentType, PaymentMethod Method, long Amount, PaymentRecordStatus Status,
    string? TransactionCode, DateTimeOffset CreatedAtUtc);

public sealed record CustomerPaymentAttemptRow(string BookingCode, Guid BookingId,
    PaymentMethod Method, long Amount, PaymentAttemptStatus Status,
    string RequestCode, DateTimeOffset CreatedAtUtc);

public sealed record CustomerPaymentHistory(
    IReadOnlyList<CustomerPaymentLedgerRow> ReceivedPayments,
    IReadOnlyList<CustomerPaymentAttemptRow> Attempts,
    int LedgerPage = 1,
    int LedgerTotalCount = 0,
    int AttemptsPage = 1,
    int AttemptsTotalCount = 0,
    int PageSize = 20);

public interface ICustomerPaymentHistory
{
    /// <summary>Only bookings owned by this account; guest bookings are never matched by phone.</summary>
    Task<CustomerPaymentHistory> GetAsync(Guid customerUserId, CancellationToken ct = default);

    Task<CustomerPaymentHistory> GetPagedAsync(Guid customerUserId, int ledgerPage, int attemptsPage, int pageSize, CancellationToken ct = default)
        => GetAsync(customerUserId, ct);
}
