using System.Text.RegularExpressions;
using FootballBooking.Domain.Bookings;

namespace FootballBooking.Application.Payments;

public sealed class PaymentOptions
{
    public const string SectionName = "Payments";
    // Values are pasted into a hosting dashboard, so stray spaces are dropped.
    public string? BankBin { get; set => field = WithoutSpaces(value); }
    /// <summary>Optional, shown to customers who type the transfer by hand.</summary>
    public string? BankName { get; set => field = value?.Trim(); }
    public string? AccountNumber { get; set => field = WithoutSpaces(value); }
    public string? AccountName { get; set => field = value?.Trim(); }
    public bool EnableDemoGateway { get; set; }
    // Fail-safe: real bank QR is disabled unless explicitly enabled in non-DEV.
    public bool EnableRealBankQr { get; set; }
    // Development only, with an explicit RFC1918 IPv4 base URL supplied on launch.
    public bool EnableLanDemo { get; set; }
    public string? LanBaseUrl { get; set; }
    public string? DemoWebhookSecret { get; set; }

    public bool HasBankAccount => Regex.IsMatch(BankBin ?? string.Empty, @"^\d{6}\z")
        && Regex.IsMatch(AccountNumber ?? string.Empty, @"^[A-Za-z0-9]{6,19}\z")
        && !string.IsNullOrWhiteSpace(AccountName);

    /// <summary>VietQR and bank transfer to the real account. Never offered in Development.</summary>
    public bool CanReceiveBankTransfer(bool isDevelopment)
        => !isDevelopment && EnableRealBankQr && HasBankAccount;

    /// <summary>Whether a VietQR/bank transfer choice leads anywhere; other methods are not decided here.</summary>
    public bool IsBankMethodAvailable(PaymentMethod method, bool isDevelopment)
        => method is not (PaymentMethod.VietQr or PaymentMethod.BankTransfer)
            || CanReceiveBankTransfer(isDevelopment)
            || (method == PaymentMethod.VietQr && isDevelopment && EnableLanDemo);

    private static string? WithoutSpaces(string? value)
        => value is null ? null : Regex.Replace(value, @"\s", string.Empty);
}
