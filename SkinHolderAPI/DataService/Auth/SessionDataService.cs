using Microsoft.EntityFrameworkCore;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.Models;

namespace SkinHolderAPI.DataService.Auth;

public interface ISessionDataService
{
    public Task<Session?> GetAsync(Guid sessionId, CancellationToken cancellationToken);
    public Task<List<Session>> ListActiveAsync(int userId, DateTime now, CancellationToken cancellationToken);
    public Task<bool> TryRotateAsync(Session session, byte[] presentedHash, byte[] nextHash, DateTime now,
        DateTime expiresAt, string ipAddress, string? userAgent, CancellationToken cancellationToken);
    public Task<bool> TryRevokeAsync(int userId, Guid sessionId, DateTime now, string reason, CancellationToken cancellationToken);
    public Task LogoutAsync(Session session, byte[] presentedHash, DateTime now, CancellationToken cancellationToken);
    public Task RevokeAllAsync(int userId, Guid? exceptSessionId, DateTime now, string reason, CancellationToken cancellationToken,
        bool onlyActive = false);
    public Task DeleteAllAsync(int userId, CancellationToken cancellationToken);
    public Task DeleteOldAsync(DateTime cutoff, CancellationToken cancellationToken);
}

public class SessionDataService(SkinHolderDbContext context) : ISessionDataService
{
    public Task<Session?> GetAsync(Guid sessionId, CancellationToken cancellationToken) =>
        context.Sessions.AsNoTracking().Include(session => session.User)
            .SingleOrDefaultAsync(session => session.Publicid == sessionId, cancellationToken);

    public Task<List<Session>> ListActiveAsync(int userId, DateTime now, CancellationToken cancellationToken) =>
        ActiveSessions(userId, now).AsNoTracking()
            .OrderByDescending(session => session.Lastusedat)
            .ThenByDescending(session => session.Createdat)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryRotateAsync(Session session, byte[] presentedHash, byte[] nextHash, DateTime now,
        DateTime expiresAt, string ipAddress, string? userAgent, CancellationToken cancellationToken) =>
        await context.Sessions
            .Where(current => current.Sessionid == session.Sessionid && current.Refreshtokenhash == presentedHash &&
                current.Revokedat == null && current.Expiresat > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(current => current.Refreshtokenhash, nextHash)
                .SetProperty(current => current.Lastusedat, now)
                .SetProperty(current => current.Expiresat, expiresAt)
                .SetProperty(current => current.Ipaddress, ipAddress)
                .SetProperty(current => current.Useragent, userAgent), cancellationToken) == 1;

    public async Task<bool> TryRevokeAsync(int userId, Guid sessionId, DateTime now, string reason, CancellationToken cancellationToken) =>
        await RevokeAsync(ActiveSessions(userId, now).Where(session => session.Publicid == sessionId),
            now, reason, cancellationToken) == 1;

    public Task LogoutAsync(Session session, byte[] presentedHash, DateTime now, CancellationToken cancellationToken) =>
        context.Sessions.Where(current => current.Sessionid == session.Sessionid && current.Revokedat == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(current => current.Revokedat, now)
                .SetProperty(current => current.Revokereason,
                    current => current.Refreshtokenhash == presentedHash ? "logout" : "token_reuse"), cancellationToken);

    public Task RevokeAllAsync(int userId, Guid? exceptSessionId, DateTime now, string reason, CancellationToken cancellationToken,
        bool onlyActive = false)
    {
        var sessions = onlyActive ? ActiveSessions(userId, now) : UnrevokedSessions(userId);
        if (exceptSessionId is Guid sessionId)
            sessions = sessions.Where(session => session.Publicid != sessionId);

        return RevokeAsync(sessions, now, reason, cancellationToken);
    }

    public Task DeleteAllAsync(int userId, CancellationToken cancellationToken) =>
        context.Sessions.Where(session => session.Userid == userId).ExecuteDeleteAsync(cancellationToken);

    public Task DeleteOldAsync(DateTime cutoff, CancellationToken cancellationToken) =>
        context.Sessions.Where(session => (session.Revokedat ?? session.Expiresat) < cutoff)
            .ExecuteDeleteAsync(cancellationToken);

    private IQueryable<Session> ActiveSessions(int userId, DateTime now) =>
        UnrevokedSessions(userId).Where(session => session.Expiresat > now);

    private IQueryable<Session> UnrevokedSessions(int userId) =>
        context.Sessions.Where(session => session.Userid == userId && session.Revokedat == null);

    private static Task<int> RevokeAsync(IQueryable<Session> sessions, DateTime now, string reason, CancellationToken cancellationToken) =>
        sessions.ExecuteUpdateAsync(setters => setters
            .SetProperty(session => session.Revokedat, now)
            .SetProperty(session => session.Revokereason, reason), cancellationToken);
}
