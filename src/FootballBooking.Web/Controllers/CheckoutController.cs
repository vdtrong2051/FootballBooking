using System.Security.Claims;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Payments;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;
using FootballBooking.Web.ViewModels.Payments;
using FootballBooking.Web.Payments;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace FootballBooking.Web.Controllers;

[Route("booking/pay")]
public sealed class CheckoutController(
    IBookingService bookings,
    IPaymentAttemptService attempts,
    ITransferRefundService refunds,
    ISystemClock clock,
    IOptions<PaymentOptions> options,
    IWebHostEnvironment environment,
    IDataProtectionProvider protection,
    BookingPolicyOptions? bookingPolicy = null) : Controller
{
    [HttpGet("{code}")]
    public async Task<IActionResult> Index(string code, CancellationToken ct)
    {
        var booking = await AllowedBookingAsync(code, ct);
        if (booking is null) return RedirectToAction("Index", "BookingLookup");
        Response.Headers.CacheControl = "no-store";
        var history = await attempts.ListForBookingAsync(booking.Id, ct);
        var config = options.Value;
        var now = clock.UtcNow;
        var progress = PaymentProgress.Of(booking.Status, booking.ExpiresAtUtc, history, now);
        var latest = progress.Stage == PaymentStage.AwaitingPayment ? progress.Attempt : null;
        // DEV: never generate a bank-transfer QR. The LAN QR contains only a
        // time-limited URL for the simulated checkout on this machine.
        string lanBase = string.Empty;
        var lanDemo = environment.IsDevelopment() && config.EnableLanDemo
            && LanDemoPaymentToken.TryGetPrivateLanBase(config.LanBaseUrl, out lanBase);
        var bankConfigured = config.CanReceiveBankTransfer(environment.IsDevelopment());
        string? qr = null;
        string? lanDemoUrl = null;
        if (latest is not null && latest.Method == PaymentMethod.VietQr)
        {
            if (lanDemo)
            {
                var token = LanDemoPaymentToken.Protect(protection,
                    new LanDemoPaymentToken.Payload(latest.Id, latest.BookingId,
                        latest.Amount, latest.RequestCode), latest.ExpiresAtUtc);
                lanDemoUrl = $"{lanBase}/dev/lan-pay/{latest.Id:D}?token={Uri.EscapeDataString(token)}";
            }
            else if (bankConfigured)
            {
                qr = VietQrInstructions.BuildImageUrl(config, latest.Amount, booking.BookingCode);
            }
        }
        return View(new CheckoutPageViewModel
        {
            Booking = booking,
            DepositRequiredAmount = BookingDepositPolicy.RequiredAmount(booking.TotalAmount, bookingPolicy ?? new BookingPolicyOptions()),
            Progress = progress,
            VietQrImageUrl = qr,
            LanDemoUrl = lanDemoUrl,
            EnableLanDemo = lanDemo,
            BankConfigured = bankConfigured,
            BankName = !bankConfigured ? null
                : string.IsNullOrEmpty(config.BankName) ? $"Mã BIN {config.BankBin}" : config.BankName,
            BankAccountName = bankConfigured ? config.AccountName : null,
            BankAccountNumber = bankConfigured ? config.AccountNumber : null,
            EnableDemoGateway = environment.IsDevelopment() && config.EnableDemoGateway
        });
    }

    [HttpPost("{code}/start")]
    [ValidateAntiForgeryToken]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("sensitive-booking")]
    public async Task<IActionResult> Start(string code, PaymentMethod method, CancellationToken ct)
    {
        var booking = await AllowedBookingAsync(code, ct);
        if (booking is null) return NotFound();
        var result = await attempts.StartAsync(booking.Id, method, ct);
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded
            ? "Đã tạo hướng dẫn thanh toán. Chưa ghi nhận tiền."
            : result.Error;
        return RedirectToAction(nameof(Index), new { code });
    }

    [HttpGet("{code}/status")]
    public async Task<IActionResult> Status(string code, CancellationToken ct)
    {
        var booking = await AllowedBookingAsync(code, ct);
        if (booking is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        var history = await attempts.ListForBookingAsync(booking.Id, ct);
        var now = clock.UtcNow;
        var current = history.FirstOrDefault();
        return Json(new
        {
            state = PaymentProgress.Of(booking.Status, booking.ExpiresAtUtc, history, now).Token,
            bookingStatus = booking.Status.ToString(),
            bookingStatusLabel = BookingLabels.Status(booking.Status),
            paymentStatus = booking.PaymentStatus.ToString(),
            paymentStatusLabel = BookingLabels.PaymentStatus(booking.PaymentStatus),
            attemptStatus = current?.Status.ToString(),
            attemptStatusLabel = current is null ? "chưa có" : BookingLabels.PaymentAttemptStatus(current.Status),
            expiresAtUtc = current?.ExpiresAtUtc,
            serverTimeUtc = now
        });
    }

    /// <summary>The customer's own statement; only staff can turn it into a payment.</summary>
    [HttpPost("{code}/reported")]
    [ValidateAntiForgeryToken]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("sensitive-booking")]
    public async Task<IActionResult> Reported(string code, CancellationToken ct)
    {
        var booking = await AllowedBookingAsync(code, ct);
        if (booking is null) return NotFound();
        var result = await attempts.ReportTransferAsync(booking.Id, ct);
        if (!result.Succeeded) TempData["ErrorMessage"] = result.Error;
        return RedirectToAction(nameof(Index), new { code });
    }

    [HttpPost("{code}/refund-account")]
    [ValidateAntiForgeryToken]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("sensitive-booking")]
    public async Task<IActionResult> RefundAccount(string code, string? bankName, string? accountNumber, string? accountName, CancellationToken ct)
    {
        var booking = await AllowedBookingAsync(code, ct);
        if (booking is null) return NotFound();
        var result = await refunds.SetRefundAccountAsync(booking.Id, bankName, accountNumber, accountName, ct);
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded
            ? "Đã lưu tài khoản nhận tiền hoàn." : result.Error;
        return RedirectToAction(nameof(Index), new { code });
    }

    private async Task<BookingDetailDto?> AllowedBookingAsync(string code, CancellationToken ct)
    {
        var booking = await bookings.GetBookingByCodeAsync(code, ct);
        if (booking is null) return null;
        var hasAccountAccess = User.Identity?.IsAuthenticated == true
            && Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            && booking.CustomerUserId == userId;
        var sameBrowser = string.Equals(TempData.Peek("NewBookingCode") as string,
            booking.BookingCode, StringComparison.Ordinal);
        return hasAccountAccess || sameBrowser ? booking : null;
    }
}
