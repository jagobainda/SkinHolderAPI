using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DataService.Auth;
using SkinHolderAPI.Models;
using System.Security.Cryptography;

namespace SkinHolderAPI.Tests.Auth;

public class SessionLogicTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refresh_RotatesAndRevokesOnReuse(bool checkCache)
    {
        var (session, token) = CreateSession();
        var data = new SessionStore(session);
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var logic = CreateLogic(data, memory);
        var cancellationToken = TestContext.Current.CancellationToken;

        var rotated = await logic.RefreshAsync(token, "192.0.2.2", "Test agent", cancellationToken);
        Assert.NotNull(rotated);
        Assert.Equal(session.Publicid, rotated.SessionId);
        Assert.True(token != rotated.RefreshToken);
        Assert.Equal("192.0.2.2", session.Ipaddress);
        Assert.Equal("Test agent", session.Useragent);
        Assert.Equal(session.Absoluteexpiresat, rotated.RefreshTokenExpiresAt);

        if (checkCache)
            Assert.True(await logic.IsValidAsync(session.Userid, session.Publicid, cancellationToken));

        Assert.Null(await logic.RefreshAsync(token, "192.0.2.2", null, cancellationToken));
        Assert.Equal("token_reuse", session.Revokereason);
        Assert.False(await logic.IsValidAsync(session.Userid, session.Publicid, cancellationToken));
        Assert.Null(await logic.RefreshAsync(rotated.RefreshToken, "192.0.2.2", null, cancellationToken));
    }

    [Fact]
    public async Task Refresh_ConditionalRotationLostToAnotherRequestRevokesSession()
    {
        var (session, token) = CreateSession();
        var data = new SessionStore(session) { LoseRotation = true };
        using var memory = new MemoryCache(new MemoryCacheOptions());

        var result = await CreateLogic(data, memory).RefreshAsync(token, "192.0.2.2", null, TestContext.Current.CancellationToken);

        Assert.Null(result);
        Assert.Equal("token_reuse", session.Revokereason);
    }

    [Fact]
    public async Task Refresh_MalformedTokenNeverReadsStorage()
    {
        var (session, _) = CreateSession();
        var data = new SessionStore(session);
        using var memory = new MemoryCache(new MemoryCacheOptions());

        var result = await CreateLogic(data, memory).RefreshAsync(
            $"{session.Publicid}.{new string('+', 43)}", "192.0.2.2", null, TestContext.Current.CancellationToken);

        Assert.Null(result);
        Assert.Equal(0, data.Reads);
    }

    [Fact]
    public void Cache_CannotRepopulateAfterRevocationWithAnEarlierRead()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var cache = new SessionCache(memory);
        var now = DateTime.UtcNow;
        var id = Guid.NewGuid();

        Assert.False(cache.TryGet(42, id, now, out var revision, out _));
        cache.Invalidate(42);

        Assert.False(cache.TryAdd(42, id, now.AddMinutes(1), revision));
        Assert.False(cache.TryGet(42, id, now, out _, out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Validator_CachesMissingAndRevokedSessionsAndInvalidatesByUser(bool revoked)
    {
        var (session, _) = CreateSession();
        var data = new SessionStore(session);
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var logic = CreateLogic(data, memory);
        var id = revoked ? session.Publicid : Guid.NewGuid();
        if (revoked) session.Revokedat = DateTime.UtcNow;
        var cancellationToken = TestContext.Current.CancellationToken;

        Assert.False(await logic.IsValidAsync(session.Userid, id, cancellationToken));
        Assert.False(await logic.IsValidAsync(session.Userid, id, cancellationToken));
        Assert.Equal(1, data.Reads);

        Assert.False(await logic.DeleteAsync(session.Userid, id, cancellationToken));
        Assert.False(await logic.IsValidAsync(session.Userid, id, cancellationToken));
        Assert.Equal(2, data.Reads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid-base64")]
    [InlineData("AQIDBA==")]
    public void Jwt_RejectsMissingInvalidAndShortSigningKeys(string? key)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = key,
            ["Jwt:Issuer"] = "SkinHolderAPI",
            ["Jwt:Audience"] = "SkinHolderClients",
            ["Jwt:AccessTokenMinutes"] = "10"
        }).Build();

        Assert.Throws<InvalidOperationException>(() => new JwtTokenLogic(config));
    }

    [Theory]
    [InlineData("Jwt:Issuer", null)]
    [InlineData("Jwt:Issuer", " ")]
    [InlineData("Jwt:Audience", null)]
    [InlineData("Jwt:Audience", "")]
    [InlineData("Jwt:AccessTokenMinutes", "0")]
    [InlineData("Jwt:AccessTokenMinutes", "-5")]
    public void Jwt_RejectsMissingIssuerAudienceAndNonPositiveLifetime(string key, string? value)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["Jwt:Issuer"] = "SkinHolderAPI",
            ["Jwt:Audience"] = "SkinHolderClients",
            ["Jwt:AccessTokenMinutes"] = "10",
            [key] = value
        };

        Assert.Throws<InvalidOperationException>(() => new JwtTokenLogic(new ConfigurationBuilder().AddInMemoryCollection(settings).Build()));
    }

    [Fact]
    public void AuthOptions_ValidatesRequiredClientsAndLockoutCoherence()
    {
        static AuthOptions Valid() => new()
        {
            Clients = new Dictionary<string, ClientSessionOptions>
            {
                ["web"] = new() { IdleDays = 7, AbsoluteDays = 30 },
                ["desktop"] = new() { IdleDays = 30, AbsoluteDays = 180 },
                ["android"] = new() { IdleDays = 30, AbsoluteDays = 180 },
                ["cli"] = new() { IdleDays = 30, AbsoluteDays = 365 }
            },
            Lockout = new() { FreeAttempts = 5, BaseMinutes = 1, MaxMinutes = 15, ResetHours = 24 }
        };

        Assert.True(Valid().IsValid());

        foreach (var client in new[] { "web", "desktop", "android", "cli" })
        {
            var missingClient = Valid();
            missingClient.Clients.Remove(client);
            Assert.False(missingClient.IsValid());
        }

        var invertedDays = Valid();
        invertedDays.Clients["web"] = new() { IdleDays = 10, AbsoluteDays = 7 };
        Assert.False(invertedDays.IsValid());

        var zeroIdle = Valid();
        zeroIdle.Clients["desktop"] = new() { IdleDays = 0, AbsoluteDays = 30 };
        Assert.False(zeroIdle.IsValid());

        var invalidLockout = Valid();
        invalidLockout.Lockout.MaxMinutes = 0;
        Assert.False(invalidLockout.IsValid());

        var invertedLockout = Valid();
        invertedLockout.Lockout.BaseMinutes = 20;
        Assert.False(invertedLockout.IsValid());

        var zeroReset = Valid();
        zeroReset.Lockout.ResetHours = 0;
        Assert.False(zeroReset.IsValid());
    }

    private static SessionLogic CreateLogic(ISessionDataService data, IMemoryCache memory)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["Jwt:Issuer"] = "SkinHolderAPI",
            ["Jwt:Audience"] = "SkinHolderClients",
            ["Jwt:AccessTokenMinutes"] = "10"
        }).Build();
        var options = new AuthOptions
        {
            Clients = new Dictionary<string, ClientSessionOptions> { ["desktop"] = new() { IdleDays = 30, AbsoluteDays = 180 } }
        };
        return new SessionLogic(data, new JwtTokenLogic(config), new SessionCache(memory), Options.Create(options), TimeProvider.System);
    }

    private static (Session, string) CreateSession()
    {
        var now = DateTime.UtcNow;
        var publicId = Guid.NewGuid();
        var (token, hash) = RefreshToken.Create(publicId);
        return (new Session
        {
            Sessionid = 123,
            Publicid = publicId,
            Userid = 42,
            User = new User { Userid = 42, Username = "demo", Isactive = true },
            Client = "desktop",
            Refreshtokenhash = hash,
            Expiresat = now.AddDays(1),
            Absoluteexpiresat = now.AddDays(2)
        }, token);
    }

    private sealed class SessionStore(Session session) : ISessionDataService
    {
        public bool LoseRotation { get; init; }

        public int Reads { get; private set; }

        public Task<Session?> GetAsync(Guid sessionId, CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(sessionId == session.Publicid ? session : null);
        }

        public Task<bool> TryRotateAsync(Session target, byte[] presentedHash, byte[] nextHash, DateTime now, DateTime expiresAt,
            string ipAddress, string? userAgent, CancellationToken cancellationToken)
        {
            if (LoseRotation)
                session.Refreshtokenhash = RandomNumberGenerator.GetBytes(32);

            if (target.Sessionid != session.Sessionid || !session.Refreshtokenhash.AsSpan().SequenceEqual(presentedHash))
                return Task.FromResult(false);

            session.Refreshtokenhash = nextHash;
            session.Lastusedat = now;
            session.Expiresat = expiresAt;
            session.Ipaddress = ipAddress;
            session.Useragent = userAgent;
            return Task.FromResult(true);
        }

        public Task<bool> TryRevokeAsync(int userId, Guid sessionId, DateTime now, string reason, CancellationToken cancellationToken)
        {
            if (sessionId != session.Publicid || userId != session.Userid || session.Revokedat is not null || session.Expiresat <= now)
                return Task.FromResult(false);

            session.Revokedat = now;
            session.Revokereason = reason;
            return Task.FromResult(true);
        }

        public Task<List<Session>> ListActiveAsync(int userId, DateTime now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task LogoutAsync(Session target, byte[] presentedHash, DateTime now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task RevokeAllAsync(int userId, Guid? exceptSessionId, DateTime now, string reason, CancellationToken cancellationToken,
            bool onlyActive = false) =>
            throw new NotSupportedException();

        public Task DeleteAllAsync(int userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DeleteOldAsync(DateTime cutoff, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
