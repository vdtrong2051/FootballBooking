using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Security;
using FootballBooking.Application.Payments;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Users;
using FootballBooking.Infrastructure.Identity;
using FootballBooking.Web.ViewModels.Account;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FootballBooking.Web.Controllers;

/// <summary>Account dashboard and self-service pages. Never accepts another user's ID.</summary>
[Authorize]
[Route("account")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class CustomerCenterController(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    IBookingService bookings,
    ICustomerPaymentHistory paymentHistory,
    PhoneChangeOtpService phoneChange,
    IDataProtectionProvider? dataProtectionProvider = null) : Controller
{
    private const string DemoFlowPhoneChange = "change-phone-otp";

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        var list = await bookings.ListCustomerBookingsAsync(user.Id, null, ct);
        return View(new CustomerAccountHomeViewModel
        {
            FullName = user.FullName,
            Email = user.Email,
            PhoneConfirmed = user.PhoneNumberConfirmed,
            RecentBookings = list.Take(4).ToArray(),
            UpcomingCount = list.Count(x => x.Status is BookingStatus.PendingPayment or BookingStatus.Confirmed
                or BookingStatus.CheckedIn or BookingStatus.InProgress),
            CompletedCount = list.Count(x => x.Status == BookingStatus.Completed),
            OtherCount = list.Count(x => x.Status is BookingStatus.Cancelled or BookingStatus.Expired or BookingStatus.NoShow)
        });
    }

    [HttpGet("profile")]
    public async Task<IActionResult> Profile()
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        return View(ProfileModel(user));
    }

    [HttpPost("profile")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(CustomerProfileEditViewModel model)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        model.Email = user.Email;
        model.PhoneNumber = user.PhoneNumber;
        model.PhoneConfirmed = user.PhoneNumberConfirmed;
        model.FullName = model.FullName?.Trim() ?? string.Empty;
        if (!ModelState.IsValid) return View(model);
        user.FullName = model.FullName;
        user.UpdatedAtUtc = DateTimeOffset.UtcNow;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }
        await signIn.RefreshSignInAsync(user);
        TempData["SuccessMessage"] = "Đã cập nhật họ tên hiển thị.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpGet("security")]
    public IActionResult Security() => View(new CustomerPasswordViewModel());

    [HttpPost("security")]
    [ValidateAntiForgeryToken]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("sensitive-booking")]
    public async Task<IActionResult> Security(CustomerPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        if (string.Equals(model.CurrentPassword, model.NewPassword, StringComparison.Ordinal))
        {
            ModelState.AddModelError(nameof(model.NewPassword), "Mật khẩu mới cần khác mật khẩu cũ.");
            return View(model);
        }
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        var result = await users.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Không đổi được mật khẩu. Kiểm tra mật khẩu hiện tại và độ mạnh của mật khẩu mới.");
            return View(model);
        }
        await signIn.RefreshSignInAsync(user);
        TempData["SuccessMessage"] = "Đã đổi mật khẩu. Vui lòng bảo mật thông tin đăng nhập.";
        return RedirectToAction(nameof(Security));
    }

    [HttpGet("change-phone")]
    public IActionResult ChangePhone() => View(new CustomerPhoneChangeViewModel());

    [HttpPost("change-phone")]
    [ValidateAntiForgeryToken]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("phone-otp")]
    public async Task<IActionResult> ChangePhone(CustomerPhoneChangeViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        if (!await users.CheckPasswordAsync(user, model.CurrentPassword))
        {
            ModelState.AddModelError(nameof(model.CurrentPassword), "Mật khẩu hiện tại không chính xác.");
            return View(model);
        }
        var started = await phoneChange.BeginWithResultAsync(user, model.NewPhone, ct);
        if (!started.Succeeded)
        {
            ModelState.AddModelError(string.Empty, started.Message);
            return View(model);
        }
        if (dataProtectionProvider is not null && started.DemoOtpCode is not null)
            DemoOtpBridge.Issue(dataProtectionProvider, Request, Response, DemoFlowPhoneChange, user.Id.ToString("N"), started.DemoOtpCode);
        TempData["SuccessMessage"] = started.Message;
        return RedirectToAction(nameof(VerifyNewPhone));
    }

    [HttpGet("verify-new-phone")]
    public async Task<IActionResult> VerifyNewPhone()
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        var masked = await phoneChange.MaskedPendingPhoneAsync(user);
        if (masked is null) return RedirectToAction(nameof(ChangePhone));

        var demoCode = phoneChange.IsDemoAlertMode && dataProtectionProvider is not null
            ? DemoOtpBridge.Consume(dataProtectionProvider, Request, Response, DemoFlowPhoneChange, user.Id.ToString("N"))
            : null;
        ViewData["IsDemoAlertMode"] = phoneChange.IsDemoAlertMode;
        ViewData["DemoOtpCode"] = demoCode;

        return View(new CustomerPhoneVerifyViewModel
        {
            MaskedPhone = masked,
            CooldownSecondsRemaining = await phoneChange.GetCooldownSecondsRemainingAsync(user),
            IsDemoAlertMode = phoneChange.IsDemoAlertMode
        });
    }

    [HttpPost("verify-new-phone")]
    [ValidateAntiForgeryToken]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("phone-otp")]
    public async Task<IActionResult> VerifyNewPhone(CustomerPhoneVerifyViewModel model, CancellationToken ct)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        model.MaskedPhone = await phoneChange.MaskedPendingPhoneAsync(user) ?? "******";
        model.IsDemoAlertMode = phoneChange.IsDemoAlertMode;
        model.CooldownSecondsRemaining = await phoneChange.GetCooldownSecondsRemainingAsync(user);
        ViewData["IsDemoAlertMode"] = model.IsDemoAlertMode;

        if (!ModelState.IsValid) return View(model);
        var result = await phoneChange.VerifyAsync(user, model.Code, ct);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Error);
            return View(model);
        }
        var refreshed = await users.FindByIdAsync(user.Id.ToString());
        if (refreshed is null) return Unauthorized();
        await signIn.RefreshSignInAsync(refreshed);
        TempData["SuccessMessage"] = "Đã xác thực số điện thoại mới. Những booking cũ vẫn giữ nguyên quyền sở hữu.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpPost("resend-new-phone-otp")]
    [ValidateAntiForgeryToken]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("phone-otp")]
    public async Task<IActionResult> ResendNewPhoneOtp(CancellationToken ct)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        var resent = await phoneChange.ResendWithResultAsync(user, ct);
        if (resent.Succeeded)
        {
            if (dataProtectionProvider is not null && resent.DemoOtpCode is not null)
                DemoOtpBridge.Issue(dataProtectionProvider, Request, Response, DemoFlowPhoneChange, user.Id.ToString("N"), resent.DemoOtpCode);
            TempData["SuccessMessage"] = resent.Message;
        }
        else
        {
            TempData[resent.CooldownSecondsRemaining > 0 ? "WarningMessage" : "ErrorMessage"] = resent.Message;
        }

        return RedirectToAction(nameof(VerifyNewPhone));
    }

    [HttpGet("payments")]
    public async Task<IActionResult> Payments(int ledgerPage = 1, int attemptsPage = 1, CancellationToken ct = default)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();
        const int pageSize = 20;
        var history = await paymentHistory.GetPagedAsync(user.Id, Math.Max(1, ledgerPage), Math.Max(1, attemptsPage), pageSize, ct);
        return View(new CustomerPaymentHistoryViewModel
        {
            ReceivedPayments = history.ReceivedPayments,
            Attempts = history.Attempts,
            LedgerPage = history.LedgerPage,
            LedgerTotalCount = history.LedgerTotalCount,
            AttemptsPage = history.AttemptsPage,
            AttemptsTotalCount = history.AttemptsTotalCount,
            PageSize = history.PageSize
        });
    }

    [HttpGet("help")]
    public IActionResult Help() => View();

    private async Task<ApplicationUser?> CurrentUserAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null || user.AccountStatus != AccountStatus.Active) return null;
        if (await users.IsInRoleAsync(user, ApplicationRoles.Customer))
        {
            var phone = VietnamPhone.Normalize(user.PhoneNumber);
            var owner = phone is null ? null : await users.FindByLoginAsync("FootballBooking.Phone", phone);
            if (!user.PhoneNumberConfirmed || owner?.Id != user.Id) return null;
        }
        return user;
    }

    private static CustomerProfileEditViewModel ProfileModel(ApplicationUser user)
        => new()
        {
            FullName = user.FullName,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            PhoneConfirmed = user.PhoneNumberConfirmed
        };
}
