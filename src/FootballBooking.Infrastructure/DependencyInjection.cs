using FootballBooking.Application.Bookings;
using FootballBooking.Application.Payments;
using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Fields;
using FootballBooking.Application.Reports;
using FootballBooking.Application.Staff;
using FootballBooking.Infrastructure.Bookings;
using FootballBooking.Infrastructure.Data;
using FootballBooking.Infrastructure.Fields;
using FootballBooking.Infrastructure.Identity;
using FootballBooking.Infrastructure.Payments;
using FootballBooking.Infrastructure.Reports;
using FootballBooking.Infrastructure.SeedData;
using FootballBooking.Infrastructure.Staff;
using FootballBooking.Infrastructure.Time;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace FootballBooking.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var databaseOptions = configuration
            .GetSection(DatabaseOptions.SectionName)
            .Get<DatabaseOptions>() ?? new DatabaseOptions();
        var connectionString = MySqlDatabaseConfiguration.GetConnectionString(configuration);

        var dbOptionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>();
        MySqlDatabaseConfiguration.Configure(dbOptionsBuilder, connectionString, databaseOptions);
        services.AddSingleton(dbOptionsBuilder.Options);
        services.AddSingleton<DbContextOptions>(sp => sp.GetRequiredService<DbContextOptions<ApplicationDbContext>>());
        services.AddDbContext<ApplicationDbContext>();

        services
            .AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = false;
            })
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();

        services.Configure<DevelopmentOwnerOptions>(configuration.GetSection("SeedOwner"));
        services.Configure<DevelopmentInternalUsersOptions>(configuration.GetSection("SeedInternalUsers"));
        services.AddScoped<IdentitySeeder>();
        services.AddHostedService<OwnerBootstrapService>();

        services.AddSingleton<ISystemClock, SystemClock>();
        services.AddSingleton<IBookingWriteLock>(_ => new MySqlBookingWriteLock(connectionString));
        services.AddHttpClient<IPhoneSmsSender, PhoneSmsSender>();
        services.AddScoped<PhoneOtpService>();
        services.AddScoped<PhoneChangeOtpService>();

        services.AddScoped<IFieldStore, EfFieldStore>();
        services.AddScoped<IFieldZoneStore, EfFieldZoneStore>();
        services.AddScoped<IBookingStore, EfBookingStore>();
        services.AddScoped<ICustomerBookingStore, EfCustomerBookingStore>();
        services.AddScoped<GuestBookingOtpService>();
        services.AddScoped<IBookingOperationsStore, EfBookingOperationsStore>();
        services.Configure<PaymentOptions>(configuration.GetSection(PaymentOptions.SectionName));
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<PaymentOptions>>().Value);
        services.AddSingleton(sp => new PaymentEnvironment(sp.GetRequiredService<IHostEnvironment>().IsDevelopment()));
        services.AddScoped<IPaymentAttemptStore, EfPaymentAttemptStore>();
        services.AddScoped<ICustomerPaymentHistory, EfCustomerPaymentHistory>();
        services.AddScoped<IStaffActivityStore, EfStaffActivityStore>();
        services.AddScoped<IReportStore, EfReportStore>();

        services.AddScoped<DevelopmentFieldSeeder>();
        services.AddHostedService<FieldBootstrapService>();
        services.AddScoped<DevelopmentCommerceSeeder>();
        services.AddScoped<DevelopmentOperationsSeeder>();
        services.AddScoped<S04DemoProvisioner>();

        return services;
    }
}
