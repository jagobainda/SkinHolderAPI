namespace SkinHolderAPI.Models;

public partial class Session
{
    public long Sessionid { get; set; }

    public Guid Publicid { get; set; }

    public int Userid { get; set; }

    public string Client { get; set; } = null!;

    public string? Devicename { get; set; }

    public string Ipaddress { get; set; } = null!;

    public string? Useragent { get; set; }

    public byte[] Refreshtokenhash { get; set; } = null!;

    public DateTime Createdat { get; set; }

    public DateTime Lastusedat { get; set; }

    public DateTime Expiresat { get; set; }

    public DateTime Absoluteexpiresat { get; set; }

    public DateTime? Revokedat { get; set; }

    public string? Revokereason { get; set; }

    public virtual User User { get; set; } = null!;
}
