namespace SkinHolderAPI.Application.Auth;

public class AuthOptions
{
    private static readonly string[] RequiredClients = ["web", "desktop", "android"];

    public Dictionary<string, ClientSessionOptions> Clients { get; set; } = [];

    public LockoutOptions Lockout { get; set; } = new();

    public bool IsValid() =>
        Clients is not null &&
        RequiredClients.All(client => Clients.TryGetValue(client, out var session) && session is not null && session.IsValid()) &&
        Clients.Values.All(session => session is not null && session.IsValid()) &&
        Lockout is not null && Lockout.IsValid();
}

public class ClientSessionOptions
{
    public int IdleDays { get; set; }

    public int AbsoluteDays { get; set; }

    public bool IsValid() => IdleDays > 0 && AbsoluteDays >= IdleDays;
}

public class LockoutOptions
{
    public int FreeAttempts { get; set; }

    public int BaseMinutes { get; set; }

    public int MaxMinutes { get; set; }

    public int ResetHours { get; set; }

    public int FirstFailureMinutes => FreeAttempts == 1 ? Math.Min(BaseMinutes, MaxMinutes) : 0;

    public bool IsValid() => FreeAttempts > 0 && BaseMinutes > 0 && MaxMinutes >= BaseMinutes && ResetHours > 0;
}

public class TurnstileOptions
{
    public string? SecretKey { get; set; }

    public string[] AllowedHostnames { get; set; } = [];

    public string ExpectedAction { get; set; } = string.Empty;
}
