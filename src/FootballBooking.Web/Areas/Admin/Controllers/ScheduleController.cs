using System.Globalization;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Formatting;
using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Fields;
using FootballBooking.Domain.Bookings;
using FootballBooking.Web.ViewModels.Bookings;
using FootballBooking.Web.ViewModels.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FootballBooking.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Route("admin/schedule")]
[Authorize(Policy = "CanManageSchedule")]
public sealed class ScheduleController(IBookingService bookingService, IFieldService fieldService, ISystemClock clock) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(
        Guid? fieldId = null,
        BookingStatus? status = null,
        string? date = null,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Lịch sân";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItemViewModel>
        {
            new("Quản trị", "/admin/dashboard"),
            new("Lịch sân")
        };

        var businessNow = VietnameseDisplay.BusinessTime(clock.UtcNow);
        var today = DateOnly.FromDateTime(businessNow.DateTime);
        var currentMinute = businessNow.Hour * 60 + businessNow.Minute;
        var selectedDate = ParseIsoDate(date) ?? today;

        // Bounded operational window (yesterday through next 14 days) — avoids scanning entire DB.
        var workBookings = await bookingService.ListScheduleWorkBookingsAsync(
            today.AddDays(-1), today.AddDays(15), fieldId, status, cancellationToken);
        var (workItems, totalActionable) = BuildWorkItems(workBookings, today, currentMinute);
        ViewData["TotalActionableWorkItems"] = totalActionable;

        return View(new AdminScheduleViewModel
        {
            FieldId = fieldId,
            Status = status,
            InitialDateText = selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Fields = await fieldService.ListAdminFieldsAsync(cancellationToken),
            WorkItems = workItems
        });
    }

    [HttpGet("/admin/api/schedule/events")]
    public async Task<IActionResult> Events(
        string? start,
        string? end,
        Guid? fieldId = null,
        BookingStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var startDate = ParseIsoDate(start) ?? VietnameseDisplay.BusinessDate(clock.UtcNow);
        var endDate = ParseIsoDate(end) ?? startDate.AddDays(7);
        if (endDate <= startDate) endDate = startDate.AddDays(1);
        var events = await bookingService.ListScheduleEventsAsync(startDate, endDate, fieldId, status, cancellationToken);

        return Json(events.Select(scheduleEvent => new
        {
            id = scheduleEvent.Id,
            title = scheduleEvent.Title,
            start = ToLocalIso(scheduleEvent.EventDate, scheduleEvent.StartMinute),
            end = ToLocalIso(scheduleEvent.EventDate, scheduleEvent.EndMinute),
            url = string.IsNullOrWhiteSpace(scheduleEvent.Url) ? null : scheduleEvent.Url,
            display = scheduleEvent.IsBackground ? "background" : "auto",
            classNames = new[] { $"fb-calendar-event-{scheduleEvent.Tone}" },
            backgroundColor = scheduleEvent.IsBackground ? "#e2e8f0" : null,
            borderColor = scheduleEvent.IsBackground ? "#cbd5e1" : null,
            extendedProps = new
            {
                fieldId = scheduleEvent.FieldId,
                fieldName = scheduleEvent.FieldName,
                bookingCode = scheduleEvent.BookingCode,
                customerPhone = scheduleEvent.CustomerPhone,
                paymentStatusLabel = scheduleEvent.PaymentStatusLabel,
                status = scheduleEvent.Status is null ? null : BookingLabels.Status(scheduleEvent.Status.Value),
                description = scheduleEvent.Description
            }
        }));
    }

    private static DateOnly? ParseIsoDate(string? value)
        => DateOnly.TryParseExact(value?.Length >= 10 ? value[..10] : value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    private static string ToLocalIso(DateOnly date, int minute)
        => date.ToDateTime(TimeOnly.MinValue).AddMinutes(minute).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    public static (IReadOnlyList<AdminScheduleWorkItemViewModel> Items, int TotalActionable) BuildWorkItems(
        IReadOnlyList<BookingSummaryDto> bookings,
        DateOnly today,
        int currentMinute)
    {
        var pendingDeposit = bookings
            .Where(booking => booking.Status == BookingStatus.PendingPayment)
            .OrderBy(booking => booking.BookingDate)
            .ThenBy(booking => booking.StartMinute)
            .ToArray();

        var unpaidActive = bookings
            .Where(booking =>
                (booking.Status is BookingStatus.Confirmed or BookingStatus.CheckedIn or BookingStatus.InProgress)
                && booking.PaymentStatus != PaymentStatus.Paid)
            .OrderBy(booking => booking.BookingDate)
            .ThenBy(booking => booking.StartMinute)
            .ToArray();

        var upcomingTodayOrTomorrow = bookings
            .Where(booking => booking.Status is BookingStatus.Confirmed or BookingStatus.CheckedIn)
            .Where(booking => (booking.BookingDate == today && booking.StartMinute >= currentMinute)
                || booking.BookingDate == today.AddDays(1))
            .OrderBy(booking => booking.BookingDate)
            .ThenBy(booking => booking.StartMinute)
            .ToArray();

        var totalDistinct = pendingDeposit
            .Concat(unpaidActive)
            .Concat(upcomingTodayOrTomorrow)
            .Select(b => b.Id)
            .Distinct()
            .Count();

        var items = new List<AdminScheduleWorkItemViewModel>();
        var shownIds = new HashSet<Guid>();

        // Balanced quota per group (2 each -> 6 max) with deduplication so staff see 6 distinct actionable bookings
        // and earlier groups never starve "Sắp bắt đầu".
        AddGroup(items, shownIds, pendingDeposit.Take(2), "Chờ cọc", "warning");
        AddGroup(items, shownIds, unpaidActive.Where(b => !shownIds.Contains(b.Id)).Take(2), "Chưa thanh toán đủ", "info");
        AddGroup(items, shownIds, upcomingTodayOrTomorrow.Where(b => !shownIds.Contains(b.Id)).Take(2), "Sắp bắt đầu", "active");

        return (items.ToArray(), totalDistinct);
    }

    private static void AddGroup(
        List<AdminScheduleWorkItemViewModel> items,
        HashSet<Guid> shownIds,
        IEnumerable<BookingSummaryDto> bookings,
        string title,
        string tone)
    {
        foreach (var booking in bookings)
        {
            if (!shownIds.Add(booking.Id)) continue;
            items.Add(new AdminScheduleWorkItemViewModel
            {
                Title = $"{title} · {booking.BookingCode}",
                Description = $"{booking.FieldName} · {booking.CustomerName} · {booking.BookingDate:dd/MM/yyyy} {VietnameseDisplay.Minute(booking.StartMinute)}",
                Tone = tone,
                Url = $"/admin/bookings/{booking.Id}"
            });
        }
    }
}
