using System.Globalization;
using System.Security.Claims;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Payments;
using FootballBooking.Application.Common.Security;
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
[Route("admin/bookings")]
[Authorize(Policy = "CanAccessBookings")]
public sealed class BookingsController(IBookingService bookingService, IFieldService fieldService,
    IPaymentAttemptService paymentAttempts, ISystemClock clock,
    BookingPolicyOptions? bookingPolicy = null,
    IBookingOperationsService? operations = null) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? bookingDateText, Guid? fieldId, BookingStatus? status, int page = 1, CancellationToken cancellationToken = default)
    {
        const int pageSize = 20;
        var bookingDate = ParseDate(bookingDateText);
        var paged = await bookingService.ListAdminBookingsPagedAsync(bookingDate, fieldId, status, Math.Max(1, page), pageSize, cancellationToken);
        var model = new AdminBookingListViewModel
        {
            BookingDateText = bookingDateText,
            FieldId = fieldId,
            Status = status,
            Fields = await fieldService.ListAdminFieldsAsync(cancellationToken),
            Bookings = paged.Items,
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalCount = paged.TotalCount
        };

        PrepareBreadcrumb("Lịch đặt sân");
        return View(model);
    }

    [HttpGet("create")]
    [Authorize(Policy = "CanManageSchedule")]
    public async Task<IActionResult> Create(Guid? fieldId = null, string? date = null, int? startMinute = null, CancellationToken cancellationToken = default)
    {
        var model = new BookingCreateViewModel
        {
            BookingDateText = VietnameseDisplay.Date(DateOnly.TryParseExact(date, ["dd/MM/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate) ? parsedDate : VietnameseDisplay.BusinessDate(clock.UtcNow).AddDays(1)),
            StartMinute = startMinute is >= 0 and < 1440 ? startMinute.Value : 1080,
            DurationMinutes = startMinute is >= 1410 and < 1440 ? 30 : 60,
            FieldId = fieldId.GetValueOrDefault()
        };
        await PopulateCreateModelAsync(model, cancellationToken);
        await PopulateAvailabilityAndQuoteAsync(model, cancellationToken);
        PrepareBreadcrumb("Tạo booking");
        return View(model);
    }

    [HttpPost("create")]
    [Authorize(Policy = "CanManageSchedule")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(BookingCreateViewModel model, CancellationToken cancellationToken)
    {
        await PopulateCreateModelAsync(model, cancellationToken);
        var bookingDate = model.ParseBookingDate();
        if (model.DurationMinutes is not (30 or 60 or 90 or 120))
            ModelState.AddModelError(nameof(model.DurationMinutes), "Thời lượng phải là 30, 60, 90 hoặc 120 phút.");
        if (bookingDate is null)
        {
            ModelState.AddModelError(nameof(model.BookingDateText), "Ngày đặt sân cần nhập theo định dạng dd/MM/yyyy.");
        }

        if (!ModelState.IsValid || bookingDate is null)
        {
            await PopulateAvailabilityAndQuoteAsync(model, cancellationToken);
            PrepareBreadcrumb("Tạo booking");
            return View(model);
        }

        var source = User.IsInRole(ApplicationRoles.Owner) ? BookingSource.Owner : BookingSource.Staff;
        var userIdText = User.FindFirstValue(ClaimTypes.NameIdentifier);
        Guid.TryParse(userIdText, out var userId);

        var result = await bookingService.CreateBookingAsync(
            new BookingCreateCommand(
                model.FieldId,
                bookingDate.Value,
                model.StartMinute,
                model.EndMinute,
                model.CustomerName,
                model.CustomerPhone,
                model.CustomerEmail,
                model.Note,
                source,
                userId == Guid.Empty ? null : userId,
                SelectedServices(model),
                model.PromotionCode),
            cancellationToken);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            await PopulateAvailabilityAndQuoteAsync(model, cancellationToken);
            PrepareBreadcrumb("Tạo booking");
            return View(model);
        }

        TempData["SuccessMessage"] = "Đã tạo booking chờ thu cọc; chưa xác nhận giữ sân chính thức.";
        return RedirectToAction(nameof(Details), new { id = result.BookingId });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var booking = await bookingService.GetAdminBookingAsync(id, cancellationToken);
        if (booking is null)
        {
            return NotFound();
        }

        PrepareBreadcrumb(booking.BookingCode);
        return View(new AdminBookingDetailViewModel
        {
            Booking = booking,
            Progress = PaymentProgress.Of(booking.Status, booking.ExpiresAtUtc,
                await paymentAttempts.ListForBookingAsync(id, cancellationToken), clock.UtcNow),
            DepositRequiredAmount = BookingDepositPolicy.RequiredAmount(booking.TotalAmount, bookingPolicy ?? new BookingPolicyOptions())
        });
    }

    [HttpGet("{id:guid}/settlement")]
    [Authorize(Policy = "CanManagePayments")]
    public async Task<IActionResult> Settlement(Guid id, CancellationToken cancellationToken)
    {
        var booking = await bookingService.GetAdminBookingAsync(id, cancellationToken);
        if (booking is null)
        {
            return NotFound();
        }

        ViewData["Title"] = "Quyết toán";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItemViewModel>
        {
            new("Quản trị", "/admin/dashboard"),
            new("Lịch đặt sân", "/admin/bookings"),
            new(booking.BookingCode, $"/admin/bookings/{booking.Id}"),
            new("Quyết toán")
        };

        return View(new AdminBookingSettlementViewModel
        {
            Booking = booking,
            PaymentForm = new PaymentFormViewModel { Amount = booking.RemainingAmount > 0 ? booking.RemainingAmount : 0 }
        });
    }

    [HttpPost("{id:guid}/settlement")]
    [Authorize(Policy = "CanManagePayments")]
    [ValidateAntiForgeryToken]
    public IActionResult SettlementShortcut(Guid id)
        => RedirectToAction(nameof(Settlement), new { id });

    [HttpPost("{id:guid}/settlement/payments")]
    [Authorize(Policy = "CanManagePayments")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordSettlementPayment(Guid id, PaymentFormViewModel model, CancellationToken cancellationToken)
    {
        var result = await RecordPaymentInternalAsync(id, model, cancellationToken);
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded
            ? "Đã ghi nhận thanh toán quyết toán."
            : string.Join(" ", result.Errors);

        return result.Succeeded
            ? RedirectToAction(nameof(Index))
            : RedirectToAction(nameof(Settlement), new { id });
    }

    [HttpPost("{id:guid}/settlement/complete")]
    [Authorize(Policy = "CanManagePayments")]
    [Authorize(Policy = "CanManageSchedule")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CompleteFromSettlement(Guid id, CancellationToken cancellationToken)
    {
        var result = operations is null
            ? BookingCommandResult.Failure(["Chưa cấu hình dịch vụ vận hành."])
            : await operations.FinishAsync(id, CurrentOperator(), cancellationToken);
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded
            ? "Đã xác nhận hoàn thành lượt đặt sân."
            : string.Join(" ", result.Errors);

        return RedirectToAction(nameof(Settlement), new { id });
    }

    [HttpPost("{id:guid}/status")]
    [Authorize(Policy = "CanManageSchedule")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeStatus(Guid id, BookingStatus targetStatus, CancellationToken cancellationToken)
        => await ChangeStatusAndRedirectAsync(id, targetStatus, cancellationToken);

    [HttpPost("{id:guid}/confirm")]
    [Authorize(Policy = "CanManageSchedule")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(Guid id, CancellationToken cancellationToken)
        => await ChangeStatusAndRedirectAsync(id, BookingStatus.Confirmed, cancellationToken);

    [HttpPost("{id:guid}/check-in")]
    [Authorize(Policy = "CanManageSchedule")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckIn(Guid id, CancellationToken cancellationToken)
        => await ChangeStatusAndRedirectAsync(id, BookingStatus.CheckedIn, cancellationToken);

    [HttpPost("{id:guid}/start")]
    [Authorize(Policy = "CanManageSchedule")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(Guid id, CancellationToken cancellationToken)
        => await ChangeStatusAndRedirectAsync(id, BookingStatus.InProgress, cancellationToken);

    [HttpPost("{id:guid}/complete")]
    [Authorize(Policy = "CanManageSchedule")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(Guid id, CancellationToken cancellationToken)
        => await ChangeStatusAndRedirectAsync(id, BookingStatus.Completed, cancellationToken);

    [HttpPost("{id:guid}/extend")]
    [Authorize(Policy = "CanManageSchedule")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Extend(Guid id, int newEndMinute, CancellationToken cancellationToken)
    {
        var result = operations is null
            ? BookingCommandResult.Failure(["Chưa cấu hình dịch vụ vận hành."])
            : await operations.ExtendAsync(id, newEndMinute, CurrentOperator(), cancellationToken);
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded
            ? "Đã gia hạn sân và cộng khoản phát sinh vào công nợ."
            : string.Join(" ", result.Errors);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("{id:guid}/no-show")]
    [Authorize(Policy = "CanManageSchedule")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NoShow(Guid id, CancellationToken cancellationToken)
        => await ChangeStatusAndRedirectAsync(id, BookingStatus.NoShow, cancellationToken);

    private async Task<IActionResult> ChangeStatusAndRedirectAsync(Guid id, BookingStatus targetStatus, CancellationToken cancellationToken)
    {
        BookingCommandResult result;
        if (targetStatus is BookingStatus.CheckedIn or BookingStatus.InProgress or BookingStatus.Completed)
        {
            result = operations is null
                ? BookingCommandResult.Failure(["Chưa cấu hình dịch vụ vận hành."])
                : targetStatus switch
                {
                    BookingStatus.CheckedIn => await operations.CheckInAsync(id, CurrentOperator(), cancellationToken),
                    BookingStatus.InProgress => await operations.StartAsync(id, CurrentOperator(), cancellationToken),
                    _ => await operations.FinishAsync(id, CurrentOperator(), cancellationToken)
                };
        }
        else result = await bookingService.ChangeStatusAsync(id, targetStatus, cancellationToken);
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded
            ? "Đã cập nhật trạng thái booking."
            : string.Join(" ", result.Errors);

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("{id:guid}/payments")]
    [Authorize(Policy = "CanManagePayments")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordPayment(Guid id, PaymentFormViewModel model, CancellationToken cancellationToken)
    {
        var result = await RecordPaymentInternalAsync(id, model, cancellationToken);

        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded
            ? "Đã ghi nhận thanh toán cho booking. Số đã thu và trạng thái thanh toán đã được cập nhật."
            : string.Join(" ", result.Errors);

        return Redirect($"/admin/bookings/{id}#next-step");
    }

    private async Task<BookingCommandResult> RecordPaymentInternalAsync(Guid id, PaymentFormViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            // An empty or non-numeric amount fails binding, whose built-in message is in English.
            return BookingCommandResult.Failure([ModelState[nameof(model.Amount)]?.Errors.Count > 0
                ? "Số tiền phải là số nguyên lớn hơn 0."
                : FirstFormError("Thông tin thanh toán chưa hợp lệ.")]);
        }

        var userId = CurrentUserId();
        return await bookingService.RecordPaymentAsync(
            new BookingPaymentCommand(
                id,
                PaymentRecordType.Payment,
                model.Method,
                model.Amount,
                model.TransactionCode,
                model.Note,
                userId),
            cancellationToken);
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = "CanManageSchedule")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, CancellationFormViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = FirstFormError("Vui lòng nhập lý do hủy booking.");
            return RedirectToAction(nameof(Details), new { id });
        }

        var result = await bookingService.CancelBookingAsync(new BookingCancellationCommand(id, model.Reason, CurrentUserId()), cancellationToken);
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded
            ? "Đã hủy booking."
            : string.Join(" ", result.Errors);

        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task PopulateCreateModelAsync(BookingCreateViewModel model, CancellationToken cancellationToken)
    {
        model.Fields = await fieldService.ListPublicFieldsAsync(cancellationToken);
        await PopulateServicesAsync(model, cancellationToken);
        if (model.FieldId == Guid.Empty && model.Fields.Count > 0)
        {
            model.FieldId = model.Fields[0].Id;
        }
    }

    private async Task PopulateAvailabilityAndQuoteAsync(BookingCreateViewModel model, CancellationToken cancellationToken)
    {
        var bookingDate = model.ParseBookingDate();
        if (model.FieldId == Guid.Empty || bookingDate is null)
        {
            return;
        }

        if (model.DurationMinutes is not (30 or 60 or 90 or 120)) return;
        model.Slots = await bookingService.GetAvailabilityAsync(model.FieldId, bookingDate.Value,
            model.DurationMinutes, cancellationToken);
        if (model.StartMinute < 0) return;
        model.Quote = await bookingService.GetPricingQuoteAsync(model.FieldId, bookingDate.Value,
            model.StartMinute, model.EndMinute, cancellationToken);
        model.QuotePreview = await bookingService.GetBookingQuoteAsync(new BookingQuoteQuery(
            model.FieldId, bookingDate.Value, model.StartMinute, model.EndMinute,
            model.CustomerPhone, SelectedServices(model), model.PromotionCode), cancellationToken);
    }

    private void PrepareBreadcrumb(string title)
    {
        ViewData["Title"] = title;
        const string section = "Lịch đặt sân";
        var breadcrumbs = new List<BreadcrumbItemViewModel>
        {
            new("Quản trị", "/admin/dashboard"),
            new(section, "/admin/bookings")
        };
        // The list page is the section itself, so it is not named a second time.
        if (title != section) breadcrumbs.Add(new(title));
        ViewData["Breadcrumbs"] = breadcrumbs;
    }

    private static DateOnly? ParseDate(string? value)
        => DateOnly.TryParseExact(value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    private async Task PopulateServicesAsync(BookingCreateViewModel model, CancellationToken cancellationToken)
    {
        var currentQuantities = model.Services.ToDictionary(service => service.ServiceId, service => Math.Max(0, service.Quantity));
        var services = await bookingService.ListActiveServicesAsync(cancellationToken);
        model.Services = services
            .Select(service => new BookingServiceSelectionViewModel
            {
                ServiceId = service.Id,
                Name = service.Name,
                Description = service.Description,
                UnitName = service.UnitName,
                UnitPrice = service.UnitPrice,
                Quantity = currentQuantities.TryGetValue(service.Id, out var quantity) ? quantity : 0
            })
            .ToList();
    }

    private static IReadOnlyList<BookingServiceSelectionCommand> SelectedServices(BookingCreateViewModel model)
        => model.Services
            .Where(service => service.Quantity > 0)
            .Select(service => new BookingServiceSelectionCommand(service.ServiceId, service.Quantity))
            .ToArray();

    private string FirstFormError(string fallback)
        => ModelState.Values.SelectMany(entry => entry.Errors).Select(error => error.ErrorMessage)
            .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message)) ?? fallback;

    private BookingOperator CurrentOperator()
    {
        var id = CurrentUserId() ?? Guid.Empty;
        var role = User.IsInRole(ApplicationRoles.Owner) ? "Owner"
            : User.IsInRole(ApplicationRoles.Staff) ? "Staff" : string.Empty;
        var name = (User.Identity?.Name ?? role).Trim();
        if (name.Length > 120) name = name[..120];
        return new BookingOperator(id, name, role);
    }

    private Guid? CurrentUserId()
    {
        var userIdText = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(userIdText, out var userId) && userId != Guid.Empty ? userId : null;
    }
}
