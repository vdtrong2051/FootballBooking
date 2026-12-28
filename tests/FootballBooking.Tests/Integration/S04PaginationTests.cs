using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Fields;
using FootballBooking.Domain.Payments;
using FootballBooking.Infrastructure.Bookings;
using FootballBooking.Infrastructure.Identity;
using FootballBooking.Infrastructure.Payments;

namespace FootballBooking.Tests.Integration;

public sealed class S04PaginationTests
{
    [Fact]
    public async Task LargeHistories_AreBoundedStableAndRestrictedToTheCustomer()
    {
        await using var db = await MySqlTestDatabase.CreateCleanContextAsync();
        var now = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        var owner = new ApplicationUser { Id = Guid.NewGuid(), UserName = "a@example.com", Email = "a@example.com", FullName = "Khách A", CreatedAtUtc = now, UpdatedAtUtc = now };
        var other = new ApplicationUser { Id = Guid.NewGuid(), UserName = "b@example.com", Email = "b@example.com", FullName = "Khách B", CreatedAtUtc = now, UpdatedAtUtc = now };
        var fields = Enumerable.Range(0, 2).Select(i => new Field(Guid.NewGuid(), $"F{i}", $"Sân {i}", $"san-{i}",
            "5", null, null, null, null, 60, 30, FieldStatus.Active, now)).ToArray();
        db.Users.AddRange(owner, other);
        db.Fields.AddRange(fields);
        var ownerIds = new HashSet<Guid>();
        for (var i = 0; i < 150; i++)
        {
            var customer = i < 125 ? owner : other;
            var booking = new Booking(Guid.NewGuid(), $"S04-PAGE-{i:D3}", fields[i % 2].Id,
                new DateOnly(2026, 11, 1).AddDays(i / 2), 1080, 1140, customer.FullName, "0990000001", "0990000001",
                null, customer.Id, null, BookingSource.CustomerAccount, BookingStatus.Completed, PaymentStatus.Unpaid,
                100000, 0, 0, 100000, null, now, null);
            booking.RecordPayment(PaymentRecordType.Payment, PaymentMethod.Cash, 100000,
                PaymentRecordStatus.Succeeded, null, null, null, now);
            db.Bookings.Add(booking);
            db.PaymentAttempts.Add(new PaymentAttempt(Guid.NewGuid(), booking.Id, PaymentMethod.BankTransfer, 100000,
                $"S04-ATTEMPT-{i:D3}", now.AddMinutes(5), now));
            if (customer.Id == owner.Id) ownerIds.Add(booking.Id);
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var bookings = new EfBookingStore(db);
        var payments = new EfCustomerPaymentHistory(db);
        var attempts = new EfPaymentAttemptStore(db);
        foreach (var size in new[] { 20, 50, 80, 100 })
        {
            var adminIds = new List<Guid>();
            var customerIds = new List<Guid>();
            var attemptIds = new List<Guid>();
            var ledgerIds = new List<Guid>();
            for (var page = 1; page <= (150 + size - 1) / size; page++)
            {
                var admin = await bookings.ListBookingsPagedAsync(null, null, null, page, size, default);
                var recent = await attempts.ListRecentAttemptsPagedAsync(page, size, default);
                Assert.Equal(150, admin.TotalCount);
                Assert.Equal(150, recent.TotalCount);
                Assert.InRange(admin.Items.Count, 1, size);
                Assert.InRange(recent.Items.Count, 1, size);
                adminIds.AddRange(admin.Items.Select(x => x.Id));
                attemptIds.AddRange(recent.Items.Select(x => x.Attempt.Id));
            }
            for (var page = 1; page <= (125 + size - 1) / size; page++)
            {
                var history = await payments.GetPagedAsync(owner.Id, page, page, size);
                var customer = await bookings.ListCustomerBookingsPagedAsync(owner.Id, page, size, default);
                Assert.Equal(125, customer.TotalCount);
                Assert.Equal(125, history.LedgerTotalCount);
                Assert.Equal(125, history.AttemptsTotalCount);
                Assert.InRange(history.ReceivedPayments.Count, 1, size);
                Assert.InRange(history.Attempts.Count, 1, size);
                Assert.All(history.ReceivedPayments, x => Assert.Contains(x.BookingId, ownerIds));
                Assert.All(history.Attempts, x => Assert.Contains(x.BookingId, ownerIds));
                customerIds.AddRange(customer.Items.Select(x => x.Id));
                ledgerIds.AddRange(history.ReceivedPayments.Select(x => x.BookingId));
            }
            Assert.Equal(150, adminIds.Distinct().Count());
            Assert.Equal(150, attemptIds.Distinct().Count());
            Assert.Equal(125, customerIds.Distinct().Count());
            Assert.True(ownerIds.SetEquals(customerIds));
            Assert.True(ownerIds.SetEquals(ledgerIds));
            var first = await bookings.ListCustomerBookingsPagedAsync(owner.Id, -1, size, default);
            var last = await bookings.ListCustomerBookingsPagedAsync(owner.Id, int.MaxValue, size, default);
            Assert.Equal(1, first.Page);
            Assert.Equal(last.TotalPages, last.Page);
            Assert.Equal(customerIds.Take(size), first.Items.Select(x => x.Id));
        }
        var empty = await payments.GetPagedAsync(Guid.NewGuid(), 1, 1, 20);
        Assert.Empty(empty.ReceivedPayments);
        Assert.Empty(empty.Attempts);
        var filtered = await bookings.ListBookingsPagedAsync(new DateOnly(2026, 11, 1), fields[0].Id,
            BookingStatus.Completed, 1, 20, default);
        Assert.Equal(1, filtered.TotalCount);
    }
}
