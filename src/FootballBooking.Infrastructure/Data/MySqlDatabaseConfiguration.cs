using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace FootballBooking.Infrastructure.Data;

internal static class MySqlDatabaseConfiguration
{
    private const string ConnectionStringName = "DefaultConnection";

    public static string GetConnectionString(IConfiguration configuration)
        => BuildFromEnvironment(configuration)
            ?? configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Thiếu connection string '{ConnectionStringName}'. Hãy cấu hình MySQL bằng appsettings, user secrets hoặc biến môi trường.");

    /// <summary>DB_HOST and friends win over the connection string, so the same image runs on Render and in compose.</summary>
    private static string? BuildFromEnvironment(IConfiguration configuration)
    {
        var host = configuration["DB_HOST"];
        if (string.IsNullOrWhiteSpace(host)) return null;

        return new MySqlConnectionStringBuilder
        {
            Server = host.Trim(),
            Port = configuration.GetValue<uint?>("DB_PORT") ?? 3306,
            Database = Required("DB_NAME"),
            UserID = Required("DB_USER"),
            Password = Required("DB_PASSWORD"),
            // VerifyFull also checks the certificate and host name; TiDB Cloud uses a public CA.
            SslMode = configuration.GetValue<bool>("DB_SSL") ? MySqlSslMode.VerifyFull : MySqlSslMode.Preferred
        }.ConnectionString;

        string Required(string key)
            => configuration[key] is { Length: > 0 } value
                ? value
                : throw new InvalidOperationException($"Đã đặt DB_HOST nhưng thiếu biến môi trường {key}.");
    }

    public static Version ParseServerVersion(string value)
    {
        if (!Version.TryParse(value, out var version))
        {
            throw new InvalidOperationException(
                $"Database:ServerVersion '{value}' không hợp lệ. Ví dụ hợp lệ: '8.4.0'.");
        }

        return version;
    }

    public static void Configure(
        DbContextOptionsBuilder options,
        string connectionString,
        DatabaseOptions databaseOptions)
    {
        databaseOptions.Validate();

        if (!connectionString.Contains("Server=", StringComparison.OrdinalIgnoreCase)
            || connectionString.Contains("Data Source=", StringComparison.OrdinalIgnoreCase)
            || connectionString.Contains("DataSource=", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("GĐ0: chỉ hỗ trợ MySQL; không dùng SQLite connection string.");
        }

        _ = ParseServerVersion(databaseOptions.ServerVersion);

        options.UseMySQL(
            connectionString,
            mySqlOptions =>
            {
                if (databaseOptions.EnableRetryOnFailure)
                {
                    mySqlOptions.EnableRetryOnFailure(
                        databaseOptions.MaxRetryCount,
                        TimeSpan.FromSeconds(databaseOptions.MaxRetryDelaySeconds),
                        null);
                }
            });
    }
}
