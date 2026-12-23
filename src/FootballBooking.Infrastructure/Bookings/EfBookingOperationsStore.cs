using FootballBooking.Application.Bookings;
using FootballBooking.Domain.Bookings;
using FootballBooking.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Infrastructure.Bookings;

public sealed class EfBookingOperationsStore(ApplicationDbContext dbContext)
    : EfBookingWorkStore(dbContext), IBookingOperationsStore
{
    public Task<BookingSession?> GetSessionAsync(Guid bookingId, CancellationToken ct)
        => Db.BookingSessions.FirstOrDefaultAsync(x => x.BookingId == bookingId, ct);

    public void AddSession(BookingSession session) => Db.BookingSessions.Add(session);

    public void AddExtraCharge(BookingExtraCharge charge) => Db.BookingExtraCharges.Add(charge);
}
