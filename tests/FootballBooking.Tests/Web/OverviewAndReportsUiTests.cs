using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using FootballBooking.Application.Common.Security;
using AppClock = FootballBooking.Application.Common.Time.ISystemClock;
using FootballBooking.Application.Reports;
using FootballBooking.Domain.Bookings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FootballBooking.Tests.Web;

public sealed class OverviewAndReportsUiTests
{
    private static readonly Regex MetricMarkRegex = new(
        @"<span\s+class=""fb4c-metric-mark""[^>]*>(?<inner>.*?)</span>",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex ChartCanvasRegex = new(
        @"<canvas\b[^>]*data-report-chart[^>]*>",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex ChartEmptyRegex = new(
        @"data-chart-empty",
        RegexOptions.Compiled);

    [Fact]
    public async Task OwnerDashboard_RendersSvgIconInEveryMetricCardAndEmptyStateForEveryChart()
    {
        await using var factory = CreateFactory(ApplicationRoles.Owner);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/admin/dashboard");
        var html = await response.Content.ReadAsStringAsync();
        var decodedHtml = WebUtility.HtmlDecode(html);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertEveryMetricCardHasSvgIcon(html, expectedCount: 6);
        AssertEveryChartHasEmptyPlaceholder(html, expectedCount: 2);
        Assert.Contains("Doanh thu tháng", decodedHtml);
    }

    [Fact]
    public async Task StaffDashboard_RendersSvgIconInEveryMetricCard()
    {
        await using var factory = CreateFactory(ApplicationRoles.Staff);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/admin/dashboard");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertEveryMetricCardHasSvgIcon(html, expectedCount: 4);
    }

    [Fact]
    public async Task Reports_SevenDayRange_RendersIconsMatchingRangeLabelAndChartEmptyStates()
    {
        await using var factory = CreateFactory(ApplicationRoles.Owner);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/admin/reports?from=2026-12-18&to=2026-12-24");
        var html = await response.Content.ReadAsStringAsync();
        var decodedHtml = WebUtility.HtmlDecode(html);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertEveryMetricCardHasSvgIcon(html, expectedCount: 6);
        AssertEveryChartHasEmptyPlaceholder(html, expectedCount: 4);
        Assert.Contains("Doanh thu 7 ngày", decodedHtml);
        Assert.Contains("Từ 18/12/2026 đến 24/12/2026", decodedHtml);
        Assert.DoesNotContain(">Doanh thu tháng<", decodedHtml);
    }

    private static void AssertEveryMetricCardHasSvgIcon(string html, int expectedCount)
    {
        var matches = MetricMarkRegex.Matches(html);
        Assert.Equal(expectedCount, matches.Count);
        foreach (Match match in matches)
        {
            var inner = match.Groups["inner"].Value;
            Assert.Contains("<svg", inner);
            Assert.Contains("<path", inner);
        }
    }

    private static void AssertEveryChartHasEmptyPlaceholder(string html, int expectedCount)
    {
        var canvases = ChartCanvasRegex.Matches(html);
        var emptyPlaceholders = ChartEmptyRegex.Matches(html);
        Assert.Equal(expectedCount, canvases.Count);
        Assert.Equal(expectedCount, emptyPlaceholders.Count);
    }

    private static WebApplicationFactory<Program> CreateFactory(string role)
    {
        var contentRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "FootballBooking.Web"));

        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseContentRoot(contentRoot);
                builder.ConfigureLogging(logging => logging.ClearProviders());
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IReportStore>();
                    services.AddSingleton<IReportStore, StubReportStore>();
                    services.RemoveAll<AppClock>();
                    services.AddSingleton<AppClock, FixedDecClock>();

                    services.AddAuthentication(options =>
                    {
                        options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                        options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                        options.DefaultScheme = TestAuthHandler.SchemeName;
                    }).AddScheme<TestAuthOptions, TestAuthHandler>(TestAuthHandler.SchemeName, options =>
                    {
                        options.Role = role;
                    });
                });
            });
    }

    private sealed class TestAuthOptions : AuthenticationSchemeOptions
    {
        public string Role { get; set; } = ApplicationRoles.Owner;
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<TestAuthOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<TestAuthOptions>(options, logger, encoder)
    {
        public const string SchemeName = "TestScheme";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "test-user"),
                new(ClaimTypes.Name, "Test Admin"),
                new(ClaimTypes.Role, Options.Role)
            };
            var identity = new ClaimsIdentity(claims, SchemeName);
            var principal = new ClaimsPrincipal(identity);
            var ticket = new AuthenticationTicket(principal, SchemeName);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }

    private sealed class FixedDecClock : AppClock
    {
        public DateTimeOffset UtcNow => new(2026, 12, 24, 4, 0, 0, TimeSpan.Zero);
    }

    private sealed class StubReportStore : IReportStore
    {
        public Task<IReadOnlyList<ReportBookingRecordDto>> ListBookingsAsync(DateOnly fromDate, DateOnly endExclusive, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ReportBookingRecordDto>>([]);

        public Task<IReadOnlyList<ReportFieldCapacityDto>> ListFieldCapacitiesAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ReportFieldCapacityDto>>([
                new("Sân 5A", 0, false, 360, 1380),
                new("Sân 5A", 1, false, 360, 1380),
                new("Sân 5A", 2, false, 360, 1380),
                new("Sân 5A", 3, false, 360, 1380),
                new("Sân 5A", 4, false, 360, 1380),
                new("Sân 5A", 5, false, 360, 1380),
                new("Sân 5A", 6, false, 360, 1380)
            ]);

        public Task<IReadOnlyList<ReportFieldBlockDto>> ListFieldBlocksAsync(DateOnly fromDate, DateOnly endExclusive, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ReportFieldBlockDto>>([]);
    }
}
