using FootballBooking.Application.Bookings;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Fields;
using FootballBooking.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Infrastructure.Bookings;

public abstract class EfBookingWorkStore(ApplicationDbContext dbContext) : IBookingWorkStore
{
    protected ApplicationDbContext Db { get; } = dbContext;

    public Task<Booking?> FindBookingSnapshotAsync(Guid bookingId, CancellationToken ct)
        => Db.Bookings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == bookingId, ct);

    public Task<Booking?> GetBookingAsync(Guid bookingId, CancellationToken ct)
        => Db.Bookings.FirstOrDefaultAsync(x => x.Id == bookingId, ct);

    public async Task<IReadOnlyList<Booking>> ListOtherBookingsAsync(Guid fieldId, DateOnly date,
        Guid exceptBookingId, CancellationToken ct)
        => await Db.Bookings.AsNoTracking()
            .Where(x => x.FieldId == fieldId && x.BookingDate == date && x.Id != exceptBookingId)
            .ToListAsync(ct);

    public Task<Field?> GetFieldScheduleAsync(Guid fieldId, CancellationToken ct)
        => Db.Fields.AsNoTracking()
            .Include(x => x.Zone).Include(x => x.OperatingHours).Include(x => x.Blocks)
            .FirstOrDefaultAsync(x => x.Id == fieldId, ct);

    public Task SaveChangesAsync(CancellationToken ct) => Db.SaveChangesAsync(ct);
}
