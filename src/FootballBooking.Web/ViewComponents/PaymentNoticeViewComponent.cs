using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Payments;
using FootballBooking.Web.ViewModels.Payments;
using Microsoft.AspNetCore.Mvc;

namespace FootballBooking.Web.ViewComponents;

/// <summary>Shows the deposit's progress on pages other than the checkout. Read-only.</summary>
public sealed class PaymentNoticeViewComponent(IPaymentAttemptService attempts, ISystemClock clock) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(BookingDetailDto booking)
    {
        var history = await attempts.ListForBookingAsync(booking.Id, HttpContext.RequestAborted);
        var progress = PaymentProgress.Of(booking.Status, booking.ExpiresAtUtc, history, clock.UtcNow);
        return PaymentNoticeViewModel.For(booking, progress) is { } notice ? View(notice) : Content(string.Empty);
    }
}
