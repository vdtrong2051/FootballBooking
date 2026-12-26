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
