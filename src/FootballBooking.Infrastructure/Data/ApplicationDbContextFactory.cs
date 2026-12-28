using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FootballBooking.Infrastructure.Data;

public sealed class ApplicationDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    public static string ResolveConnectionString(string? designTimeConnection, string? applicationConnection)
    {
        if (!string.IsNullOrWhiteSpace(designTimeConnection)) return designTimeConnection;
        if (!string.IsNullOrWhiteSpace(applicationConnection)) return applicationConnection;
        throw new InvalidOperationException(
            "Cần cấu hình FOOTBALLBOOKING_CONNECTION_STRING hoặc ConnectionStrings__DefaultConnection trước khi chạy EF.");
    }

    public ApplicationDbContext CreateDbContext(string[] args)
    {
        var connectionString = ResolveConnectionString(
            Environment.GetEnvironmentVariable("FOOTBALLBOOKING_CONNECTION_STRING"),
            Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection"));
        var serverVersion = Environment.GetEnvironmentVariable("FOOTBALLBOOKING_MYSQL_VERSION")
            ?? new DatabaseOptions().ServerVersion;

        var optionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>();
        MySqlDatabaseConfiguration.Configure(
            optionsBuilder,
            connectionString,
            new DatabaseOptions
            {
                ServerVersion = serverVersion,
                EnableRetryOnFailure = false
            });

        return new ApplicationDbContext(optionsBuilder.Options);
    }
}
