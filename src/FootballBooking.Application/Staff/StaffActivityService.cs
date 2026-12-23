using FootballBooking.Domain.Bookings;

namespace FootballBooking.Application.Staff;

public sealed record StaffMonthlyActivity(int HandledBookings, long HandledRevenue);

public interface IStaffActivityStore
{
    Task<IReadOnlyList<Booking>> ListStaffCreatedBookingsAsync(DateOnly from, DateOnly to, CancellationToken ct);
    Task<IReadOnlyList<PaymentRecord>> ListSuccessfulRecordedPaymentsAsync(CancellationToken ct);
}

public interface IStaffActivityService
{
    Task<IReadOnlyDictionary<Guid, StaffMonthlyActivity>> GetMonthlyActivityAsync(
        IReadOnlyCollection<Guid> staffIds, DateOnly monthStart, CancellationToken ct = default);
}

/// <summary>Figures behind payroll commission.</summary>
public sealed class StaffActivityService(IStaffActivityStore store) : IStaffActivityService
{
    public async Task<IReadOnlyDictionary<Guid, StaffMonthlyActivity>> GetMonthlyActivityAsync(
        IReadOnlyCollection<Guid> staffIds, DateOnly monthStart, CancellationToken ct = default)
    {
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var bookings = await store.ListStaffCreatedBookingsAsync(monthStart, monthEnd, ct);
        var payments = (await store.ListSuccessfulRecordedPaymentsAsync(ct))
            .Where(payment =>
            {
                var recordedDate = DateOnly.FromDateTime((payment.ProcessedAtUtc ?? payment.CreatedAtUtc).UtcDateTime);
                return recordedDate >= monthStart && recordedDate <= monthEnd;
            })
            .ToArray();

        return staffIds.Distinct().ToDictionary(id => id, id =>
        {
            var handledBookingRevenue = bookings
                .Where(booking => booking.CreatedByUserId == id && booking.Status != BookingStatus.Cancelled)
                .Sum(booking => booking.PaidAmount);
            var handledPaymentRevenue = payments
                .Where(payment => payment.RecordedByUserId == id)
                .Sum(payment => payment.Amount);
            return new StaffMonthlyActivity(
                bookings.Count(booking => booking.CreatedByUserId == id),
                Math.Max(handledBookingRevenue, handledPaymentRevenue));
        });
    }
}
