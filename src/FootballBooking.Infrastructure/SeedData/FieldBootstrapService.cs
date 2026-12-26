using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FootballBooking.Infrastructure.SeedData;

/// <summary>
/// Idempotently seeds the 3 zones (Khu A/B/C) and 9 fields (with famous stadium images)
/// into the target database when SEED_FIELDS_ON_STARTUP=true (or defaults to SEED_OWNER_ON_STARTUP
/// on Render Free / TiDB Cloud hosts without a shell).
/// Runs in the background so a slow or unavailable database never blocks /health.
/// </summary>
public sealed class FieldBootstrapService(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<FieldBootstrapService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var enabled = configuration.GetValue<bool?>("SEED_FIELDS_ON_STARTUP")
            ?? configuration.GetValue<bool>("SEED_OWNER_ON_STARTUP");
        if (!enabled) return;

        await Task.Yield();
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<DevelopmentFieldSeeder>().SeedAsync(stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Không thể tự động seed dữ liệu sân và phân khu. Kiểm tra kết nối DB_*.");
        }
    }
}
