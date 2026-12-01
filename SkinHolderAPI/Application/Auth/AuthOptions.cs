namespace SkinHolderAPI.Application.Auth;

public class AuthOptions
{
    public Dictionary<string, ClientSessionOptions> Clients { get; set; } = [];

    public LockoutOptions Lockout { get; set; } = new();
}

public class ClientSessionOptions
{
    public int IdleDays { get; set; }

    public int AbsoluteDays { get; set; }
}

public class LockoutOptions
{
    public int FreeAttempts { get; set; }

    public int BaseMinutes { get; set; }

    public int MaxMinutes { get; set; }

    public int ResetHours { get; set; }

    public int FirstFailureMinutes => FreeAttempts == 1 ? Math.Min(BaseMinutes, MaxMinutes) : 0;
}

public class TurnstileOptions
{
    public string? SecretKey { get; set; }

    public string[] AllowedHostnames { get; set; } = [];

    public string ExpectedAction { get; set; } = string.Empty;
}
