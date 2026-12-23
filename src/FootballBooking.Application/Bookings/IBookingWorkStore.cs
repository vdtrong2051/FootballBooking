using FootballBooking.Domain.Bookings;

namespace FootballBooking.Application.Bookings;

/// <summary>Booking access shared by the workflows that run under the field/day write lock.</summary>
public interface IBookingWorkStore
{
    /// <summary>Read-only copy of the booking as currently stored.</summary>
    Task<Booking?> FindBookingSnapshotAsync(Guid bookingId, CancellationToken ct);

    /// <summary>Booking whose changes are persisted by <see cref="SaveChangesAsync"/>.</summary>
    Task<Booking?> GetBookingAsync(Guid bookingId, CancellationToken ct);

    /// <summary>Read-only list of the other bookings on the same field and day.</summary>
    Task<IReadOnlyList<Booking>> ListOtherBookingsAsync(Guid fieldId, DateOnly date, Guid exceptBookingId, CancellationToken ct);

    Task SaveChangesAsync(CancellationToken ct);
}
