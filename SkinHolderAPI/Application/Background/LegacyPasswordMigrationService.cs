using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DataService.Users;

namespace SkinHolderAPI.Application.Background;

public class LegacyPasswordMigrationService(IServiceScopeFactory scopeFactory, PasswordLogic passwords,
    ILogger<LegacyPasswordMigrationService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserDataService>();
        var migrated = 0;
        var cursor = 0;

        while (true)
        {
            var batch = await users.GetLegacyPasswordCandidatesAsync(cursor, cancellationToken);
            if (batch.Count == 0) break;

            foreach (var user in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var wrapped = passwords.WrapLegacy(user);
                if (wrapped is not null && await users.TryWrapPasswordAsync(user, wrapped, cancellationToken))
                    migrated++;
            }

            cursor = batch[^1].Userid;
        }

        logger.LogInformation("Hashes heredados migrados: {Count}", migrated);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
