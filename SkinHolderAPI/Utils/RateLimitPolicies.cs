using Microsoft.AspNetCore.RateLimiting;
using SkinHolderAPI.Application.Auth;
using System.Globalization;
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
        options.GlobalLimiter = PartitionedRateLimiter.Create(global);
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

    private static string IpKey(HttpContext context) => $"ip:{context.RemoteIp()}";
}
