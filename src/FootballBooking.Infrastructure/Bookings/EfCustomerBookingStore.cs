using FootballBooking.Application.Bookings;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;
using FootballBooking.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Infrastructure.Bookings;

public sealed class EfCustomerBookingStore(ApplicationDbContext dbContext)
    : EfBookingWorkStore(dbContext), ICustomerBookingStore
{
    public Task<int> CountReschedulesAsync(Guid bookingId, CancellationToken ct)
        => Db.BookingRescheduleHistory.CountAsync(x => x.BookingId == bookingId, ct);

    public async Task<IReadOnlyList<PaymentAttempt>> ListPendingPaymentAttemptsAsync(Guid bookingId, CancellationToken ct)
        => await Db.PaymentAttempts
            .Where(x => x.BookingId == bookingId && x.Status == PaymentAttemptStatus.Pending)
            .ToListAsync(ct);

    public void AddRescheduleHistory(BookingRescheduleHistory history) => Db.BookingRescheduleHistory.Add(history);

    public Task<RecurringBookingSeries?> FindSeriesAsync(Guid seriesId, CancellationToken ct)
        => Db.RecurringBookingSeries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == seriesId, ct);

    public async Task<IReadOnlyList<RecurringBookingSeries>> ListSeriesAsync(Guid customerUserId, int take, CancellationToken ct)
        => await Db.RecurringBookingSeries.AsNoTracking()
            .Where(x => x.CustomerUserId == customerUserId)
            .OrderByDescending(x => x.CreatedAtUtc).Take(take).ToListAsync(ct);

    public async Task<IReadOnlyList<RecurringBookingOccurrence>> ListOccurrencesAsync(Guid seriesId, CancellationToken ct)
        => await Db.RecurringBookingOccurrences.AsNoTracking()
            .Where(x => x.SeriesId == seriesId).OrderBy(x => x.BookingDate).ToListAsync(ct);

    // Joins instead of Guid[].Contains: the MySQL provider throws on Guid collection parameters.
    public async Task<IReadOnlyList<RecurringBookingOccurrence>> ListCustomerOccurrencesAsync(Guid customerUserId, CancellationToken ct)
        => await (
            from occurrence in Db.RecurringBookingOccurrences.AsNoTracking()
            join series in Db.RecurringBookingSeries.AsNoTracking() on occurrence.SeriesId equals series.Id
            where series.CustomerUserId == customerUserId
            select occurrence).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, string>> GetSeriesBookingCodesAsync(Guid seriesId, CancellationToken ct)
        => await (
            from occurrence in Db.RecurringBookingOccurrences.AsNoTracking()
            join booking in Db.Bookings.AsNoTracking() on occurrence.BookingId equals (Guid?)booking.Id
            where occurrence.SeriesId == seriesId
            select new { booking.Id, booking.BookingCode })
            .ToDictionaryAsync(x => x.Id, x => x.BookingCode, ct);

    public void AddSeries(RecurringBookingSeries series) => Db.RecurringBookingSeries.Add(series);

    public void AddOccurrence(RecurringBookingOccurrence occurrence) => Db.RecurringBookingOccurrences.Add(occurrence);
}
