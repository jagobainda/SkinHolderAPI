using Microsoft.EntityFrameworkCore;
using SkinHolderAPI.DataService.Auth;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.Models;
using System.Data;
using System.Diagnostics.CodeAnalysis;

namespace SkinHolderAPI.DataService.Users;

public interface IUserDataService
{
    public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken);
    public Task<User?> GetByIdAsync(int userId, CancellationToken cancellationToken);
    public Task<bool> TryCreateSessionAsync(User user, string? upgradedHash, Session session, string lockoutKey, CancellationToken cancellationToken);
    public Task<bool> TryChangePasswordAsync(User user, string passwordHash, Guid sessionId, DateTime now, string lockoutKey, CancellationToken cancellationToken);
    public Task<bool> TryDeleteAccountAsync(User user, string lockoutKey, CancellationToken cancellationToken);
}

public class UserDataService(SkinHolderDbContext context, ISessionDataService sessions, ILoginLockoutDataService lockouts) : IUserDataService
{
    public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken) =>
        context.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Username == username, cancellationToken);

    public Task<User?> GetByIdAsync(int userId, CancellationToken cancellationToken) =>
        context.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Userid == userId, cancellationToken);

    public async Task<bool> TryCreateSessionAsync(User user, string? upgradedHash, Session session, string lockoutKey,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var current = await GetForUpdateAsync(user.Userid, cancellationToken);
        if (!MatchesCredentials(current, user)) return false;

        if (upgradedHash is not null)
        {
            context.Users.Attach(current);
            current.Passwordhash = upgradedHash;
        }

        context.Sessions.Add(session);
        await context.SaveChangesAsync(cancellationToken);
        await lockouts.ClearAsync(lockoutKey, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> TryChangePasswordAsync(User user, string passwordHash, Guid sessionId, DateTime now, string lockoutKey,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var current = await GetForUpdateAsync(user.Userid, cancellationToken);
        if (!MatchesCredentials(current, user)) return false;

        context.Users.Attach(current);
        current.Passwordhash = passwordHash;
        await context.SaveChangesAsync(cancellationToken);
        await sessions.RevokeAllAsync(user.Userid, sessionId, now, "password_changed", cancellationToken);
        await lockouts.ClearAsync(lockoutKey, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> TryDeleteAccountAsync(User user, string lockoutKey, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var current = await GetForUpdateAsync(user.Userid, cancellationToken);
        if (!MatchesCredentials(current, user)) return false;

        context.Users.Attach(current);
        current.Isactive = false;
        await context.SaveChangesAsync(cancellationToken);
        await sessions.DeleteAllAsync(user.Userid, cancellationToken);
        await lockouts.ClearAsync(lockoutKey, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<User?> GetForUpdateAsync(int userId, CancellationToken cancellationToken)
    {
        var users = await context.Users.FromSql($"SELECT * FROM users WHERE userid = {userId} FOR UPDATE")
            .AsNoTracking().ToListAsync(cancellationToken);
        return users.SingleOrDefault();
    }

    private static bool MatchesCredentials([NotNullWhen(true)] User? current, User verified) =>
        current is { Isactive: true, Isbanned: false } && current.Passwordhash == verified.Passwordhash;
}
