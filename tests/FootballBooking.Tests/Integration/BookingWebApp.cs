using System.Net;
using System.Text.RegularExpressions;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Security;
using FootballBooking.Application.Common.Time;
using FootballBooking.Domain.Bookings;
using FootballBooking.Domain.Payments;
using FootballBooking.Infrastructure.Bookings;
using FootballBooking.Infrastructure.Data;
using FootballBooking.Infrastructure.Identity;
using FootballBooking.Infrastructure.SeedData;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FootballBooking.Tests.Integration;

/// <summary>The real website on the test database, driven through its pages like a browser would.</summary>
internal sealed class BookingWebApp : WebApplicationFactory<Program>
{
    private const string OwnerEmail = "owner@test.local";
    private const string OwnerPassword = "OwnerPassword1!";
    private readonly IReadOnlyDictionary<string, string> _settings;

    private BookingWebApp(IReadOnlyDictionary<string, string> settings) => _settings = settings;

    public ShiftedClock Clock { get; } = new();

    /// <summary>Tomorrow in Vietnam: always bookable and always too early to check in.</summary>
    public static DateOnly Tomorrow
        => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime).AddDays(1);

    public static async Task<BookingWebApp> CreateAsync(IReadOnlyDictionary<string, string>? settings = null)
    {
        await (await MySqlTestDatabase.CreateCleanContextAsync()).DisposeAsync();
        var app = new BookingWebApp(settings ?? new Dictionary<string, string>());
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DevelopmentFieldSeeder>().SeedAsync();
        return app;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseContentRoot(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "..", "..", "..", "..", "..", "src", "FootballBooking.Web")));
        foreach (var (key, value) in _settings) builder.UseSetting(key, value);
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions>();
            services.AddSingleton(MySqlTestDatabase.Options());
            services.AddSingleton<DbContextOptions>(sp => sp.GetRequiredService<DbContextOptions<ApplicationDbContext>>());
            services.AddDbContext<ApplicationDbContext>();
            services.RemoveAll<IBookingWriteLock>();
            services.AddSingleton<IBookingWriteLock>(_ => new MySqlBookingWriteLock(MySqlTestDatabase.ConnectionString));
            services.RemoveAll<ISystemClock>();
            services.AddSingleton<ISystemClock>(Clock);
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
        });
    }

    public async Task<HttpClient> LoginAsOwnerAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            if (!await roles.RoleExistsAsync(ApplicationRoles.Owner))
                Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(ApplicationRoles.Owner))).Succeeded);
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var owner = new ApplicationUser { UserName = OwnerEmail, Email = OwnerEmail, FullName = "Chủ sân" };
            Assert.True((await users.CreateAsync(owner, OwnerPassword)).Succeeded);
            Assert.True((await users.AddToRoleAsync(owner, ApplicationRoles.Owner)).Succeeded);
        }

        var client = CreateClient();
        await SubmitAsync(client, "/admin/login", "/admin/login", ("Email", OwnerEmail), ("Password", OwnerPassword));
        return client;
    }

    /// <summary>Books through the public form, so the client owns the booking afterwards.</summary>
    public async Task<Booking> BookAsync(HttpClient client, int startMinute, PaymentMethod method = PaymentMethod.VietQr)
    {
        Guid fieldId;
        await using (var scope = Services.CreateAsyncScope())
            fieldId = (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Fields.SingleAsync(x => x.Code == "F5A")).Id;
        var page = await SubmitAsync(client, "/booking", "/booking",
            ("FieldId", fieldId.ToString()),
            ("BookingDateText", Tomorrow.ToString("dd/MM/yyyy")),
            ("StartMinute", startMinute.ToString()),
            ("DurationMinutes", "60"),
            ("CustomerName", "Khách thử"),
            ("CustomerPhone", "0901234567"),
            ("PreferredPaymentMethod", method.ToString()));
        Assert.Contains("Đã nhận yêu cầu đặt sân", page);
        return await FindBookingAsync(x => x.StartMinute == startMinute);
    }

    public async Task<Booking> FindBookingAsync(System.Linq.Expressions.Expression<Func<Booking, bool>> filter)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Bookings.AsNoTracking().SingleAsync(filter);
    }

    public async Task<PaymentAttempt> FindAttemptAsync(Guid bookingId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<PaymentAttempt>().AsNoTracking()
            .SingleAsync(x => x.BookingId == bookingId && x.Status == PaymentAttemptStatus.Pending);
    }

    public async Task<IReadOnlyList<PaymentRecord>> ListPaymentsAsync(Guid bookingId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Payments.AsNoTracking()
            .Where(x => x.BookingId == bookingId).ToListAsync();
    }

    /// <summary>Prices depend on the weekday, so tests never hard-code the deposit.</summary>
    public static long DepositOf(Booking booking)
        => BookingDepositPolicy.RequiredAmount(booking.TotalAmount, new BookingPolicyOptions());

    public static async Task<string> GetPageAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    /// <summary>Submits a form with the anti-forgery token of <paramref name="formPage"/> and returns the page it lands on.</summary>
    public static async Task<string> SubmitAsync(HttpClient client, string formPage, string action, params (string Key, string Value)[] fields)
    {
        var token = Regex.Match(await GetPageAsync(client, formPage),
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var form = fields.Select(x => KeyValuePair.Create(x.Key, x.Value))
            .Append(KeyValuePair.Create("__RequestVerificationToken", token));
        using var response = await client.PostAsync(action, new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    /// <summary>Real time plus an offset: pages compare hold deadlines with the real clock.</summary>
    internal sealed class ShiftedClock : ISystemClock
    {
        public TimeSpan Offset { get; private set; }
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow + Offset;

        public void Advance(int minutes) => Offset += TimeSpan.FromMinutes(minutes);

        public void MoveTo(DateOnly vietnamDay, int minute)
            => Offset = new DateTimeOffset(vietnamDay.ToDateTime(TimeOnly.MinValue).AddMinutes(minute), TimeSpan.FromHours(7)) - DateTimeOffset.UtcNow;
    }
}
