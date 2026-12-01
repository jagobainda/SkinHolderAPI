using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using SkinHolderAPI.Utils;
using System.Net;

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
        using var limiter = BuildOptions().GlobalLimiter!;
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

    private static RateLimiterOptions BuildOptions()
    {
        var settings = new Dictionary<string, string?>
        {
            ["RateLimiting:LoginConcurrency:PermitLimit"] = "1",
            ["RateLimiting:LoginConcurrency:QueueLimit"] = "1"
        };
        foreach (var policy in new[] { "Global", "Login", "Refresh", "Sensitive", "External" })
        {
            settings[$"RateLimiting:{policy}:PermitLimit"] = "1";
            settings[$"RateLimiting:{policy}:WindowSeconds"] = "60";
        }

        var options = new RateLimiterOptions();
        RateLimitPolicies.Configure(options, new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        return options;
    }

    private static HttpContext Context(string ip, bool login = false)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        if (login) context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new EnableRateLimitingAttribute(RateLimitPolicies.Login)), null));
        return context;
    }
}
