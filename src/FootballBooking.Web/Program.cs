using FootballBooking.Application;
using FootballBooking.Application.Bookings;
using FootballBooking.Application.Common.Security;
using FootballBooking.Application.Payments;
using FootballBooking.Infrastructure;
using FootballBooking.Infrastructure.Data;
using FootballBooking.Infrastructure.Identity;
using FootballBooking.Infrastructure.SeedData;
using FootballBooking.Web;
using Microsoft.AspNetCore.Hosting.StaticWebAssets;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var shouldSeedDevelopmentData = args.Any(arg => arg.Equals("--seed-development-data", StringComparison.OrdinalIgnoreCase));
var shouldSeedLocalDemoCustomer = args.Any(arg => arg.Equals("--seed-local-demo-customer", StringComparison.OrdinalIgnoreCase));
var shouldProvisionS04Demo = args.Any(arg => arg.Equals("--s04-provision-demo", StringComparison.OrdinalIgnoreCase));

builder.UsePlatformPort();
var behindProxy = builder.Configuration.IsBehindProxy();
if (behindProxy) builder.AddProxyHeaders();

builder.Logging.ClearProviders();
builder.Logging.AddConsole();

StaticWebAssetsLoader.UseStaticWebAssets(builder.Environment, builder.Configuration);

var bookingPolicy = builder.Configuration
    .GetSection("BookingPolicy")
    .Get<BookingPolicyOptions>() ?? new BookingPolicyOptions();

builder.Services.AddApplication(bookingPolicy);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddControllersWithViews();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = "fb_demo_session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Cookie.IsEssential = true;
    options.IdleTimeout = TimeSpan.FromHours(2);
});
builder.Services.AddSingleton<DemoOtpTickets>();
// Cross-origin reads for the listed sites only; login cookies are never shared across origins.
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(CloudHosting.ParseOrigins(builder.Configuration["CORS_ALLOWED_ORIGINS"]))
    .AllowAnyHeader()
    .AllowAnyMethod()));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("sensitive-booking", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 12, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
    options.AddPolicy("phone-otp", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 8, Window = TimeSpan.FromMinutes(10), QueueLimit = 0
        }));
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("InternalUser", policy => policy.RequireRole(ApplicationRoles.Internal));
    options.AddPolicy("OwnerOnly", policy => policy.RequireRole(ApplicationRoles.Owner));
    options.AddPolicy("CanManageSchedule", policy => policy.RequireAssertion(ctx => StaffPermissions.HasPermission(ctx.User, StaffPermissions.ManageSchedule)));
    options.AddPolicy("CanManagePayments", policy => policy.RequireAssertion(ctx => StaffPermissions.HasPermission(ctx.User, StaffPermissions.ManagePayments)));
    options.AddPolicy("CanAccessBookings", policy => policy.RequireAssertion(ctx =>
        StaffPermissions.HasPermission(ctx.User, StaffPermissions.ManageSchedule)
        || StaffPermissions.HasPermission(ctx.User, StaffPermissions.ManagePayments)));
    options.AddPolicy("CanManageCatalog", policy => policy.RequireAssertion(ctx => StaffPermissions.HasPermission(ctx.User, StaffPermissions.ManageCatalog)));
    options.AddPolicy("CanViewReports", policy => policy.RequireAssertion(ctx => StaffPermissions.HasPermission(ctx.User, StaffPermissions.ViewReports)));
});
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/admin/login";
    options.AccessDeniedPath = "/admin/login";
    options.Events.OnRedirectToLogin = context =>
    {
        var redirectUri = context.Request.Path.StartsWithSegments("/account", StringComparison.OrdinalIgnoreCase)
            ? context.RedirectUri.Replace("/admin/login", "/account/login", StringComparison.OrdinalIgnoreCase)
            : context.RedirectUri;
        context.Response.Redirect(behindProxy ? CloudHosting.ToLocalRedirect(redirectUri) : redirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.Redirect(behindProxy ? CloudHosting.ToLocalRedirect(context.RedirectUri) : context.RedirectUri);
        return Task.CompletedTask;
    };
});

var app = builder.Build();

if (shouldProvisionS04Demo)
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<S04DemoProvisioner>().ProvisionAsync();
    Console.WriteLine("Đã xác minh và cấp tài khoản S04 cho cơ sở dữ liệu demo đã chỉ định.");
    return;
}

if (shouldSeedDevelopmentData)
{
    if (!app.Environment.IsDevelopment())
    {
        throw new InvalidOperationException("Chỉ được seed dữ liệu mẫu khi môi trường là Development.");
    }

    using var seedScope = app.Services.CreateScope();
    var dbContext = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await dbContext.Database.EnsureCreatedAsync();
    var identitySeeder = seedScope.ServiceProvider.GetRequiredService<IdentitySeeder>();
    await identitySeeder.SeedDevelopmentOwnerAsync();
    await seedScope.ServiceProvider.GetRequiredService<DevelopmentFieldSeeder>().SeedAsync();
    await seedScope.ServiceProvider.GetRequiredService<DevelopmentCommerceSeeder>().SeedAsync();
    await seedScope.ServiceProvider.GetRequiredService<DevelopmentOperationsSeeder>().SeedAsync();
    return;
}

