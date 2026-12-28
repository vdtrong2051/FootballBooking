namespace FootballBooking.Infrastructure.Identity;

public sealed class SmsOptions
{
    public const string SectionName = "Sms";

    public string Provider { get; set; } = string.Empty;
    public bool AllowDemoOtp { get; set; }
    public bool IsRealProduction { get; set; }
    public TwilioOptions Twilio { get; set; } = new();

    public sealed class TwilioOptions
    {
        public string AccountSid { get; set; } = string.Empty;
        public string AuthToken { get; set; } = string.Empty;
        public string From { get; set; } = string.Empty;
    }
}

public sealed record OtpSendResult(
    bool Succeeded,
    bool Delivered,
    string Message,
    int CooldownSecondsRemaining = 0,
    string? DemoOtpCode = null);
