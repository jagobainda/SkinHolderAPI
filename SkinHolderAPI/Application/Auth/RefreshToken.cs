using Microsoft.IdentityModel.Tokens;
using System.Security.Cryptography;

namespace SkinHolderAPI.Application.Auth;

public static class RefreshToken
{
    public static (string Token, byte[] Hash) Create(Guid sessionId)
    {
        var secret = RandomNumberGenerator.GetBytes(32);
        return ($"{sessionId}.{Base64UrlEncoder.Encode(secret)}", SHA256.HashData(secret));
    }

    public static bool TryRead(string token, out Guid sessionId, out byte[] hash)
    {
        sessionId = default;
        hash = [];
        if (token.Length != 80 || token[36] != '.' || !Guid.TryParseExact(token.AsSpan(0, 36), "D", out sessionId))
            return false;

        var encoded = token[37..];
        try
        {
            var bytes = Base64UrlEncoder.DecodeBytes(encoded);
            if (bytes.Length != 32 || Base64UrlEncoder.Encode(bytes) != encoded) return false;

            hash = SHA256.HashData(bytes);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
