using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SkinHolderAPI.DataService.Users;
using SkinHolderAPI.DTOs.Auth;
using SkinHolderAPI.Models;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.Auth;

public interface IAuthLogic
{
    public Task<(TokenResponse? Tokens, AuthError? Error)> LoginAsync(LoginDto request, string ipAddress, string? userAgent,
        CancellationToken cancellationToken);
}

public class AuthLogic(
    IUserDataService users,
    LoginLockoutLogic lockouts,
    ISessionLogic sessions,
    PasswordLogic passwords,
    TurnstileLogic turnstile,
    JwtTokenLogic tokens,
    IOptions<AuthOptions> options,
    TimeProvider clock) : IAuthLogic
{
    public async Task<(TokenResponse? Tokens, AuthError? Error)> LoginAsync(LoginDto request, string ipAddress, string? userAgent,
        CancellationToken cancellationToken)
    {
        if (request.Client == "web")
        {
            var error = await turnstile.VerifyAsync(request.TurnstileToken, TurnstileActions.Login, ipAddress, cancellationToken);
            if (error is not null) return (null, error);
        }

        var lockoutKey = LoginLockoutLogic.Key(request.Username);
        var lockoutError = await lockouts.GetErrorAsync(lockoutKey, cancellationToken);
        if (lockoutError is not null) return (null, lockoutError);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var user = await users.GetByUsernameAsync(request.Username, cancellationToken);
            var verification = passwords.Verify(user, request.Password);
            if (user is not { Isactive: true, Isbanned: false } || verification == PasswordVerificationResult.Failed)
            {
                if (user is not null && verification != PasswordVerificationResult.Failed)
                    await sessions.RevokeDisabledUserAsync(user.Userid, cancellationToken);

                await lockouts.RecordFailureAsync(lockoutKey, cancellationToken);
                break;
            }

            var tokenResponse = await CreateSessionAsync(request, user, verification, lockoutKey, ipAddress, userAgent, cancellationToken);
            if (tokenResponse is not null) return (tokenResponse, null);
        }

        return (null, AuthErrors.InvalidCredentials);
    }

    private async Task<TokenResponse?> CreateSessionAsync(LoginDto request, User user, PasswordVerificationResult verification,
        string lockoutKey, string ipAddress, string? userAgent, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow();
        var client = options.Value.Clients[request.Client];
        var sessionId = Guid.NewGuid();
        var (refreshToken, hash) = RefreshToken.Create(sessionId);
        var absoluteExpiry = now.AddDays(client.AbsoluteDays);
        var session = new Session
        {
            Publicid = sessionId,
            Userid = user.Userid,
            Client = request.Client,
            Devicename = request.DeviceName,
            Ipaddress = ipAddress,
            Useragent = userAgent,
            Refreshtokenhash = hash,
            Createdat = now,
            Lastusedat = now,
            Expiresat = SessionLogic.GetExpiry(now, absoluteExpiry, client),
            Absoluteexpiresat = absoluteExpiry
        };
        var upgradedHash = verification == PasswordVerificationResult.SuccessRehashNeeded
            ? passwords.Hash(user, request.Password)
            : null;

        return await users.TryCreateSessionAsync(user, upgradedHash, session, lockoutKey, cancellationToken)
            ? tokens.Issue(user, session, refreshToken, now, session.Expiresat)
            : null;
    }
}
