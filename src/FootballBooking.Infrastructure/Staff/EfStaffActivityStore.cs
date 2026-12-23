using FootballBooking.Application.Staff;
using FootballBooking.Domain.Bookings;
using FootballBooking.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Infrastructure.Staff;

public sealed class EfStaffActivityStore(ApplicationDbContext db) : IStaffActivityStore
{
    public async Task<IReadOnlyList<Booking>> ListStaffCreatedBookingsAsync(DateOnly from, DateOnly to, CancellationToken ct)
        => await db.Bookings.AsNoTracking()
            .Where(x => x.BookingDate >= from && x.BookingDate <= to && x.CreatedByUserId != null)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PaymentRecord>> ListSuccessfulRecordedPaymentsAsync(CancellationToken ct)
        => await db.Payments.AsNoTracking()
            .Where(x => x.RecordedByUserId != null
                && x.Status == PaymentRecordStatus.Succeeded
                && x.PaymentType == PaymentRecordType.Payment)
            .ToListAsync(ct);
}
