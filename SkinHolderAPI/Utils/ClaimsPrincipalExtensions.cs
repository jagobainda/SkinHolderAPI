using Microsoft.IdentityModel.JsonWebTokens;
using System.Globalization;
using System.Security.Claims;

namespace SkinHolderAPI.Utils;

public static class ClaimsPrincipalExtensions
{
    public static int GetUserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(JwtRegisteredClaimNames.Sub)!, CultureInfo.InvariantCulture);

    public static Guid GetSessionId(this ClaimsPrincipal user) =>
        Guid.ParseExact(user.FindFirstValue(JwtRegisteredClaimNames.Sid)!, "D");

    public static string? GetClient(this ClaimsPrincipal user) => user.FindFirstValue("client");

    public static bool TryGetUserId(this ClaimsPrincipal user, out int userId) =>
        int.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), NumberStyles.None, CultureInfo.InvariantCulture,
            out userId) && userId > 0;

    public static bool TryGetSessionId(this ClaimsPrincipal user, out Guid sessionId) =>
        Guid.TryParseExact(user.FindFirstValue(JwtRegisteredClaimNames.Sid), "D", out sessionId) && sessionId != Guid.Empty;
}
