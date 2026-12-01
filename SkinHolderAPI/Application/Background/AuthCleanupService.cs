using Microsoft.Extensions.Options;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DataService.Auth;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.Background;

public class AuthCleanupService(IServiceScopeFactory scopeFactory, IOptions<AuthOptions> options, TimeProvider clock,
    ILogger<AuthCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1), clock);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var sessions = scope.ServiceProvider.GetRequiredService<ISessionDataService>();
                var lockouts = scope.ServiceProvider.GetRequiredService<ILoginLockoutDataService>();
                var now = clock.UtcNow();
                await sessions.DeleteOldAsync(now.AddDays(-365), stoppingToken);
                await lockouts.DeleteOldAsync(now.AddHours(-options.Value.Lockout.ResetHours), now, stoppingToken);
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError("No se pudo completar la limpieza de sesiones y bloqueos.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
