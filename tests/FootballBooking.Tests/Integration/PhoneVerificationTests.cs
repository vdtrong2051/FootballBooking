using FootballBooking.Application.Common.Time;
using FootballBooking.Domain.Users;
using FootballBooking.Infrastructure.Data;
using FootballBooking.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FootballBooking.Tests.Integration;

public sealed class PhoneVerificationTests
{
    [Theory]
    [InlineData("0901 234 567", "0901234567")]
    [InlineData("+84 901 234 567", "0901234567")]
    [InlineData("123456", null)]
    public void NormalizePhone_ParsesVietnameseNumbers(string input, string? expected)
        => Assert.Equal(expected, VietnamPhone.Normalize(input));

    [Fact]
    public async Task AccountVerification_WhenCodeCorrect_ActivatesOtherwiseInactiveUser()
    {
        await using var db = await MySqlTestDatabase.CreateCleanContextAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new FixedClock());
        services.AddSingleton<ISystemClock>(sp => sp.GetRequiredService<FixedClock>());
        services.AddSingleton<IPhoneSmsSender, CapturingSms>();
        services.AddDbContext<ApplicationDbContext>(o => o.UseMySQL(MySqlTestDatabase.ConnectionString));
        services.AddIdentity<ApplicationUser, IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();
        services.AddScoped<PhoneOtpService>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var service = scope.ServiceProvider.GetRequiredService<PhoneOtpService>();
        var capture = scope.ServiceProvider.GetRequiredService<IPhoneSmsSender>() as CapturingSms;
        var now = DateTimeOffset.UtcNow;
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), UserName = "otp@example.local", Email = "otp@example.local",
            FullName = "Test OTP", PhoneNumber = "0901234567", AccountStatus = AccountStatus.Inactive,
            EmailConfirmed = false, PhoneNumberConfirmed = false, CreatedAtUtc = now, UpdatedAtUtc = now
        };
        Assert.True((await users.CreateAsync(user, "Password1!")).Succeeded);
        Assert.True((await service.SendAsync(user)).Success);
        Assert.NotNull(capture);
        Assert.NotNull(capture!.LastMessage);
        // The actual OTP is the six-digit code embedded in the captured SMS body.
        var match = System.Text.RegularExpressions.Regex.Match(capture.LastMessage!, @"\b\d{6}\b");
        Assert.True(match.Success);
        Assert.False((await service.VerifyAsync(user, "000000" == match.Value ? "111111" : "000000")).Success);
        Assert.False(user.PhoneNumberConfirmed);
        Assert.True((await service.VerifyAsync(user, match.Value)).Success);
        Assert.True(user.PhoneNumberConfirmed);
        Assert.Equal(AccountStatus.Active, user.AccountStatus);
    }

    [Fact]
    public async Task PhoneChange_WithMySqlRetryStrategy_PersistsNewPhoneAndReleasesOldLogin()
    {
        await using var db = await MySqlTestDatabase.CreateCleanContextAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ISystemClock, FixedClock>();
        services.AddSingleton<IPhoneSmsSender, CapturingSms>();
        services.AddDbContext<ApplicationDbContext>(o => o.UseMySQL(
            MySqlTestDatabase.ConnectionString, mysql => mysql.EnableRetryOnFailure()));
        services.AddIdentity<ApplicationUser, IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ApplicationDbContext>().AddDefaultTokenProviders();
        services.AddScoped<PhoneChangeOtpService>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var service = scope.ServiceProvider.GetRequiredService<PhoneChangeOtpService>();
        var sms = (CapturingSms)scope.ServiceProvider.GetRequiredService<IPhoneSmsSender>();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), UserName = "change@example.com", Email = "change@example.com",
            FullName = "Khách kiểm thử", PhoneNumber = "0901234567", PhoneNumberConfirmed = true,
            AccountStatus = AccountStatus.Active, CreatedAtUtc = DateTimeOffset.UtcNow, UpdatedAtUtc = DateTimeOffset.UtcNow
        };
        Assert.True((await users.CreateAsync(user, "Password1!")).Succeeded);
        Assert.True((await users.AddLoginAsync(user,
            new UserLoginInfo("FootballBooking.Phone", "0901234567", "Test"))).Succeeded);
        Assert.True((await service.BeginWithResultAsync(user, "0912345678")).Succeeded);
        var code = System.Text.RegularExpressions.Regex.Match(sms.LastMessage!, @"\b\d{6}\b").Value;
        Assert.False((await service.VerifyAsync(user, code == "000000" ? "111111" : "000000")).Success);
        Assert.True((await service.VerifyAsync(user, code)).Success);
        var updated = await users.FindByIdAsync(user.Id.ToString());
        Assert.Equal("0912345678", updated!.PhoneNumber);
        Assert.Null(await users.FindByLoginAsync("FootballBooking.Phone", "0901234567"));
        Assert.Equal(user.Id, (await users.FindByLoginAsync("FootballBooking.Phone", "0912345678"))!.Id);
    }

    [Fact]
    public async Task RegistrationOtp_FailedDeliveryRollsBack_ExpiredAndExhaustedChallengesAreRejected()
    {
        await using var db = await MySqlTestDatabase.CreateCleanContextAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ISystemClock, FixedClock>();
        services.AddSingleton<FailingSms>();
        services.AddSingleton<IPhoneSmsSender>(p => p.GetRequiredService<FailingSms>());
        services.AddDbContext<ApplicationDbContext>(o => o.UseMySQL(MySqlTestDatabase.ConnectionString));
        services.AddIdentity<ApplicationUser, IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ApplicationDbContext>().AddDefaultTokenProviders();
        services.AddScoped<PhoneOtpService>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var otp = scope.ServiceProvider.GetRequiredService<PhoneOtpService>();
        var sms = scope.ServiceProvider.GetRequiredService<FailingSms>();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), UserName = "failure@example.com", Email = "failure@example.com",
            FullName = "Khách kiểm thử", PhoneNumber = "0901234567", AccountStatus = AccountStatus.Inactive,
            CreatedAtUtc = DateTimeOffset.UtcNow, UpdatedAtUtc = DateTimeOffset.UtcNow
        };
        Assert.True((await users.CreateAsync(user, "Password1!")).Succeeded);
        Assert.False((await otp.SendWithResultAsync(user)).Succeeded);
        Assert.Null(await users.GetAuthenticationTokenAsync(user, "FootballBooking.PhoneOtp", "Challenge"));
        sms.Fail = false;
        Assert.True((await otp.SendWithResultAsync(user)).Succeeded);
        var code = System.Text.RegularExpressions.Regex.Match(sms.Message!, @"\b\d{6}\b").Value;
        var now = DateTimeOffset.UtcNow;
        await users.SetAuthenticationTokenAsync(user, "FootballBooking.PhoneOtp", "Challenge",
            $"{now.AddSeconds(-1).ToUnixTimeSeconds()}|{now.AddMinutes(-6).ToUnixTimeSeconds()}|0");
        Assert.Contains("hết hạn", (await otp.VerifyAsync(user, code)).Error);
        await users.SetAuthenticationTokenAsync(user, "FootballBooking.PhoneOtp", "Challenge",
            $"{now.AddMinutes(5).ToUnixTimeSeconds()}|{now.ToUnixTimeSeconds()}|0");
        var wrong = code == "000000" ? "111111" : "000000";
        for (var attempt = 0; attempt < 5; attempt++)
            Assert.False((await otp.VerifyAsync(user, wrong)).Success);
        Assert.Contains("vượt quá", (await otp.VerifyAsync(user, code)).Error);
        Assert.False(user.PhoneNumberConfirmed);
    }

    private sealed class FixedClock : ISystemClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }

    private sealed class CapturingSms : IPhoneSmsSender
    {
        public bool IsConfigured => true;
        public string? LastMessage { get; private set; }
        public Task SendAsync(string phone, string message, CancellationToken cancellationToken = default)
        {
            LastMessage = message;
            return Task.CompletedTask;
        }
    }

    private sealed class FailingSms : IPhoneSmsSender
    {
        public bool IsConfigured => true;
        public bool Fail { get; set; } = true;
        public string? Message { get; private set; }
        public Task SendAsync(string phone, string message, CancellationToken cancellationToken = default)
        {
            if (Fail) throw new InvalidOperationException("Test provider failure");
            Message = message;
            return Task.CompletedTask;
        }
    }
}
