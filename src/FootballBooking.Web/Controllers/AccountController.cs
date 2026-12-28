using System.Security.Claims;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Security;
using FootballBooking.Domain.Users;
using FootballBooking.Infrastructure.Identity;
using FootballBooking.Web.ViewModels.Account;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FootballBooking.Web.Controllers;

[Route("account")]
public sealed class AccountController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IBookingService bookingService,
    PhoneOtpService phoneOtpService,
    IDataProtectionProvider? dataProtectionProvider = null) : Controller
{
    private const string DemoFlowRegister = "register-otp";

    [HttpGet("login")]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToLocal(returnUrl);
        }

        return View(new CustomerLoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(CustomerLoginViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var identifier = model.Identifier.Trim();
        var user = await userManager.FindByEmailAsync(identifier)
            ?? await userManager.Users.FirstOrDefaultAsync(
                candidate => candidate.PhoneNumber == identifier || candidate.UserName == identifier,
                cancellationToken);

        if (user is null)
        {
            ModelState.AddModelError(string.Empty, "Thông tin đăng nhập không đúng hoặc tài khoản chưa kích hoạt.");
            return View(model);
        }

        if (user.AccountStatus != AccountStatus.Active)
        {
            ModelState.AddModelError(string.Empty,
                user.PhoneNumberConfirmed
                    ? "Tài khoản hiện đang tạm khóa. Vui lòng liên hệ quản trị viên."
                    : "Tài khoản chưa hoàn tất xác thực số điện thoại. Vui lòng đăng ký lại với đúng email và số điện thoại hoặc liên hệ quản trị viên.");
            return View(model);
        }

        if (await userManager.IsInRoleAsync(user, ApplicationRoles.Customer))
        {
            var phone = VietnamPhone.Normalize(user.PhoneNumber);
            var phoneOwner = phone is null ? null : await userManager.FindByLoginAsync("FootballBooking.Phone", phone);
            if (!user.PhoneNumberConfirmed || phoneOwner?.Id != user.Id)
            {
                ModelState.AddModelError(string.Empty,
                    "Tài khoản cũ chưa có bằng chứng xác thực số điện thoại. Vui lòng liên hệ quản trị viên để xác thực lại.");
                return View(model);
            }
        }

        var result = await signInManager.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Thông tin đăng nhập không đúng.");
            return View(model);
        }

        user.LastLoginAtUtc = DateTimeOffset.UtcNow;
        user.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await userManager.UpdateAsync(user);

        TempData["SuccessMessage"] = $"Xin chào {user.FullName}!";
        return RedirectToLocal(model.ReturnUrl);
    }

    [HttpGet("register")]
    [AllowAnonymous]
    public IActionResult Register(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToLocal(returnUrl);
        }

        return View(new CustomerRegisterViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("phone-otp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(CustomerRegisterViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        var phone = VietnamPhone.Normalize(model.PhoneNumber);
        if (phone is null)
        {
            ModelState.AddModelError(nameof(model.PhoneNumber), "Số điện thoại Việt Nam không hợp lệ.");
            return View(model);
        }

        // Fail fast BEFORE creating any user row or reserving the phone login when SMS is unavailable.
        if (!phoneOtpService.IsSmsConfigured)
        {
            ModelState.AddModelError(string.Empty,
                "Hiện chưa thể gửi mã OTP vì dịch vụ SMS chưa được cấu hình. Tài khoản chưa được tạo; vui lòng thử lại sau hoặc liên hệ quản trị viên.");
            return View(model);
        }

        var existingByEmail = await userManager.FindByEmailAsync(email);
        if (existingByEmail is not null)
        {
            // Recoverable registration: if the SAME email + phone belongs to an unverified Inactive customer,
            // resume OTP verification instead of dead-ending the user permanently.
            var phoneOwner = await userManager.FindByLoginAsync("FootballBooking.Phone", phone);
            if (existingByEmail.AccountStatus == AccountStatus.Inactive
                && !existingByEmail.PhoneNumberConfirmed
                && string.Equals(VietnamPhone.Normalize(existingByEmail.PhoneNumber), phone, StringComparison.Ordinal)
                && (phoneOwner is null || phoneOwner.Id == existingByEmail.Id)
                && await userManager.IsInRoleAsync(existingByEmail, ApplicationRoles.Customer))
            {
                var resent = await phoneOtpService.SendWithResultAsync(existingByEmail, cancellationToken);
                if (resent.Succeeded)
                {
                    if (dataProtectionProvider is not null && resent.DemoOtpCode is not null)
                        DemoOtpBridge.Issue(dataProtectionProvider, Request, Response, DemoFlowRegister, existingByEmail.Id.ToString("N"), resent.DemoOtpCode);
                    TempData["WarningMessage"] = "Tài khoản này đã đăng ký nhưng chưa xác thực số điện thoại. " + resent.Message;
                }
                else
                {
                    TempData[resent.CooldownSecondsRemaining > 0 ? "WarningMessage" : "ErrorMessage"] =
                        "Tài khoản đang chờ xác thực số điện thoại. " + resent.Message;
                    if (resent.CooldownSecondsRemaining == 0)
                        TempData["OtpDeliveryFailed"] = "true";
                }
                return RedirectToAction(nameof(VerifyPhone), new { userId = existingByEmail.Id, returnUrl = model.ReturnUrl });
            }

            ModelState.AddModelError(nameof(model.Email), "Email đã được đăng ký. Vui lòng đăng nhập.");
            return View(model);
        }

        if (await userManager.FindByLoginAsync("FootballBooking.Phone", phone) is not null
            || await userManager.Users.AnyAsync(u => u.PhoneNumber == phone, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.PhoneNumber), "Số điện thoại đã được đăng ký.");
            return View(model);
        }

        if (!await roleManager.RoleExistsAsync(ApplicationRoles.Customer))
        {
            await roleManager.CreateAsync(new IdentityRole<Guid>(ApplicationRoles.Customer));
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            PhoneNumber = phone,
            FullName = model.FullName.Trim(),
            EmailConfirmed = false,
            PhoneNumberConfirmed = false,
            AccountStatus = AccountStatus.Inactive,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        var createResult = await userManager.CreateAsync(user, model.Password);
        if (!createResult.Succeeded)
        {
            foreach (var error in createResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }

        var reserved = await userManager.AddLoginAsync(user,
            new UserLoginInfo("FootballBooking.Phone", phone, "Phone reservation"));
        if (!reserved.Succeeded)
        {
            await userManager.DeleteAsync(user);
            ModelState.AddModelError(nameof(model.PhoneNumber), "Số điện thoại đã được đăng ký.");
            return View(model);
        }

        var roleResult = await userManager.AddToRoleAsync(user, ApplicationRoles.Customer);
        if (!roleResult.Succeeded)
        {
            await userManager.DeleteAsync(user);
            ModelState.AddModelError(string.Empty, "Không thể tạo tài khoản lúc này.");
            return View(model);
        }

        var sent = await phoneOtpService.SendWithResultAsync(user, cancellationToken);
        if (sent.Succeeded)
        {
            if (dataProtectionProvider is not null && sent.DemoOtpCode is not null)
                DemoOtpBridge.Issue(dataProtectionProvider, Request, Response, DemoFlowRegister, user.Id.ToString("N"), sent.DemoOtpCode);
            TempData["SuccessMessage"] = sent.Message;
        }
        else
        {
            TempData["ErrorMessage"] = sent.Message;
            TempData["OtpDeliveryFailed"] = "true";
        }

        return RedirectToAction(nameof(VerifyPhone), new { userId = user.Id, returnUrl = model.ReturnUrl });
    }

    [HttpGet("verify-phone")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyPhone(Guid userId, string? returnUrl = null)
    {
        Response.Headers.CacheControl = "no-store";
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || user.PhoneNumberConfirmed || user.AccountStatus != AccountStatus.Inactive)
            return NotFound();

        var demoCode = phoneOtpService.IsDemoAlertMode && dataProtectionProvider is not null
            ? DemoOtpBridge.Consume(dataProtectionProvider, Request, Response, DemoFlowRegister, userId.ToString("N"))
            : null;
        ViewData["IsDemoAlertMode"] = phoneOtpService.IsDemoAlertMode;
        ViewData["DemoOtpCode"] = demoCode;

        var cooldown = await phoneOtpService.GetCooldownSecondsRemainingAsync(user);
        var failed = string.Equals(TempData["OtpDeliveryFailed"] as string, "true", StringComparison.Ordinal);

        return View(new PhoneVerificationViewModel
        {
            UserId = userId,
            ReturnUrl = returnUrl,
            MaskedPhone = "******" + (user.PhoneNumber?.Length >= 4 ? user.PhoneNumber[^4..] : ""),
            CooldownSecondsRemaining = cooldown,
            DeliveryFailed = failed,
            IsDemoAlertMode = phoneOtpService.IsDemoAlertMode
        });
    }

    [HttpPost("verify-phone")]
    [AllowAnonymous]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("phone-otp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyPhone(PhoneVerificationViewModel model)
    {
        Response.Headers.CacheControl = "no-store";
        var user = await userManager.FindByIdAsync(model.UserId.ToString());
        if (user is null || user.PhoneNumberConfirmed || user.AccountStatus != AccountStatus.Inactive)
            return NotFound();

        model.MaskedPhone = "******" + (user.PhoneNumber?.Length >= 4 ? user.PhoneNumber[^4..] : "");
        model.IsDemoAlertMode = phoneOtpService.IsDemoAlertMode;
        model.CooldownSecondsRemaining = await phoneOtpService.GetCooldownSecondsRemainingAsync(user);
        ViewData["IsDemoAlertMode"] = model.IsDemoAlertMode;

        if (!ModelState.IsValid) return View(model);
        var result = await phoneOtpService.VerifyAsync(user, model.Code);
        if (!result.Success)
        {
            ModelState.AddModelError(nameof(model.Code), result.Error);
            return View(model);
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        TempData["SuccessMessage"] = "Số điện thoại đã được xác thực. Tài khoản đã kích hoạt.";
        return RedirectToLocal(model.ReturnUrl);
    }

    [HttpPost("resend-phone-otp")]
    [AllowAnonymous]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("phone-otp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendPhoneOtp(Guid userId, string? returnUrl, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || user.PhoneNumberConfirmed || user.AccountStatus != AccountStatus.Inactive)
            return NotFound();

        var result = await phoneOtpService.SendWithResultAsync(user, cancellationToken);
        if (result.Succeeded)
        {
            if (dataProtectionProvider is not null && result.DemoOtpCode is not null)
                DemoOtpBridge.Issue(dataProtectionProvider, Request, Response, DemoFlowRegister, userId.ToString("N"), result.DemoOtpCode);
            TempData["SuccessMessage"] = result.Message;
        }
        else
        {
            TempData[result.CooldownSecondsRemaining > 0 ? "WarningMessage" : "ErrorMessage"] = result.Message;
            if (result.CooldownSecondsRemaining == 0)
                TempData["OtpDeliveryFailed"] = "true";
        }

        return RedirectToAction(nameof(VerifyPhone), new { userId, returnUrl });
    }

    [HttpPost("logout")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        TempData["SuccessMessage"] = "Bạn đã đăng xuất.";
        return RedirectToAction("Index", "Home");
    }

    [HttpGet("bookings/{id:guid}/rebook")]
    [Authorize(Roles = ApplicationRoles.Customer)]
    public async Task<IActionResult> Rebook(Guid id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();
        var booking = await bookingService.GetAdminBookingAsync(id, cancellationToken);
        if (booking is null || booking.CustomerUserId != userId) return NotFound();
        var localToday = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
        var nextDate = booking.BookingDate > localToday ? booking.BookingDate : localToday.AddDays(1);
        var length = booking.EndMinute - booking.StartMinute;
        var duration = length is 60 or 90 or 120 ? length : 60;
        return RedirectToAction("Create", "Booking", new {
            fieldId = booking.FieldId,
            date = nextDate.ToString("dd/MM/yyyy"),
            startMinute = booking.StartMinute, durationMinutes = duration
        });
    }

    [HttpGet("bookings")]
    [Authorize]
    public async Task<IActionResult> Bookings(int page = 1, CancellationToken cancellationToken = default)
    {
        var userIdText = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdText, out var userId))
        {
            return RedirectToAction(nameof(Login), new { returnUrl = "/account/bookings" });
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return Unauthorized();
        if (await userManager.IsInRoleAsync(user, ApplicationRoles.Customer))
        {
            var phone = VietnamPhone.Normalize(user.PhoneNumber);
            var phoneOwner = phone is null ? null : await userManager.FindByLoginAsync("FootballBooking.Phone", phone);
            if (!user.PhoneNumberConfirmed || phoneOwner?.Id != user.Id)
                return Forbid();
        }

        const int pageSize = 20;
        var safePage = Math.Max(1, page);
        var paged = await bookingService.ListCustomerBookingsPagedAsync(userId, safePage, pageSize, cancellationToken);

        return View(new CustomerBookingsViewModel
        {
            CustomerName = user?.FullName ?? User.Identity?.Name ?? "Khách hàng",
            CustomerPhone = user?.PhoneNumber,
            CustomerEmail = user?.Email,
            Bookings = paged.Items,
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalCount = paged.TotalCount
        });
    }

    private IActionResult RedirectToLocal(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        if (User.IsInRole(ApplicationRoles.Owner) || User.IsInRole(ApplicationRoles.Staff))
        {
            return Redirect("/admin/dashboard");
        }

        return RedirectToAction(nameof(Bookings));
    }
}
