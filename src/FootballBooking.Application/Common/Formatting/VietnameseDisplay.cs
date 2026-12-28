using System.Globalization;

namespace FootballBooking.Application.Common.Formatting;

public static class VietnameseDisplay
{
    private static readonly CultureInfo Culture = CreateCulture();
    private static readonly TimeSpan BusinessOffset = TimeSpan.FromHours(7);

    private static CultureInfo CreateCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NumberDecimalSeparator = ",";
        return CultureInfo.ReadOnly(culture);
    }

    public static string Money(long amount) => amount.ToString("N0", Culture) + " ₫";
    public static string Discount(long amount) => amount > 0 ? Money(-amount) : Money(0);
    public static string Percentage(long hundredths) => (hundredths / 100m).ToString("0.##", Culture) + "%";
    public static string Date(DateOnly date) => date.ToString("dd/MM/yyyy", Culture);
    public static string Minute(int minute) => FormattableString.Invariant($"{minute / 60:00}:{minute % 60:00}");
    public static string Minute(int? minute) => minute is null ? "--:--" : Minute(minute.Value);

    /// <summary>
    /// Parses 24-hour HH:mm text into minute offset [0..1440]. Explicitly supports 24:00 -> 1440
    /// without rolling back to 00:00, and rejects 24:01+, hour &gt; 24, minute &gt; 59, or malformed text.
    /// </summary>
    public static int? ParseMinute(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        var parts = trimmed.Split(':');
        if (parts.Length != 2
            || parts[0].Length is < 1 or > 2
            || parts[1].Length != 2
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hour)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minute))
        {
            return null;
        }

        if (hour == 24 && minute == 0) return 1440;
        if (hour is < 0 or > 23 || minute is < 0 or > 59) return null;
        return hour * 60 + minute;
    }

    public static string Decimal(decimal value, int maxDecimals = 2)
        => value.ToString(maxDecimals <= 0 ? "0" : "0." + new string('#', maxDecimals), Culture);

    public static string Hours(int minutes)
        => Decimal(Math.Round(minutes / 60m, 1), 1) + " giờ";
    public static DateTimeOffset BusinessTime(DateTimeOffset timestamp) => timestamp.ToOffset(BusinessOffset);
    public static DateOnly BusinessDate(DateTimeOffset timestamp) => DateOnly.FromDateTime(BusinessTime(timestamp).DateTime);
    public static string Timestamp(DateTimeOffset timestamp) => BusinessTime(timestamp).ToString("dd/MM/yyyy HH:mm", Culture);
    public static string? Timestamp(DateTimeOffset? timestamp) => timestamp is null ? null : Timestamp(timestamp.Value);
    public static string TimestampDate(DateTimeOffset timestamp) => BusinessTime(timestamp).ToString("dd/MM/yyyy", Culture);
    public static string BusinessInput(DateTimeOffset timestamp)
        => BusinessTime(timestamp).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);

    public static DateTimeOffset? ParseBusinessInput(string? value)
        => DateTime.TryParseExact(value, ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            ? new DateTimeOffset(local, BusinessOffset).ToUniversalTime()
            : null;
}
