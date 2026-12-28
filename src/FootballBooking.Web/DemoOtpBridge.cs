using Microsoft.AspNetCore.DataProtection;

namespace FootballBooking.Web;

/// <summary>
/// Single-use, session-scoped encrypted cookie bridge used exclusively when DemoAlert OTP mode
/// is explicitly enabled on the server. Prevents cross-session OTP retrieval, URL leakage,
/// replay, or caching. Never used in Twilio/Console/production mode.
/// </summary>
public static class DemoOtpBridge
{
    public const string CookieName = "fb_demo_otp";
    private const string ProtectorPurpose = "FootballBooking.S03.DemoOtpBridge.v1";

    public static void Issue(
        IDataProtectionProvider provider,
        HttpRequest request,
        HttpResponse response,
        string flow,
        string subject,
        string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length != 6 || !code.All(char.IsAsciiDigit))
            return;

        var protector = provider.CreateProtector(ProtectorPurpose);
        var expires = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds();
        var payload = protector.Protect($"{flow}|{subject}|{code}|{expires}");
        response.Headers.CacheControl = "no-store";
        response.Cookies.Append(CookieName, payload, new CookieOptions
        {
            HttpOnly = true,
            Secure = request.IsHttps,
            SameSite = SameSiteMode.Strict,
            IsEssential = true,
            MaxAge = TimeSpan.FromMinutes(5),
            Path = "/"
        });
    }

    public static string? Consume(
        IDataProtectionProvider provider,
        HttpRequest request,
        HttpResponse response,
        string flow,
        string subject)
    {
        if (!request.Cookies.TryGetValue(CookieName, out var raw))
            return null;

        // Always delete immediately so the code is strictly single-use.
        response.Cookies.Delete(CookieName, new CookieOptions { Path = "/" });

        string decoded;
        try { decoded = provider.CreateProtector(ProtectorPurpose).Unprotect(raw); }
        catch { return null; }

        var parts = decoded.Split('|');
        if (parts.Length != 4
            || !string.Equals(parts[0], flow, StringComparison.Ordinal)
            || !string.Equals(parts[1], subject, StringComparison.Ordinal)
            || parts[2].Length != 6
            || !parts[2].All(char.IsAsciiDigit)
            || !long.TryParse(parts[3], out var expires)
            || DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= expires)
        {
            return null;
        }

        response.Headers.CacheControl = "no-store";
        return parts[2];
    }
}
