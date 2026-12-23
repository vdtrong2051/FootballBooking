using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FootballBooking.Infrastructure.Identity;

/// <summary>
/// With SEED_OWNER_ON_STARTUP=true, creates the roles and the first Owner from SeedOwner__*,
/// for hosts without a shell (Render Free). An existing account is never changed.
/// Runs in the background so a slow or unavailable database never blocks /health.
/// </summary>
public sealed class OwnerBootstrapService(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<OwnerBootstrapService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue<bool>("SEED_OWNER_ON_STARTUP")) return;
        await Task.Yield();
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedDevelopmentOwnerAsync(stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Không thể khởi tạo tài khoản Owner. Kiểm tra DB_* và SeedOwner__*.");
        }
    }
}
