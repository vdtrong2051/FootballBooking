using System.Security.Claims;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Payments;
using FootballBooking.Application.Fields;
using FootballBooking.Web.ViewModels.Bookings;
using FootballBooking.Web.ViewModels.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FootballBooking.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Route("admin/payments")]
[Authorize(Policy = "CanManagePayments")]
public sealed class PaymentsController(IBookingService bookingService, IPaymentAttemptService paymentAttempts,
    ITransferRefundService refunds) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int page = 1, int attemptsPage = 1, CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Thanh toán";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItemViewModel>
        {
            new("Quản trị", "/admin/dashboard"),
            new("Thanh toán")
        };

        await refunds.ProcessOverdueAsync(cancellationToken);
        const int pageSize = 20;
        var pagedAttempts = await paymentAttempts.ListRecentPagedAsync(Math.Max(1, attemptsPage), pageSize, cancellationToken);
        var pagedBookings = await bookingService.ListAdminBookingsPagedAsync(null, null, null, Math.Max(1, page), pageSize, cancellationToken);
        ViewData["GD2Attempts"] = pagedAttempts.Items;
        ViewData["GD2AttemptsPage"] = pagedAttempts.Page;
        ViewData["GD2AttemptsTotalCount"] = pagedAttempts.TotalCount;
        ViewData["GD2AttemptsPageSize"] = pagedAttempts.PageSize;
        return View(new PaymentListViewModel
        {
            Bookings = pagedBookings.Items,
            Page = pagedBookings.Page,
            PageSize = pagedBookings.PageSize,
            TotalCount = pagedBookings.TotalCount
        });
    }

    [HttpPost("attempts/{id:guid}/confirm")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(Guid id, string externalReference, long receivedAmount, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(externalReference) || receivedAmount <= 0)
        {
            TempData["ErrorMessage"] = "Cần nhập mã giao dịch thực tế (tối thiểu 6 ký tự) và số tiền lớn hơn 0.";
            return RedirectToAction(nameof(Index));
        }

        // Operator must FIRST verify transfer/receipt outside the website.
        var result = await paymentAttempts.ConfirmAsync(id, externalReference, receivedAmount, CurrentUserId(), cancellationToken);
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded
            ? result.Attempt?.Status == FootballBooking.Domain.Payments.PaymentAttemptStatus.NeedsReconciliation
                ? "Cần đối soát/hoàn tiền thủ công; booking KHÔNG được xác nhận."
                : "Đã xác minh và ghi nhận thanh toán vào booking."
            : result.Error;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("attempts/{id:guid}/refund")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Refund(Guid id, string? refundReference, long amount, CancellationToken cancellationToken)
        => ShowResult(await refunds.CompleteAsync(id, refundReference, amount, CurrentUserId(), cancellationToken),
            "Đã ghi nhận hoàn tiền cho khách.");

    [HttpPost("attempts/{id:guid}/not-received")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NotReceived(Guid id, CancellationToken cancellationToken)
        => ShowResult(await refunds.CloseAsNotReceivedAsync(id, CurrentUserId(), cancellationToken),
            "Đã đóng yêu cầu: không có khoản tiền cần hoàn.");

    private RedirectToActionResult ShowResult(PaymentAttemptResult result, string success)
    {
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded ? success : result.Error;
        return RedirectToAction(nameof(Index));
    }

    private Guid? CurrentUserId()
        => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
