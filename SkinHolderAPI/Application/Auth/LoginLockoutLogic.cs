using Microsoft.Extensions.Options;
using SkinHolderAPI.DataService.Auth;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.Auth;

public class LoginLockoutLogic(ILoginLockoutDataService lockouts, IOptions<AuthOptions> options, TimeProvider clock)
{
    public static string Key(string username) => username.Trim().ToLowerInvariant();

    public async Task<AuthError?> GetErrorAsync(string key, CancellationToken cancellationToken)
    {
        var lockedUntil = await lockouts.GetLockedUntilAsync(key, cancellationToken);
        var now = clock.UtcNow();
        return lockedUntil > now ? AuthErrors.LockedOut(lockedUntil.Value - now) : null;
    }

    public Task RecordFailureAsync(string key, CancellationToken cancellationToken) =>
        lockouts.RecordFailureAsync(key, clock.UtcNow(), options.Value.Lockout, cancellationToken);
}
