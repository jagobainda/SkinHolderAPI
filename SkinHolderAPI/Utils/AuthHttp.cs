using Microsoft.AspNetCore.Mvc;
using SkinHolderAPI.Application.Auth;
using System.Globalization;
using System.Net;

namespace SkinHolderAPI.Utils;

public static class AuthHttp
{
    public static string RemoteIp(this HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress ?? IPAddress.Any;
        return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
    }

    public static string? SessionUserAgent(this HttpContext context)
    {
        var userAgent = context.Request.Headers.UserAgent.ToString();
        return userAgent.Length switch
        {
            0 => null,
            > 512 => userAgent[..(char.IsHighSurrogate(userAgent[511]) ? 511 : 512)],
            _ => userAgent
        };
    }

    public static IActionResult AuthProblem(this ControllerBase controller, AuthError error)
    {
        if (error.RetryAfter is int seconds)
            controller.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);

        return controller.Problem(statusCode: error.Status, title: error.Title, extensions: Extensions(error.Code));
    }

    public static IActionResult AuthValidationProblem(string field, string message) =>
        new BadRequestObjectResult(new ValidationProblemDetails(new Dictionary<string, string[]> { [field] = [message] })
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "La petición contiene datos no válidos",
            Extensions = Extensions(AuthErrors.ValidationFailed)
        })
        {
            ContentTypes = { "application/problem+json" }
        };

    public static Dictionary<string, object?> Extensions(string code) => new() { ["code"] = code };
}
