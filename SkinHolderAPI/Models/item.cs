namespace SkinHolderAPI.Models;

public partial class Item
{
    public int Itemid { get; set; }

    public string Markethashname { get; set; } = null!;

    public virtual ICollection<Itemprecio> Itemprecios { get; set; } = new List<Itemprecio>();

    public virtual ICollection<Useritem> Useritems { get; set; } = new List<Useritem>();
}
