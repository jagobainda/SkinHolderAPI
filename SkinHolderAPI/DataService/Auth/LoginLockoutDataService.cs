using Microsoft.EntityFrameworkCore;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DataService.Contexts;

namespace SkinHolderAPI.DataService.Auth;

public interface ILoginLockoutDataService
{
    public Task<DateTime?> GetLockedUntilAsync(string username, CancellationToken cancellationToken);
    public Task RecordFailureAsync(string username, DateTime now, LockoutOptions options, CancellationToken cancellationToken);
    public Task ClearAsync(string username, CancellationToken cancellationToken);
    public Task DeleteOldAsync(DateTime cutoff, DateTime now, CancellationToken cancellationToken);
}

public class LoginLockoutDataService(SkinHolderDbContext context) : ILoginLockoutDataService
{
    public Task<DateTime?> GetLockedUntilAsync(string username, CancellationToken cancellationToken) =>
        context.Loginlockouts.AsNoTracking().Where(lockout => lockout.Username == username)
            .Select(lockout => lockout.Lockeduntil)
            .SingleOrDefaultAsync(cancellationToken);

    public Task RecordFailureAsync(string username, DateTime now, LockoutOptions options, CancellationToken cancellationToken)
    {
        var resetCutoff = now.AddHours(-options.ResetHours);
        var firstFailureMinutes = options.FirstFailureMinutes;
        DateTime? initialLock = firstFailureMinutes > 0 ? now.AddMinutes(firstFailureMinutes) : null;

        // MySQL evaluates these assignments in order, so lockeduntil uses the new failure count.
        return context.Database.ExecuteSqlAsync($"""
            INSERT INTO loginlockouts (username, failedattempts, lockeduntil, lastfailureat)
            VALUES ({username}, 1, {initialLock}, {now})
            ON DUPLICATE KEY UPDATE
                failedattempts = IF(lockeduntil > {now}, failedattempts,
                    IF(lastfailureat < {resetCutoff}, 1, LEAST(failedattempts + 1, 2147483647))),
                lastfailureat = IF(lockeduntil > {now}, lastfailureat, {now}),
                lockeduntil = CASE
                    WHEN lockeduntil > {now} THEN lockeduntil
                    WHEN failedattempts < {options.FreeAttempts} THEN NULL
                    ELSE TIMESTAMPADD(MINUTE, LEAST({options.MaxMinutes},
                        {options.BaseMinutes} * POW(2, LEAST(failedattempts - {options.FreeAttempts}, 31))), {now})
                END
            """, cancellationToken);
    }

    public Task ClearAsync(string username, CancellationToken cancellationToken) =>
        context.Loginlockouts.Where(lockout => lockout.Username == username).ExecuteDeleteAsync(cancellationToken);

    public Task DeleteOldAsync(DateTime cutoff, DateTime now, CancellationToken cancellationToken) =>
        context.Loginlockouts.Where(lockout => lockout.Lastfailureat < cutoff &&
                (lockout.Lockeduntil == null || lockout.Lockeduntil <= now))
            .ExecuteDeleteAsync(cancellationToken);
}
