namespace SkinHolderAPI.DTOs.Auth;

public class TokenResponse
{
    public required string AccessToken { get; init; }

    public DateTime AccessTokenExpiresAt { get; init; }

    public required string RefreshToken { get; init; }

    public DateTime RefreshTokenExpiresAt { get; init; }

    public Guid SessionId { get; init; }

    public required AuthUserDto User { get; init; }
}

public record AuthUserDto(int Id, string Username);

public record AuthMeDto(int Id, string Username, DateTimeOffset CreatedAt, string Client, Guid SessionId);

public record AuthSessionDto(
    Guid Id,
    string Client,
    string? DeviceName,
    string IpAddress,
    string? UserAgent,
    DateTime CreatedAt,
    DateTime LastUsedAt,
    DateTime ExpiresAt,
    bool Current);
