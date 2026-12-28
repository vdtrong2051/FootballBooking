using FootballBooking.Application.Payments;
using FootballBooking.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Infrastructure.Payments;

public sealed class EfCustomerPaymentHistory(ApplicationDbContext db) : ICustomerPaymentHistory
{
    public Task<CustomerPaymentHistory> GetAsync(Guid customerUserId, CancellationToken ct = default)
        => GetPagedAsync(customerUserId, 1, 1, 80, ct);

    public async Task<CustomerPaymentHistory> GetPagedAsync(Guid customerUserId, int ledgerPage, int attemptsPage, int pageSize, CancellationToken ct = default)
    {
        var safeSize = Math.Clamp(pageSize, 1, 100);
        var ledgerQuery =
            from payment in db.Payments.AsNoTracking()
            join booking in db.Bookings.AsNoTracking() on payment.BookingId equals booking.Id
            where booking.CustomerUserId == customerUserId
            select new { payment, booking.BookingCode };

        var ledgerTotal = await ledgerQuery.CountAsync(ct);
        var ledgerPages = Math.Max(1, (int)Math.Ceiling(ledgerTotal / (double)safeSize));
        var safeLedgerPage = Math.Clamp(ledgerPage, 1, ledgerPages);

        var ledger = await ledgerQuery
            .OrderByDescending(x => x.payment.CreatedAtUtc)
            .ThenByDescending(x => x.payment.Id)
            .Skip((safeLedgerPage - 1) * safeSize)
            .Take(safeSize)
            .Select(x => new CustomerPaymentLedgerRow(x.BookingCode, x.payment.BookingId,
                x.payment.PaymentType, x.payment.Method, x.payment.Amount, x.payment.Status,
                x.payment.TransactionCode, x.payment.CreatedAtUtc))
            .ToListAsync(ct);

        var attemptsQuery =
            from attempt in db.PaymentAttempts.AsNoTracking()
            join booking in db.Bookings.AsNoTracking() on attempt.BookingId equals booking.Id
            where booking.CustomerUserId == customerUserId
            select new { attempt, booking.BookingCode };

        var attemptsTotal = await attemptsQuery.CountAsync(ct);
        var attemptsPages = Math.Max(1, (int)Math.Ceiling(attemptsTotal / (double)safeSize));
        var safeAttemptsPage = Math.Clamp(attemptsPage, 1, attemptsPages);

        var attempts = await attemptsQuery
            .OrderByDescending(x => x.attempt.CreatedAtUtc)
            .ThenByDescending(x => x.attempt.Id)
            .Skip((safeAttemptsPage - 1) * safeSize)
            .Take(safeSize)
            .Select(x => new CustomerPaymentAttemptRow(x.BookingCode, x.attempt.BookingId,
                x.attempt.Method, x.attempt.Amount, x.attempt.Status,
                x.attempt.RequestCode, x.attempt.CreatedAtUtc))
            .ToListAsync(ct);

        return new CustomerPaymentHistory(ledger, attempts, safeLedgerPage, ledgerTotal, safeAttemptsPage, attemptsTotal, safeSize);
    }
}
