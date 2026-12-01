using Microsoft.AspNetCore.RateLimiting;
using SkinHolderAPI.Application.Auth;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;

namespace SkinHolderAPI.Utils;

public static class RateLimitPolicies
{
    public const string Login = "login";
    public const string Refresh = "refresh";
    public const string Sensitive = "sensitive";
    public const string External = "external";

    public static void Configure(RateLimiterOptions options, IConfiguration configuration)
    {
        var limits = configuration.GetRequiredSection("RateLimiting");
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        var global = CreatePolicy(limits.GetRequiredSection("Global"), UserOrIpKey);
        var loginConcurrency = limits.GetSection("LoginConcurrency");
        var loginPermitLimit = loginConcurrency.GetValue("PermitLimit", 4);
        var loginQueueLimit = loginConcurrency.GetValue("QueueLimit", 20);
        options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
            PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == Login
                    ? RateLimitPartition.GetConcurrencyLimiter(Login, _ => new ConcurrencyLimiterOptions
                    {
                        PermitLimit = loginPermitLimit,
                        QueueLimit = loginQueueLimit,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    })
                    : RateLimitPartition.GetNoLimiter(string.Empty)),
            PartitionedRateLimiter.Create(global));
        options.AddPolicy(Login, CreatePolicy(limits.GetRequiredSection("Login"), IpKey));
        options.AddPolicy(Refresh, CreatePolicy(limits.GetRequiredSection("Refresh"), IpKey));
        options.AddPolicy(Sensitive, CreatePolicy(limits.GetRequiredSection("Sensitive"), UserOrIpKey));
        options.AddPolicy(External, CreatePolicy(limits.GetRequiredSection("External"), UserOrIpKey));
        options.OnRejected = async (rejection, cancellationToken) =>
        {
            var context = rejection.HttpContext;
            var remaining = rejection.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                ? retryAfter
                : TimeSpan.FromSeconds(limits.GetValue<int>("Global:WindowSeconds"));
            context.Response.Headers.RetryAfter = AuthErrors.RetryAfterSeconds(remaining).ToString(CultureInfo.InvariantCulture);

            var error = AuthErrors.RateLimited;
            await Results.Problem(statusCode: error.Status, title: error.Title, extensions: AuthHttp.Extensions(error.Code))
                .ExecuteAsync(context);
        };
    }

    private static Func<HttpContext, RateLimitPartition<string>> CreatePolicy(IConfiguration settings, Func<HttpContext, string> key)
    {
        var limit = settings.GetValue<int>("PermitLimit");
        var window = TimeSpan.FromSeconds(settings.GetValue<int>("WindowSeconds"));
        return context => RateLimitPartition.GetFixedWindowLimiter(key(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limit,
            Window = window
        });
    }

    private static string UserOrIpKey(HttpContext context) => context.User.Identity?.IsAuthenticated == true
        ? $"user:{context.User.GetUserId().ToString(CultureInfo.InvariantCulture)}"
        : IpKey(context);

    private static string IpKey(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (address?.AddressFamily != AddressFamily.InterNetworkV6 || address.IsIPv4MappedToIPv6)
            return $"ip:{context.RemoteIp()}";

        var prefix = address.GetAddressBytes();
        prefix.AsSpan(8).Clear();
        return $"ip:{new IPAddress(prefix)}/64";
    }
}
