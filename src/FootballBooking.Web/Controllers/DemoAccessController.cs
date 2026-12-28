using FootballBooking.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FootballBooking.Web.Controllers;

[Route("demo-access")]
public sealed class DemoAccessController(IPhoneSmsSender sms, IConfiguration configuration) : Controller
{
    [HttpGet]
    [AllowAnonymous]
    public IActionResult Index()
    {
        Response.Headers.CacheControl = "no-store";
        return sms.IsDemoAlertMode ? View() : NotFound();
    }

    [HttpPost]
    [AllowAnonymous, EnableRateLimiting("phone-otp"), ValidateAntiForgeryToken]
    public IActionResult Index(string? accessKey)
    {
        Response.Headers.CacheControl = "no-store";
        if (!sms.IsDemoAlertMode) return NotFound();
        if (!DemoOtpBridge.Authorize(HttpContext, accessKey, configuration["Sms:DemoAccessKey"]))
        {
            ModelState.AddModelError(string.Empty, "Khóa truy cập thử nghiệm không hợp lệ.");
            return View();
        }
        TempData["SuccessMessage"] = "Đã mở phiên thử nghiệm OTP.";
        return RedirectToAction("Index", "Home");
    }
}
