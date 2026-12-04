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
    public const string Sessions = "sessions";
    public const string External = "external";

    public static void Configure(RateLimiterOptions options, IConfiguration configuration)
    {
        var limits = configuration.GetRequiredSection("RateLimiting");
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        var globalSection = limits.GetRequiredSection("Global");
        var global = CreatePolicy(globalSection, UserOrIpKey);
        var login = CreatePolicy(limits.GetRequiredSection("Login"), IpKey);
        var loginConcurrency = limits.GetSection("LoginConcurrency");
        var loginPermitLimit = loginConcurrency.GetValue("PermitLimit", 4);
        var loginQueueLimit = loginConcurrency.GetValue("QueueLimit", 20);
        if (loginPermitLimit <= 0)
            throw new InvalidOperationException("RateLimiting:LoginConcurrency:PermitLimit debe ser mayor que 0.");
        if (loginQueueLimit < 0)
            throw new InvalidOperationException("RateLimiting:LoginConcurrency:QueueLimit no puede ser negativo.");

        var globalWindow = TimeSpan.FromSeconds(globalSection.GetValue<int>("WindowSeconds"));
        options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
            PartitionedRateLimiter.Create(global),
            PartitionedRateLimiter.Create<HttpContext, string>(context =>
                IsLoginEndpoint(context) ? login(context) : RateLimitPartition.GetNoLimiter(string.Empty)),
            PartitionedRateLimiter.Create<HttpContext, string>(context =>
                IsLoginEndpoint(context)
                    ? RateLimitPartition.GetConcurrencyLimiter(Login, _ => new ConcurrencyLimiterOptions
                    {
                        PermitLimit = loginPermitLimit,
                        QueueLimit = loginQueueLimit,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    })
                    : RateLimitPartition.GetNoLimiter(string.Empty)));
        options.AddPolicy(Login, _ => RateLimitPartition.GetNoLimiter(string.Empty));
        options.AddPolicy(Refresh, CreatePolicy(limits.GetRequiredSection("Refresh"), IpKey));
        options.AddPolicy(Sensitive, CreatePolicy(limits.GetRequiredSection("Sensitive"), UserOrIpKey));
        options.AddPolicy(Sessions, CreatePolicy(limits.GetRequiredSection("Sessions"), UserOrIpKey));
        options.AddPolicy(External, CreatePolicy(limits.GetRequiredSection("External"), UserOrIpKey));
        options.OnRejected = async (rejection, cancellationToken) =>
        {
            var context = rejection.HttpContext;
            var remaining = rejection.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                ? retryAfter
                : globalWindow;
            context.Response.Headers.RetryAfter = AuthErrors.RetryAfterSeconds(remaining).ToString(CultureInfo.InvariantCulture);

            var error = AuthErrors.RateLimited;
            await Results.Problem(statusCode: error.Status, title: error.Title, extensions: AuthHttp.Extensions(error.Code))
                .ExecuteAsync(context);
        };
    }

    private static Func<HttpContext, RateLimitPartition<string>> CreatePolicy(IConfigurationSection settings, Func<HttpContext, string> key)
    {
        var limit = settings.GetValue<int>("PermitLimit");
        var windowSeconds = settings.GetValue<int>("WindowSeconds");
        if (limit <= 0)
            throw new InvalidOperationException($"{settings.Path}:PermitLimit debe ser mayor que 0.");
        if (windowSeconds <= 0)
            throw new InvalidOperationException($"{settings.Path}:WindowSeconds debe ser mayor que 0.");

        var window = TimeSpan.FromSeconds(windowSeconds);
        return context => RateLimitPartition.GetFixedWindowLimiter(key(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limit,
            Window = window
        });
    }

    private static bool IsLoginEndpoint(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == Login;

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
