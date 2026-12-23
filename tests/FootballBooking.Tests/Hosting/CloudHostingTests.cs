using System.Net;
using FootballBooking.Infrastructure;
using FootballBooking.Infrastructure.Data;
using FootballBooking.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace FootballBooking.Tests.Hosting;

/// <summary>None of these open a database connection.</summary>
public sealed class CloudHostingTests
{
    [Fact]
    public void Origins_AreTrimmedOfSpacesAndTrailingSlashes()
        => Assert.Equal(["https://a.vercel.app", "http://localhost:3000"],
            CloudHosting.ParseOrigins(" https://a.vercel.app/ , http://localhost:3000,, https://a.vercel.app"));

    [Fact]
    public void Database_UsesTlsOnTiDbPort_WhenConfigured()
    {
        var connection = Resolve(new() { ["DB_HOST"] = "db.example", ["DB_PORT"] = "4000", ["DB_SSL"] = "true" });

        Assert.Equal(("db.example", 4000u, "app", "x.root", MySqlSslMode.VerifyFull),
            (connection.Server, connection.Port, connection.Database, connection.UserID, connection.SslMode));
    }

    [Fact]
    public void Database_DefaultsToLocalPort3306()
        => Assert.Equal(3306u, Resolve(new() { ["DB_HOST"] = "db" }).Port);

    [Fact]
    public void Database_ReportsTheMissingVariable()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Resolve(new() { ["DB_HOST"] = "db", ["DB_PASSWORD"] = "" }));
        Assert.Contains("DB_PASSWORD", error.Message);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    public async Task Health_ReturnsOk(string method)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), "/health"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("https://site.vercel.app", true)]
    [InlineData("https://other.example", false)]
    public async Task Cors_OnlyAllowsConfiguredOrigins(string origin, bool allowed)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("Origin", origin);
        using var response = await client.SendAsync(request);
        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task LoginRedirect_BehindProxy_StaysOnTheVisitorsHost()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var response = await client.GetAsync("/admin/dashboard");
        Assert.Equal("/admin/login?ReturnUrl=%2Fadmin%2Fdashboard", response.Headers.Location?.OriginalString);
    }

    private static WebApplicationFactory<Program> CreateFactory()
        => new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Testing")
            .UseSetting("BEHIND_PROXY", "true")
            .UseSetting("CORS_ALLOWED_ORIGINS", "https://site.vercel.app/"));

    private static MySqlConnectionStringBuilder Resolve(Dictionary<string, string?> values)
    {
        values.TryAdd("DB_NAME", "app");
        values.TryAdd("DB_USER", "x.root");
        values.TryAdd("DB_PASSWORD", "unit-test");
        var services = new ServiceCollection();
        services.AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        return new(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.GetConnectionString()!);
    }
}
