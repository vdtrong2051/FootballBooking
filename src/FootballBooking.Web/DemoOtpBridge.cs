using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace FootballBooking.Web;

// Tickets live on the server. A copied ticket alone cannot reveal an OTP or be
// consumed in another authorized browser session. Multiple instances fail closed.
public sealed class DemoOtpTickets
{
    private sealed record Ticket(string Session, string Flow, string Subject, string Code, DateTimeOffset Expires);
    private readonly ConcurrentDictionary<string, Ticket> _tickets = new();

    public string Issue(string session, string flow, string subject, string code, DateTimeOffset now)
    {
        foreach (var item in _tickets.Where(item => item.Value.Expires <= now))
            _tickets.TryRemove(item.Key, out _);
        if (_tickets.Count >= 4096) throw new InvalidOperationException("Đã đạt giới hạn phiên Demo.");
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _tickets[id] = new Ticket(session, flow, subject, code, now.AddMinutes(5));
        return id;
    }

    public string? Consume(string id, string session, string flow, string subject, DateTimeOffset now)
    {
        if (!_tickets.TryGetValue(id, out var ticket) || ticket.Expires <= now
            || ticket.Session != session || ticket.Flow != flow || ticket.Subject != subject)
            return null;
        return _tickets.TryRemove(id, out var consumed) ? consumed.Code : null;
    }
}

public static class DemoOtpBridge
{
    public const string CookieName = "fb_demo_otp";
    private const string ProtectorPurpose = "FootballBooking.DemoOtpBridge.v2";
    private const string SessionKey = "FootballBooking.DemoAccess";

    public static string? AuthorizedSession(HttpContext context)
    {
        var value = context.Session.GetString(SessionKey);
        if (value is null) return null;
        var parts = value.Split('|');
        return parts.Length == 2 && long.TryParse(parts[1], out var expiry)
            && DateTimeOffset.UtcNow.ToUnixTimeSeconds() < expiry ? parts[0] : null;
    }

    public static bool Authorize(HttpContext context, string? supplied, string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured) || configured.Length < 32 || supplied is null)
            return false;
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(configured));
        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(supplied));
        if (!CryptographicOperations.FixedTimeEquals(expected, actual)) return false;
        var session = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        context.Session.SetString(SessionKey, $"{session}|{DateTimeOffset.UtcNow.AddHours(2).ToUnixTimeSeconds()}");
        return true;
    }

    public static void Issue(IDataProtectionProvider provider, HttpRequest request, HttpResponse response,
        string flow, string subject, string? code)
    {
        var context = request.HttpContext;
        var session = AuthorizedSession(context);
        if (session is null || code is null || code.Length != 6 || !code.All(char.IsAsciiDigit)) return;
        var id = context.RequestServices.GetRequiredService<DemoOtpTickets>()
            .Issue(session, flow, subject, code, DateTimeOffset.UtcNow);
        var payload = provider.CreateProtector(ProtectorPurpose).Protect(id);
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

    public static string? Consume(IDataProtectionProvider provider, HttpRequest request, HttpResponse response,
        string flow, string subject)
    {
        response.Headers.CacheControl = "no-store";
        var session = AuthorizedSession(request.HttpContext);
        if (session is null || !request.Cookies.TryGetValue(CookieName, out var raw)) return null;
        response.Cookies.Delete(CookieName, new CookieOptions { Path = "/" });
        string id;
        try { id = provider.CreateProtector(ProtectorPurpose).Unprotect(raw); }
        catch (CryptographicException) { return null; }
        return request.HttpContext.RequestServices.GetRequiredService<DemoOtpTickets>()
            .Consume(id, session, flow, subject, DateTimeOffset.UtcNow);
    }
}
