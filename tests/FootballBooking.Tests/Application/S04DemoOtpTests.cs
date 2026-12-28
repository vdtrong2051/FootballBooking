using FootballBooking.Web;
using FootballBooking.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace FootballBooking.Tests.Application;

public sealed class S04DemoOtpTests
{
    [Fact]
    public void TicketRequiresMatchingSessionFlowAndSubject_AndIsConsumedOnce()
    {
        var tickets = new DemoOtpTickets();
        var now = DateTimeOffset.UtcNow;
        var id = tickets.Issue("session-a", "register", "subject-a", "123456", now);

        Assert.Null(tickets.Consume(id, "session-b", "register", "subject-a", now));
        Assert.Null(tickets.Consume(id, "session-a", "guest", "subject-a", now));
        Assert.Null(tickets.Consume(id, "session-a", "register", "subject-b", now));
        Assert.Equal("123456", tickets.Consume(id, "session-a", "register", "subject-a", now));
        Assert.Null(tickets.Consume(id, "session-a", "register", "subject-a", now));
    }

    [Fact]
    public void ExpiredTicketCannotBeConsumed()
    {
        var tickets = new DemoOtpTickets();
        var now = DateTimeOffset.UtcNow;
        var id = tickets.Issue("session", "guest", "booking", "123456", now);
        Assert.Null(tickets.Consume(id, "session", "guest", "booking", now.AddMinutes(5)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    public void DemoModeWithoutStrongAccessKeyIsDisabled(string? key)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sms:Provider"] = "DemoAlert",
            ["Sms:AllowDemoOtp"] = "true",
            ["Sms:IsRealProduction"] = "false",
            ["Sms:DemoAccessKey"] = key
        }).Build();
        var environment = new TestEnvironment();
        var sender = new PhoneSmsSender(new HttpClient(), config, environment, NullLogger<PhoneSmsSender>.Instance);
        Assert.False(sender.IsDemoAlertMode);
        Assert.False(sender.IsConfigured);
    }

    [Theory]
    [InlineData("football_booking", "football_booking")]
    [InlineData("football_booking_s04_demo_a", "football_booking_s04_demo_b")]
    [InlineData("football_booking_s04_demo_a", null)]
    public void DemoModeRequiresExplicitMatchingIsolatedDatabase(string actual, string? expected)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sms:Provider"] = "DemoAlert", ["Sms:AllowDemoOtp"] = "true",
            ["Sms:IsRealProduction"] = "false", ["Sms:DemoAccessKey"] = new string('x', 32),
            ["Sms:DemoDatabaseName"] = expected,
            ["ConnectionStrings:DefaultConnection"] = $"Server=localhost;Database={actual}"
        }).Build();
        var sender = new PhoneSmsSender(new HttpClient(), config, new TestEnvironment(), NullLogger<PhoneSmsSender>.Instance);
        Assert.False(sender.IsDemoAlertMode);
    }

    [Fact]
    public void DemoModeAllowsPrimaryDemoDatabaseOnlyWithExplicitConfirmation()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sms:Provider"] = "DemoAlert",
            ["Sms:AllowDemoOtp"] = "true",
            ["Sms:IsRealProduction"] = "false",
            ["Sms:ConfirmDemoTarget"] = "true",
            ["Sms:DemoAccessKey"] = new string('x', 32),
            ["Sms:DemoDatabaseName"] = "football_booking",
            ["ConnectionStrings:DefaultConnection"] = "Server=localhost;Database=football_booking"
        }).Build();
        var sender = new PhoneSmsSender(new HttpClient(), config, new TestEnvironment(), NullLogger<PhoneSmsSender>.Instance);
        Assert.True(sender.IsDemoAlertMode);
        Assert.Equal("DemoAlert", sender.ActiveMode);
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "FootballBooking.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
