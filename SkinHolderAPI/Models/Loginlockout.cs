namespace SkinHolderAPI.Models;

public partial class Loginlockout
{
    public string Username { get; set; } = null!;

    public int Failedattempts { get; set; }

    public DateTime? Lockeduntil { get; set; }

    public DateTime Lastfailureat { get; set; }
}
