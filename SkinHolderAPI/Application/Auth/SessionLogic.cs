using Microsoft.Extensions.Options;
using SkinHolderAPI.DataService.Auth;
using SkinHolderAPI.DTOs.Auth;
using SkinHolderAPI.Models;
using SkinHolderAPI.Utils;
using System.Security.Cryptography;

namespace SkinHolderAPI.Application.Auth;

public interface ISessionLogic
{
    public Task<TokenResponse?> RefreshAsync(string token, string ipAddress, string? userAgent, CancellationToken cancellationToken);
    public Task LogoutAsync(string token, CancellationToken cancellationToken);
    public Task<AuthMeDto?> GetMeAsync(int userId, Guid sessionId, CancellationToken cancellationToken);
    public Task<IReadOnlyList<AuthSessionDto>> ListAsync(int userId, Guid sessionId, CancellationToken cancellationToken);
    public Task<bool> DeleteAsync(int userId, Guid sessionId, CancellationToken cancellationToken);
    public Task LogoutAllAsync(int userId, CancellationToken cancellationToken);
    public Task RevokeDisabledUserAsync(int userId, CancellationToken cancellationToken);
    public Task<bool> IsValidAsync(int userId, Guid sessionId, CancellationToken cancellationToken);
}

public class SessionLogic(ISessionDataService sessions, JwtTokenLogic tokens, SessionCache cache, IOptions<AuthOptions> options,
    TimeProvider clock) : ISessionLogic
{
    public async Task<TokenResponse?> RefreshAsync(string token, string ipAddress, string? userAgent, CancellationToken cancellationToken)
    {
        if (!RefreshToken.TryRead(token, out var sessionId, out var presentedHash)) return null;

        var session = await sessions.GetAsync(sessionId, cancellationToken);
        if (session is null) return null;
        if (await RevokeIfDisabledAsync(session.User, cancellationToken)) return null;

        var now = clock.UtcNow();
        if (!IsActive(session, now)) return null;

        if (CryptographicOperations.FixedTimeEquals(session.Refreshtokenhash, presentedHash))
        {
            var expiresAt = GetExpiry(now, session.Absoluteexpiresat.AsUtc(), options.Value.Clients[session.Client]);
            var (nextToken, nextHash) = RefreshToken.Create(sessionId);
            if (await sessions.TryRotateAsync(session, presentedHash, nextHash, now, expiresAt, ipAddress, userAgent, cancellationToken))
            {
                cache.Invalidate(session.Userid);
                return tokens.Issue(session.User, session, nextToken, now, expiresAt);
            }

            session = await sessions.GetAsync(sessionId, cancellationToken);
            if (session is null || await RevokeIfDisabledAsync(session.User, cancellationToken)) return null;
        }

        await RevokeAsync(session.Userid, sessionId, "token_reuse", cancellationToken);
        return null;
    }

    public async Task LogoutAsync(string token, CancellationToken cancellationToken)
    {
        if (!RefreshToken.TryRead(token, out var sessionId, out var hash)) return;

        var session = await sessions.GetAsync(sessionId, cancellationToken);
        if (session is null) return;

        try
        {
            await sessions.LogoutAsync(session, hash, clock.UtcNow(), cancellationToken);
        }
        finally
        {
            cache.Invalidate(session.Userid);
        }
    }

    public async Task<AuthMeDto?> GetMeAsync(int userId, Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await sessions.GetAsync(sessionId, cancellationToken);
        if (session?.Userid != userId || !IsActive(session, clock.UtcNow()) ||
            await RevokeIfDisabledAsync(session.User, cancellationToken))
            return null;

        return new AuthMeDto(userId, session.User.Username, SpainTime.ToOffset(session.User.Createdat), session.Client, sessionId);
    }

    public async Task<IReadOnlyList<AuthSessionDto>> ListAsync(int userId, Guid sessionId, CancellationToken cancellationToken)
    {
        var activeSessions = await sessions.ListActiveAsync(userId, clock.UtcNow(), cancellationToken);
        return activeSessions.Select(session => new AuthSessionDto(
            session.Publicid, session.Client, session.Devicename, session.Ipaddress, session.Useragent,
            session.Createdat.AsUtc(), session.Lastusedat.AsUtc(), session.Expiresat.AsUtc(), session.Publicid == sessionId)).ToList();
    }

    public Task<bool> DeleteAsync(int userId, Guid sessionId, CancellationToken cancellationToken) =>
        RevokeAsync(userId, sessionId, "session_deleted", cancellationToken);

    public Task LogoutAllAsync(int userId, CancellationToken cancellationToken) =>
        RevokeAllAsync(userId, "logout_all", false, cancellationToken);

    public Task RevokeDisabledUserAsync(int userId, CancellationToken cancellationToken) =>
        RevokeAllAsync(userId, "user_disabled", true, cancellationToken);

    public async Task<bool> IsValidAsync(int userId, Guid sessionId, CancellationToken cancellationToken)
    {
        while (true)
        {
            if (cache.TryGet(userId, sessionId, clock.UtcNow(), out var revision, out var valid)) return valid;

            var session = await sessions.GetAsync(sessionId, cancellationToken);
            DateTime? expiresAt = null;
            if (session?.Userid == userId && IsActive(session, clock.UtcNow()))
            {
                if (await RevokeIfDisabledAsync(session.User, cancellationToken)) continue;
                expiresAt = session.Expiresat.AsUtc();
            }

            if (cache.TryAdd(userId, sessionId, expiresAt, revision)) return expiresAt.HasValue;
        }
    }

    public static DateTime GetExpiry(DateTime now, DateTime absoluteExpiry, ClientSessionOptions client)
    {
        var idleExpiry = now.AddDays(client.IdleDays);
        return idleExpiry < absoluteExpiry ? idleExpiry : absoluteExpiry;
    }

    private static bool IsActive(Session session, DateTime now) => session.Revokedat is null && session.Expiresat > now;

    private async Task<bool> RevokeIfDisabledAsync(User user, CancellationToken cancellationToken)
    {
        if (user is { Isactive: true, Isbanned: false }) return false;

        await RevokeDisabledUserAsync(user.Userid, cancellationToken);
        return true;
    }

    private async Task RevokeAllAsync(int userId, string reason, bool onlyActive, CancellationToken cancellationToken)
    {
        try
        {
            await sessions.RevokeAllAsync(userId, null, clock.UtcNow(), reason, cancellationToken, onlyActive);
        }
        finally
        {
            cache.Invalidate(userId);
        }
    }

    private async Task<bool> RevokeAsync(int userId, Guid sessionId, string reason, CancellationToken cancellationToken)
    {
        try
        {
            return await sessions.TryRevokeAsync(userId, sessionId, clock.UtcNow(), reason, cancellationToken);
        }
        finally
        {
            cache.Invalidate(userId);
        }
    }
}
