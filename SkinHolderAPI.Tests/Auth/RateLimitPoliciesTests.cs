using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using SkinHolderAPI.Controllers;
using SkinHolderAPI.Utils;
using System.Net;
using System.Reflection;

namespace SkinHolderAPI.Tests.Auth;

public class RateLimitPoliciesTests
{
    [Theory]
    [InlineData("2001:db8:0:1::1", "2001:db8:0:1:ffff:ffff:ffff:ffff", "2001:db8:0:2::1")]
    [InlineData("192.0.2.1", "::ffff:192.0.2.1", "192.0.2.2")]
    public void IpLimit_GroupsIpv6PrefixAndPreservesIpv4(string first, string equivalent, string other)
    {
        using var limiter = BuildOptions().GlobalLimiter!;
        using var accepted = limiter.AttemptAcquire(Context(first));
        using var rejected = limiter.AttemptAcquire(Context(equivalent));
        using var differentPartition = limiter.AttemptAcquire(Context(other));

        Assert.True(accepted.IsAcquired);
        Assert.False(rejected.IsAcquired);
        Assert.True(differentPartition.IsAcquired);
    }

    [Fact]
    public async Task LoginConcurrency_BoundsQueueAcrossIpsWithoutBlockingOtherEndpoints()
    {
        using var limiter = BuildOptions(globalPermit: 2, loginPermit: 2).GlobalLimiter!;
        using var active = limiter.AttemptAcquire(Context("192.0.2.1", login: true));
        var waiting = Context("192.0.2.2", login: true);
        using var noPermit = limiter.AttemptAcquire(waiting);
        var queued = limiter.AcquireAsync(waiting, cancellationToken: TestContext.Current.CancellationToken);
        using var rejected = await limiter.AcquireAsync(Context("192.0.2.3", login: true), cancellationToken: TestContext.Current.CancellationToken);
        using var otherEndpoint = limiter.AttemptAcquire(Context("192.0.2.4"));

        Assert.True(active.IsAcquired);
        Assert.False(noPermit.IsAcquired);
        Assert.False(queued.IsCompleted);
        Assert.False(rejected.IsAcquired);
        Assert.True(otherEndpoint.IsAcquired);

        active.Dispose();
        using var next = await queued;
        Assert.True(next.IsAcquired);
    }

    [Theory]
    [InlineData(10, 1, false)]
    [InlineData(1, 10, true)]
    public async Task LoginConcurrency_RejectsRateLimitedIpBeforeOccupyingSharedQueue(int globalPermit, int loginPermit, bool exhaustGlobal)
    {
        using var limiter = BuildOptions(globalPermit: globalPermit, loginPermit: loginPermit).GlobalLimiter!;
        using var active = limiter.AttemptAcquire(Context("192.0.2.1", login: true));
        var limitedIp = exhaustGlobal ? "192.0.2.9" : "192.0.2.1";
        if (exhaustGlobal)
        {
            using var consumedGlobal = limiter.AttemptAcquire(Context(limitedIp));
            Assert.True(consumedGlobal.IsAcquired);
        }

        var blocked = limiter.AcquireAsync(Context(limitedIp, login: true), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(blocked.IsCompleted);
        using var blockedLease = await blocked;
        Assert.False(blockedLease.IsAcquired);

        var queued = limiter.AcquireAsync(Context("192.0.2.2", login: true), cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(queued.IsCompleted);

        active.Dispose();
        using var next = await queued;
        Assert.True(next.IsAcquired);
    }

    [Theory]
    [InlineData("RateLimiting:Global:PermitLimit", "0")]
    [InlineData("RateLimiting:Global:WindowSeconds", "0")]
    [InlineData("RateLimiting:Login:PermitLimit", "-1")]
    [InlineData("RateLimiting:Login:WindowSeconds", "-5")]
    [InlineData("RateLimiting:Refresh:PermitLimit", "0")]
    [InlineData("RateLimiting:Sensitive:WindowSeconds", "0")]
    [InlineData("RateLimiting:Sessions:PermitLimit", "0")]
    [InlineData("RateLimiting:External:PermitLimit", "0")]
    [InlineData("RateLimiting:LoginConcurrency:PermitLimit", "0")]
    [InlineData("RateLimiting:LoginConcurrency:QueueLimit", "-1")]
    public void Configure_RejectsInvalidRateLimitSettings(string key, string value)
    {
        var settings = BuildSettings();
        settings[key] = value;

        Assert.Throws<InvalidOperationException>(() =>
            RateLimitPolicies.Configure(new RateLimiterOptions(), new ConfigurationBuilder().AddInMemoryCollection(settings).Build()));
    }

    [Theory]
    [InlineData(nameof(AuthController.DeleteSession), RateLimitPolicies.Sessions)]
    [InlineData(nameof(AuthController.LogoutAll), RateLimitPolicies.Sessions)]
    [InlineData(nameof(AuthController.GetSessions), null)]
    public void AuthController_AppliesSessionsPolicyOnlyToSessionRevocations(string action, string? policy) =>
        Assert.Equal(policy, typeof(AuthController).GetMethod(action)?.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);

    private static RateLimiterOptions BuildOptions(int globalPermit = 1, int loginPermit = 1)
    {
        var settings = BuildSettings(globalPermit, loginPermit);
        var options = new RateLimiterOptions();
        RateLimitPolicies.Configure(options, new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        return options;
    }

    private static Dictionary<string, string?> BuildSettings(int globalPermit = 1, int loginPermit = 1)
    {
        var settings = new Dictionary<string, string?>
        {
            ["RateLimiting:LoginConcurrency:PermitLimit"] = "1",
            ["RateLimiting:LoginConcurrency:QueueLimit"] = "1"
        };
        foreach (var policy in new[] { "Global", "Login", "Refresh", "Sensitive", "Sessions", "External" })
        {
            var limit = policy switch
            {
                "Global" => globalPermit,
                "Login" => loginPermit,
                _ => 1
            };
            settings[$"RateLimiting:{policy}:PermitLimit"] = limit.ToString();
            settings[$"RateLimiting:{policy}:WindowSeconds"] = "60";
        }

        return settings;
    }

    private static HttpContext Context(string ip, bool login = false)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        if (login) context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new EnableRateLimitingAttribute(RateLimitPolicies.Login)), null));
        return context;
    }
}
