using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SkinHolderAPI.DTOs.Auth;
using SkinHolderAPI.Models;
using System.Globalization;

namespace SkinHolderAPI.Application.Auth;

public class JwtTokenLogic(IConfiguration configuration)
{
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };
    private readonly int _accessTokenMinutes = LoadAccessTokenMinutes(configuration);
    private readonly string _issuer = LoadRequired(configuration, "Jwt:Issuer");
    private readonly string _audience = LoadRequired(configuration, "Jwt:Audience");

    private SymmetricSecurityKey SigningKey { get; } = LoadSigningKey(configuration["Jwt:SigningKey"]);

    public TokenValidationParameters ValidationParameters => new()
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = _issuer,
        ValidAudience = _audience,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        IssuerSigningKey = SigningKey,
        NameClaimType = JwtRegisteredClaimNames.Name,
        ClockSkew = TimeSpan.FromSeconds(30)
    };

    public TokenResponse Issue(User user, Session session, string refreshToken, DateTime now, DateTime refreshExpiresAt)
    {
        var accessExpiresAt = now.AddMinutes(_accessTokenMinutes);
        var jwt = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _issuer,
            Audience = _audience,
            IssuedAt = now,
            Expires = accessExpiresAt,
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = user.Userid.ToString(CultureInfo.InvariantCulture),
                [JwtRegisteredClaimNames.Name] = user.Username,
                [JwtRegisteredClaimNames.Sid] = session.Publicid.ToString(),
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
                ["client"] = session.Client
            }
        });

        return new TokenResponse
        {
            AccessToken = jwt,
            AccessTokenExpiresAt = accessExpiresAt,
            RefreshToken = refreshToken,
            RefreshTokenExpiresAt = refreshExpiresAt,
            SessionId = session.Publicid,
            User = new AuthUserDto(user.Userid, user.Username)
        };
    }

    private static SymmetricSecurityKey LoadSigningKey(string? value)
    {
        if (value is not null)
        {
            try
            {
                var bytes = Convert.FromBase64String(value);
                if (bytes.Length >= 32) return new SymmetricSecurityKey(bytes);
            }
            catch (FormatException)
            {
            }
        }

        throw new InvalidOperationException("Jwt:SigningKey debe ser Base64 y contener al menos 32 bytes.");
    }

    private static string LoadRequired(IConfiguration configuration, string key) =>
        !string.IsNullOrWhiteSpace(configuration[key])
            ? configuration[key]!
            : throw new InvalidOperationException($"{key} es obligatorio.");

    private static int LoadAccessTokenMinutes(IConfiguration configuration)
    {
        var minutes = configuration.GetValue<int>("Jwt:AccessTokenMinutes");
        return minutes > 0
            ? minutes
            : throw new InvalidOperationException("Jwt:AccessTokenMinutes debe ser mayor que 0.");
    }
}
