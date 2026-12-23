using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Fields;
using FootballBooking.Domain.Payments;

namespace FootballBooking.Application.Bookings;

public interface ICustomerBookingStore : IBookingWorkStore
{
    Task<Field?> GetFieldScheduleAsync(Guid fieldId, CancellationToken ct);
    Task<int> CountReschedulesAsync(Guid bookingId, CancellationToken ct);
    Task<IReadOnlyList<PaymentAttempt>> ListPendingPaymentAttemptsAsync(Guid bookingId, CancellationToken ct);
    void AddRescheduleHistory(BookingRescheduleHistory history);

    Task<RecurringBookingSeries?> FindSeriesAsync(Guid seriesId, CancellationToken ct);
    Task<IReadOnlyList<RecurringBookingSeries>> ListSeriesAsync(Guid customerUserId, int take, CancellationToken ct);
    Task<IReadOnlyList<RecurringBookingOccurrence>> ListOccurrencesAsync(Guid seriesId, CancellationToken ct);
    Task<IReadOnlyList<RecurringBookingOccurrence>> ListCustomerOccurrencesAsync(Guid customerUserId, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, string>> GetSeriesBookingCodesAsync(Guid seriesId, CancellationToken ct);
    void AddSeries(RecurringBookingSeries series);
    void AddOccurrence(RecurringBookingOccurrence occurrence);
}
