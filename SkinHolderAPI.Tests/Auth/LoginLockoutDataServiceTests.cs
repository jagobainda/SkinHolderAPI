using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DataService.Auth;
using SkinHolderAPI.DataService.Contexts;
using System.Data.Common;

namespace SkinHolderAPI.Tests.Auth;

public class LoginLockoutDataServiceTests
{
    private const string Key = "unknown.account";

    private static readonly LockoutOptions Options = new() { FreeAttempts = 5, BaseMinutes = 1, MaxMinutes = 15, ResetHours = 24 };

    [Fact]
    public async Task RecordFailure_EscalatesCapsAndResetsWithoutExtendingAnActiveLockOrOverflowing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuthTestHost.CreateAsync();
        await using var context = CreateContext(host);
        var lockouts = new LoginLockoutDataService(context);
        var now = new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);

        async Task<(int Attempts, DateTime? LockedUntil, DateTime LastFailureAt)> FailAsync(DateTime at)
        {
            await lockouts.RecordFailureAsync(Key, at, Options, cancellationToken);
            var row = await context.Loginlockouts.AsNoTracking().SingleAsync(cancellationToken);
            return (row.Failedattempts, row.Lockeduntil, row.Lastfailureat);
        }

        for (var attempt = 1; attempt < Options.FreeAttempts; attempt++)
            Assert.Equal((attempt, null, now), await FailAsync(now));

        var attempts = Options.FreeAttempts;
        foreach (var minutes in new[] { 1, 2, 4, 8, 15, 15 })
        {
            var locked = await FailAsync(now);
            Assert.Equal((attempts++, now.AddMinutes(minutes), now), locked);
            Assert.Equal(locked, await FailAsync(now.AddMinutes(minutes).AddSeconds(-1)));
            now = now.AddMinutes(minutes);
        }

        await host.ExecuteAsync("UPDATE loginlockouts SET failedattempts = 2147483646");
        Assert.Equal((int.MaxValue, now.AddMinutes(15), now), await FailAsync(now));
        now = now.AddMinutes(15);
        Assert.Equal((int.MaxValue, now.AddMinutes(15), now), await FailAsync(now));

        now = now.AddHours(Options.ResetHours).AddSeconds(1);
        Assert.Equal((1, null, now), await FailAsync(now));
    }

    [Theory]
    [InlineData(5, 2, false)]
    [InlineData(1, 1, true)]
    public async Task RecordFailure_CountsAFailureWhoseRowIsInsertedConcurrentlyWithoutExtendingItsLock(int freeAttempts,
        int expectedAttempts, bool locked)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuthTestHost.CreateAsync();
        var options = new LockoutOptions { FreeAttempts = freeAttempts, BaseMinutes = 1, MaxMinutes = 15, ResetHours = 24 };
        var now = new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);
        await using var concurrent = CreateContext(host);
        await using var context = CreateContext(host, new ConcurrentInsertAfterEmptyUpdate(() =>
            new LoginLockoutDataService(concurrent).RecordFailureAsync(Key, now, options, cancellationToken)));

        await new LoginLockoutDataService(context).RecordFailureAsync(Key, now, options, cancellationToken);

        var row = await concurrent.Loginlockouts.AsNoTracking().SingleAsync(cancellationToken);
        DateTime? lockedUntil = locked ? now.AddMinutes(1) : null;
        Assert.Equal((expectedAttempts, lockedUntil, now), (row.Failedattempts, row.Lockeduntil, row.Lastfailureat));
    }

    private static SkinHolderDbContext CreateContext(AuthTestHost host, params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<SkinHolderDbContext>().UseNpgsql(host.ConnectionString).AddInterceptors(interceptors).Options);

    private sealed class ConcurrentInsertAfterEmptyUpdate(Func<Task> insert) : DbCommandInterceptor
    {
        private bool _inserted;

        public override async ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (result == 0 && !_inserted && command.CommandText.StartsWith("UPDATE", StringComparison.Ordinal))
            {
                _inserted = true;
                await insert();
            }

            return result;
        }
    }
}
