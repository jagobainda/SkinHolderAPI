namespace SkinHolderAPI.Models;

public partial class Itemprecio
{
    public long Itemprecioid { get; set; }

    public long Registroid { get; set; }

    public int Itemid { get; set; }

    public int Cantidad { get; set; }

    public decimal? Preciomediocompra { get; set; }

    public decimal? Preciosteam { get; set; }

    public decimal? Preciocsfloat { get; set; }

    public decimal? Preciobuff { get; set; }

    public virtual Item Item { get; set; } = null!;

    public virtual Registro Registro { get; set; } = null!;
}
