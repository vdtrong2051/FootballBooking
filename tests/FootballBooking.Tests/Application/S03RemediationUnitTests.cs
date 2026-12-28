using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Formatting;
using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Reports;
using FootballBooking.Domain.Bookings;
using FootballBooking.Infrastructure.Identity;
using FootballBooking.Web.Areas.Admin.Controllers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace FootballBooking.Tests.Application;

public sealed class S03RemediationUnitTests
{
    [Theory]
    [InlineData("00:00", 0)]
    [InlineData("06:00", 360)]
    [InlineData("18:30", 1110)]
    [InlineData("23:00", 1380)]
    [InlineData("23:30", 1410)]
    [InlineData("23:59", 1439)]
    [InlineData("24:00", 1440)]
    [InlineData("24:01", null)]
    [InlineData("25:00", null)]
    [InlineData("12:60", null)]
    [InlineData("-01:00", null)]
    [InlineData("6:5", null)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    public void ParseMinute_HandlesBoundaryAndInvalidInputs(string input, int? expected)
        => Assert.Equal(expected, VietnameseDisplay.ParseMinute(input));

    [Fact]
    public void FormatHelpers_UseVietnameseCommaSeparator()
    {
        Assert.Equal("12,5%", VietnameseDisplay.Percentage(1250));
        Assert.Equal("1,5 giờ", VietnameseDisplay.Hours(90));
        Assert.Equal("360 -> 06:00", $"360 -> {VietnameseDisplay.Minute(360)}");
        Assert.Equal("1440 -> 24:00", $"1440 -> {VietnameseDisplay.Minute(1440)}");
    }

    [Theory]
    [InlineData("Production", "", false, false, false, false, "Disabled")]
    [InlineData("Production", "Console", false, false, false, false, "Disabled")]
    [InlineData("Development", "Console", false, false, true, false, "Console")]
    [InlineData("Production", "DemoAlert", false, false, false, false, "Disabled")]
    [InlineData("Production", "DemoAlert", true, true, false, false, "Disabled")]
    [InlineData("Production", "DemoAlert", true, false, true, true, "DemoAlert")]
    [InlineData("Development", "DemoAlert", true, false, true, true, "DemoAlert")]
    [InlineData("Production", "Twilio", false, true, false, false, "Disabled")]
    public void PhoneSmsSender_EnforcesStrictModeGating(
        string envName,
        string provider,
        bool allowDemo,
        bool isRealProd,
        bool expectedConfigured,
        bool expectedDemoMode,
        string expectedActiveMode)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sms:Provider"] = provider,
            ["Sms:AllowDemoOtp"] = allowDemo.ToString(),
            ["Sms:IsRealProduction"] = isRealProd.ToString(),
            ["Sms:DemoAccessKey"] = new string('x', 32),
            ["Sms:DemoDatabaseName"] = "football_booking_s04_demo_test",
            ["ConnectionStrings:DefaultConnection"] = "Server=localhost;Database=football_booking_s04_demo_test"
        }).Build();
        var env = new StubHostEnvironment { EnvironmentName = envName };
        var sender = new PhoneSmsSender(new HttpClient(), config, env, NullLogger<PhoneSmsSender>.Instance);

        Assert.Equal(expectedConfigured, sender.IsConfigured);
        Assert.Equal(expectedDemoMode, sender.IsDemoAlertMode);
        Assert.Equal(expectedActiveMode, sender.ActiveMode);
    }

    [Fact]
    public void PhoneSmsSender_TwilioMode_ConfiguredOnlyWhenAllCredentialsPresent()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sms:Provider"] = "Twilio",
            ["Sms:Twilio:AccountSid"] = "AC_FAKE_SID",
            ["Sms:Twilio:AuthToken"] = "FAKE_TOKEN",
            ["Sms:Twilio:From"] = "+15005550006"
        }).Build();
        var sender = new PhoneSmsSender(new HttpClient(), config, new StubHostEnvironment { EnvironmentName = "Production" }, NullLogger<PhoneSmsSender>.Instance);

        Assert.True(sender.IsConfigured);
        Assert.False(sender.IsDemoAlertMode);
        Assert.Equal("Twilio", sender.ActiveMode);
    }

    [Fact]
    public void ScheduleBuildWorkItems_FiltersPastTodayAndBalancesGroups()
    {
        var today = new DateOnly(2026, 12, 28);
        var currentMinute = 14 * 60; // 14:00
        var bookings = new List<BookingSummaryDto>
        {
            MakeSummary("PEND-1", today, 15 * 60, BookingStatus.PendingPayment, PaymentStatus.Unpaid),
            MakeSummary("PEND-2", today, 16 * 60, BookingStatus.PendingPayment, PaymentStatus.Unpaid),
            MakeSummary("PEND-3", today, 17 * 60, BookingStatus.PendingPayment, PaymentStatus.Unpaid),
            MakeSummary("UNP-1", today, 18 * 60, BookingStatus.Confirmed, PaymentStatus.PartiallyPaid),
            MakeSummary("UNP-2", today, 19 * 60, BookingStatus.CheckedIn, PaymentStatus.PartiallyPaid),
            MakeSummary("UNP-3", today, 20 * 60, BookingStatus.InProgress, PaymentStatus.Unpaid),
            MakeSummary("PAST-1", today, 8 * 60, BookingStatus.Confirmed, PaymentStatus.Paid),
            MakeSummary("UP-TODAY", today, 15 * 60, BookingStatus.Confirmed, PaymentStatus.Paid),
            MakeSummary("UP-TOMORROW", today.AddDays(1), 9 * 60, BookingStatus.Confirmed, PaymentStatus.Paid)
        };

        var (items, total) = ScheduleController.BuildWorkItems(bookings, today, currentMinute);

        Assert.Equal(6, items.Count);
        Assert.Equal(6, items.Select(i => i.Url).Distinct().Count());
        Assert.Equal(2, items.Count(i => i.Title.StartsWith("Chờ cọc")));
        Assert.Equal(2, items.Count(i => i.Title.StartsWith("Chưa thanh toán đủ")));
        Assert.Equal(2, items.Count(i => i.Title.StartsWith("Sắp bắt đầu")));
        Assert.DoesNotContain(items, i => i.Title.Contains("PAST-1"));
        Assert.Contains(items, i => i.Title.Contains("UP-TODAY"));
        Assert.Contains(items, i => i.Title.Contains("UP-TOMORROW"));
        Assert.Equal(8, total);
    }

    [Fact]
    public async Task OwnerDashboard_UpcomingBookings_ExcludesPastAndIncludesTomorrow()
    {
        // 2026-12-28 14:00 ICT = 2026-12-28 07:00 UTC
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 28, 7, 0, 0, TimeSpan.Zero));
        var today = new DateOnly(2026, 12, 28);
        var store = new StubReportStore(
        [
            MakeReportRecord("PAST-DONE", today, 8 * 60, 9 * 60, BookingStatus.Completed, 300000, 0, 0, 0, 300000, 0),
            MakeReportRecord("PAST-CONF", today, 10 * 60, 11 * 60, BookingStatus.Confirmed, 300000, 0, 0, 0, 100000, 0),
            MakeReportRecord("NEXT-TODAY", today, 18 * 60, 19 * 60, BookingStatus.Confirmed, 300000, 0, 0, 0, 100000, 0),
            MakeReportRecord("NEXT-TMR", today.AddDays(1), 7 * 60, 8 * 60, BookingStatus.PendingPayment, 250000, 0, 0, 0, 0, 0)
        ]);

        var service = new ReportService(store, clock);
        var dashboard = await service.GetOwnerDashboardAsync(CancellationToken.None);

        var codes = dashboard.UpcomingBookings.Select(b => b.BookingCode).ToArray();
        Assert.Equal(["NEXT-TODAY", "NEXT-TMR"], codes);
    }

    [Fact]
    public async Task RevenueWaterfall_WithCancelledFeeAndRefund_ReconcilesExactlyToNetPaid()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 28, 7, 0, 0, TimeSpan.Zero));
        var today = new DateOnly(2026, 12, 28);
        var store = new StubReportStore(
        [
            MakeReportRecord("ACT-1", today, 18 * 60, 19 * 60, BookingStatus.Completed, 300000, 50000, 20000, 0, 300000, 0),
            MakeReportRecord("CXL-1", today, 19 * 60, 20 * 60, BookingStatus.Cancelled, 300000, 0, 0, 100000, 150000, 50000)
        ]);

        var service = new ReportService(store, clock);
        var chart = await service.GetRevenueWaterfallChartAsync(today, today, CancellationToken.None);
        var steps = chart.Datasets[0].WaterfallSteps!;
        var totalStep = steps.Single(s => s.IsTotal);
        var deltaSum = steps.Where(s => !s.IsTotal).Sum(s => s.Delta);

        // Active net paid = 300,000; Cancelled net paid = 150,000 - 50,000 = 100,000 => Total = 400,000
        Assert.Equal(400_000L, totalStep.End);
        Assert.Equal(totalStep.End, deltaSum);
    }

    [Fact]
    public async Task RevenueReports_IncludeNoShowAndCancelledReceipts_AndReconcileToLedger()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 28, 7, 0, 0, TimeSpan.Zero));
        var date = new DateOnly(2026, 12, 28);
        var store = new StubReportStore(
        [
            MakeReportRecord("DONE", date, 360, 420, BookingStatus.Completed, 300000, 0, 0, 0, 300000, 0),
            MakeReportRecord("NO-SHOW", date, 420, 480, BookingStatus.NoShow, 200000, 0, 0, 0, 200000, 0),
            MakeReportRecord("CANCEL-FEE", date, 480, 540, BookingStatus.Cancelled, 300000, 0, 0, 30000, 300000, 270000),
            MakeReportRecord("CANCEL-PARTIAL", date, 540, 600, BookingStatus.Cancelled, 100000, 0, 0, 0, 100000, 80000)
        ]);
        var service = new ReportService(store, clock);
        var report = await service.GetOwnerReportAsync(date, date, CancellationToken.None);
        Assert.Equal(VietnameseDisplay.Money(550000), report.Metrics[0].Value);
        var chart = await service.GetRevenueChartAsync(date, date, CancellationToken.None);
        Assert.Equal(550000, chart.Datasets[0].WaterfallSteps!.Single(s => s.IsTotal).End);
        var waterfall = await service.GetRevenueWaterfallChartAsync(date, date, CancellationToken.None);
        var steps = waterfall.Datasets[0].WaterfallSteps!;
        Assert.Equal(550000, steps.Single(s => s.IsTotal).End);
        Assert.Equal(550000, steps.Where(s => !s.IsTotal).Sum(s => s.Delta));
    }

    private static BookingSummaryDto MakeSummary(string code, DateOnly date, int start, BookingStatus status, PaymentStatus payment)
        => new(Guid.NewGuid(), code, "Sân 5A", date, start, start + 60, "Khách Demo", "0901234567", status, payment, 300000, DateTimeOffset.UtcNow);

    private static ReportBookingRecordDto MakeReportRecord(
        string code, DateOnly date, int start, int end, BookingStatus status,
        long court, long service, long discount, long cancelFee, long paid, long refunded)
        => new(Guid.NewGuid(), code, "Sân 5A", date, start, end, "Khách Demo", status,
            paid >= court + service - discount ? PaymentStatus.Paid : PaymentStatus.PartiallyPaid,
            court, service, discount, cancelFee, court + service - discount + cancelFee, paid, refunded, []);

    private sealed class FixedClock(DateTimeOffset now) : ISystemClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "FootballBooking.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class StubReportStore(IReadOnlyList<ReportBookingRecordDto> records) : IReportStore
    {
        public Task<IReadOnlyList<ReportBookingRecordDto>> ListBookingsAsync(DateOnly fromDate, DateOnly endExclusive, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ReportBookingRecordDto>>(records.Where(r => r.BookingDate >= fromDate && r.BookingDate < endExclusive).ToArray());

        public Task<IReadOnlyList<ReportFieldCapacityDto>> ListFieldCapacitiesAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ReportFieldCapacityDto>>([]);

        public Task<IReadOnlyList<ReportFieldBlockDto>> ListFieldBlocksAsync(DateOnly fromDate, DateOnly endExclusive, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ReportFieldBlockDto>>([]);
    }
}
