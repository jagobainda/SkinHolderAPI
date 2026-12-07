using Microsoft.EntityFrameworkCore;
using Npgsql;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.Models;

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

    public async Task RecordFailureAsync(string username, DateTime now, LockoutOptions options, CancellationToken cancellationToken)
    {
        if (await IncrementAsync(username, now, options, cancellationToken) > 0 ||
            await context.Loginlockouts.AnyAsync(lockout => lockout.Username == username && lockout.Lockeduntil > now, cancellationToken)) return;

        var firstFailureMinutes = options.FirstFailureMinutes;
        var entry = context.Loginlockouts.Add(new Loginlockout
        {
            Username = username,
            Failedattempts = 1,
            Lockeduntil = firstFailureMinutes > 0 ? now.AddMinutes(firstFailureMinutes) : null,
            Lastfailureat = now
        });
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "loginlockouts_pkey" })
        {
            await IncrementAsync(username, now, options, cancellationToken);
        }
        finally
        {
            entry.State = EntityState.Detached;
        }
    }

    public Task ClearAsync(string username, CancellationToken cancellationToken) =>
        context.Loginlockouts.Where(lockout => lockout.Username == username).ExecuteDeleteAsync(cancellationToken);

    public Task DeleteOldAsync(DateTime cutoff, DateTime now, CancellationToken cancellationToken) =>
        context.Loginlockouts.Where(lockout => lockout.Lastfailureat < cutoff &&
                (lockout.Lockeduntil == null || lockout.Lockeduntil <= now))
            .ExecuteDeleteAsync(cancellationToken);

    private Task<int> IncrementAsync(string username, DateTime now, LockoutOptions options, CancellationToken cancellationToken)
    {
        var resetCutoff = now.AddHours(-options.ResetHours);

        return context.Loginlockouts
            .Where(lockout => lockout.Username == username && (lockout.Lockeduntil == null || lockout.Lockeduntil <= now))
            .Select(lockout => new
            {
                Lockout = lockout,
                Attempts = lockout.Lastfailureat < resetCutoff ? 1 : Math.Min(lockout.Failedattempts + 1L, int.MaxValue)
            })
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(next => next.Lockout.Failedattempts, next => (int)next.Attempts)
                .SetProperty(next => next.Lockout.Lastfailureat, now)
                .SetProperty(next => next.Lockout.Lockeduntil, next => next.Attempts < options.FreeAttempts
                    ? null
                    : now.AddMinutes(Math.Min(options.MaxMinutes,
                        options.BaseMinutes * Math.Pow(2, Math.Min(next.Attempts - options.FreeAttempts, 31))))), cancellationToken);
    }
}
