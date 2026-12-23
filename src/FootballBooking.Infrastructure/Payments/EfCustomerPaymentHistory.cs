using FootballBooking.Application.Payments;
using FootballBooking.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Infrastructure.Payments;

public sealed class EfCustomerPaymentHistory(ApplicationDbContext db) : ICustomerPaymentHistory
{
    public async Task<CustomerPaymentHistory> GetAsync(Guid customerUserId, CancellationToken ct = default)
    {
        var ledger = await (
            from payment in db.Payments.AsNoTracking()
            join booking in db.Bookings.AsNoTracking() on payment.BookingId equals booking.Id
            where booking.CustomerUserId == customerUserId
            orderby payment.CreatedAtUtc descending
            select new CustomerPaymentLedgerRow(booking.BookingCode, booking.Id,
                payment.PaymentType, payment.Method, payment.Amount, payment.Status,
                payment.TransactionCode, payment.CreatedAtUtc))
            .Take(80).ToListAsync(ct);
        var attempts = await (
            from attempt in db.PaymentAttempts.AsNoTracking()
            join booking in db.Bookings.AsNoTracking() on attempt.BookingId equals booking.Id
            where booking.CustomerUserId == customerUserId
            orderby attempt.CreatedAtUtc descending
            select new CustomerPaymentAttemptRow(booking.BookingCode, booking.Id,
                attempt.Method, attempt.Amount, attempt.Status,
                attempt.RequestCode, attempt.CreatedAtUtc))
            .Take(80).ToListAsync(ct);
        return new CustomerPaymentHistory(ledger, attempts);
    }
}
