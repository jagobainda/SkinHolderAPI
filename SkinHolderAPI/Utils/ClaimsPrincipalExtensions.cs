using Microsoft.IdentityModel.JsonWebTokens;
using System.Security.Claims;

namespace SkinHolderAPI.Utils;

public static class ClaimsPrincipalExtensions
{
    public static int GetUserId(this ClaimsPrincipal user) => int.Parse(user.FindFirst(JwtRegisteredClaimNames.Sub)!.Value);
}
