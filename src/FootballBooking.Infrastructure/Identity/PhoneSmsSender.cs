using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySqlConnector;

namespace FootballBooking.Infrastructure.Identity;

public interface IPhoneSmsSender
{
    bool IsConfigured { get; }
    bool IsDemoAlertMode => false;
    string ActiveMode => IsConfigured ? "Configured" : "Disabled";
    Task SendAsync(string phone, string message, CancellationToken cancellationToken = default);
}

// Explicit Console mode is DEVELOPMENT ONLY; DemoAlert requires explicit double opt-in and
// is blocked when IsRealProduction=true; Twilio mode sends real SMS.
public sealed class PhoneSmsSender(
    HttpClient client,
    IConfiguration config,
    IHostEnvironment environment,
    ILogger<PhoneSmsSender> logger) : IPhoneSmsSender
{
    private string Mode => config["Sms:Provider"]?.Trim() ?? string.Empty;
    private bool AllowDemoOtp => bool.TryParse(config["Sms:AllowDemoOtp"], out var allow) && allow;
    private bool HasIsolatedDemoDatabase
    {
        get
        {
            var expected = config["Sms:DemoDatabaseName"];
            if (string.IsNullOrWhiteSpace(expected)) return false;
            var isIsolatedDemoName = expected.StartsWith("football_booking_", StringComparison.OrdinalIgnoreCase)
                && expected.Contains("_demo", StringComparison.OrdinalIgnoreCase);
            var isConfirmedPrimaryDemo = string.Equals(expected, "football_booking", StringComparison.OrdinalIgnoreCase)
                && bool.TryParse(config["Sms:ConfirmDemoTarget"], out var confirmed) && confirmed;
            if (!isIsolatedDemoName && !isConfirmedPrimaryDemo) return false;
            try
            {
                var actual = !string.IsNullOrWhiteSpace(config["DB_HOST"])
                    ? config["DB_NAME"]
                    : new MySqlConnectionStringBuilder(config.GetConnectionString("DefaultConnection") ?? "").Database;
                return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException) { return false; }
        }
    }

    public bool IsDemoAlertMode =>
        Mode.Equals("DemoAlert", StringComparison.OrdinalIgnoreCase)
        && AllowDemoOtp
        && bool.TryParse(config["Sms:IsRealProduction"], out var realProduction)
        && !realProduction
        && (config["Sms:DemoAccessKey"]?.Length ?? 0) >= 32
        && HasIsolatedDemoDatabase;

    private bool HasValidTwilioConfig =>
        Mode.Equals("Twilio", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(config["Sms:Twilio:AccountSid"])
        && !string.IsNullOrWhiteSpace(config["Sms:Twilio:AuthToken"])
        && !string.IsNullOrWhiteSpace(config["Sms:Twilio:From"]);

    private bool IsDevConsoleMode =>
        environment.IsDevelopment()
        && Mode.Equals("Console", StringComparison.OrdinalIgnoreCase);

    public bool IsConfigured => IsDevConsoleMode || IsDemoAlertMode || HasValidTwilioConfig;

    public string ActiveMode
    {
        get
        {
            if (IsDevConsoleMode) return "Console";
            if (IsDemoAlertMode) return "DemoAlert";
            if (HasValidTwilioConfig) return "Twilio";
            return "Disabled";
        }
    }

    public async Task SendAsync(string phone, string message, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("SMS provider is not properly configured.");
        }

        if (IsDemoAlertMode)
        {
            // Never log DemoOtpCode; delivery occurs through the isolated per-session cookie + alert().
            logger.LogInformation("DEMO OTP ALERT mode active: suppressed external SMS delivery.");
            return;
        }

        if (IsDevConsoleMode)
        {
            logger.LogWarning("DEVELOPMENT ONLY — SMS delivery suppressed. Use an authorized DemoAlert session for OTP testing.");
            return;
        }

        var sid = config["Sms:Twilio:AccountSid"]!;
        var secret = config["Sms:Twilio:AuthToken"]!;
        var from = config["Sms:Twilio:From"]!;
        var to = phone.StartsWith("0", StringComparison.Ordinal) ? "+84" + phone[1..] : phone;
        var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(sid)}/Messages.json")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["From"] = from,
                ["To"] = to,
                ["Body"] = message
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{sid}:{secret}")));
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}