if (shouldSeedLocalDemoCustomer)
{
    if (!app.Environment.IsDevelopment())
    {
        throw new InvalidOperationException("Chỉ được tạo tài khoản Customer demo cục bộ khi môi trường là Development.");
    }

    var demoEmail = app.Configuration["DemoCustomer:Email"]?.Trim();
    var demoPhone = VietnamPhone.Normalize(app.Configuration["DemoCustomer:Phone"]);
    var demoPassword = app.Configuration["DemoCustomer:Password"];
    var demoName = app.Configuration["DemoCustomer:FullName"]?.Trim() ?? "Khách hàng Demo";
    if (string.IsNullOrWhiteSpace(demoEmail) || demoPhone is null || string.IsNullOrWhiteSpace(demoPassword))
    {
        throw new InvalidOperationException("Cần cung cấp DemoCustomer__Email, DemoCustomer__Phone và DemoCustomer__Password qua biến môi trường hoặc User Secrets.");
    }

    using var demoScope = app.Services.CreateScope();
    var userManager = demoScope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
    var roleManager = demoScope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.RoleManager<Microsoft.AspNetCore.Identity.IdentityRole<Guid>>>();
    if (!await roleManager.RoleExistsAsync(ApplicationRoles.Customer))
        await roleManager.CreateAsync(new Microsoft.AspNetCore.Identity.IdentityRole<Guid>(ApplicationRoles.Customer));

    var existing = await userManager.FindByEmailAsync(demoEmail);
    if (existing is null)
    {
        var now = DateTimeOffset.UtcNow;
        var customer = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = demoEmail,
            Email = demoEmail,
            PhoneNumber = demoPhone,
            FullName = demoName,
            EmailConfirmed = true,
            PhoneNumberConfirmed = true,
            AccountStatus = FootballBooking.Domain.Users.AccountStatus.Active,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var created = await userManager.CreateAsync(customer, demoPassword);
        if (!created.Succeeded)
            throw new InvalidOperationException("Không thể tạo tài khoản demo cục bộ.");
        await userManager.AddToRoleAsync(customer, ApplicationRoles.Customer);
        await userManager.AddLoginAsync(customer, new Microsoft.AspNetCore.Identity.UserLoginInfo("FootballBooking.Phone", demoPhone, "Local dev synthetic customer"));
        app.Logger.LogInformation("Đã tạo tài khoản Customer demo cục bộ (email đã ẩn khỏi log mặc định).");
    }
    else
    {
        app.Logger.LogInformation("Tài khoản Customer demo cục bộ đã tồn tại; không thay đổi dữ liệu.");
    }
    return;
}

var smsSender = app.Services.GetRequiredService<IPhoneSmsSender>();
if (smsSender.IsDemoAlertMode)
{
    app.Logger.LogWarning("SMS mode = DemoAlert (DEMO ONLY). OTP codes are delivered solely via isolated session alert() — do NOT enable on real customer data.");
}
else if (!smsSender.IsConfigured)
{
    app.Logger.LogWarning("SMS provider is disabled or incomplete (Sms:Provider). OTP registration, phone change, and guest OTP flows will fail closed until configured.");
}

var payments = app.Services.GetRequiredService<PaymentOptions>();
if (payments.EnableRealBankQr && !payments.HasBankAccount)
{
    app.Logger.LogWarning("VietQR and bank transfer stay hidden: Payments__BankBin must be 6 digits, "
        + "Payments__AccountNumber 6-19 letters or digits, and Payments__AccountName must not be empty.");
}

if (behindProxy) app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

var hasHttpsRedirectPort = !string.IsNullOrWhiteSpace(app.Configuration["HTTPS_PORT"])
    || !string.IsNullOrWhiteSpace(app.Configuration["ASPNETCORE_HTTPS_PORTS"])
    || !string.IsNullOrWhiteSpace(app.Configuration["HttpsRedirection:HttpsPort"]);
if (!app.Environment.IsDevelopment() && hasHttpsRedirectPort)
{
    app.UseHttpsRedirection();
}
app.UseRouting();
app.UseCors();
app.UseRateLimiter();
app.UseSession();
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value?.TrimEnd('/').ToLowerInvariant() ?? string.Empty;
    var otpAction = path is "/account/register" or "/account/resend-phone-otp"
        or "/account/change-phone" or "/account/resend-new-phone-otp"
        || (path.StartsWith("/booking/manage/guest/", StringComparison.Ordinal)
            && path.EndsWith("/otp/send", StringComparison.Ordinal));
    if (HttpMethods.IsPost(context.Request.Method) && otpAction
        && smsSender.IsDemoAlertMode && DemoOtpBridge.AuthorizedSession(context) is null)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsync("Vui lòng mở phiên thử nghiệm được cấp quyền tại /demo-access trước khi yêu cầu mã.");
        return;
    }
    await next();
});

app.UseAuthentication();
app.UseAuthorization();

// Wakes the free container; deliberately does not touch the database.
app.MapMethods("/health", ["GET", "HEAD"], () => Results.Ok(new { status = "ok" }));

app.MapStaticAssets();

app.MapControllerRoute(
    name: "admin",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();

public partial class Program;
