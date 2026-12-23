using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Fields;

namespace FootballBooking.Application.Bookings;

public interface IBookingOperationsStore : IBookingWorkStore
{
    Task<BookingSession?> GetSessionAsync(Guid bookingId, CancellationToken ct);
    Task<Field?> GetFieldScheduleAsync(Guid fieldId, CancellationToken ct);
    void AddSession(BookingSession session);
    void AddExtraCharge(BookingExtraCharge charge);
}
