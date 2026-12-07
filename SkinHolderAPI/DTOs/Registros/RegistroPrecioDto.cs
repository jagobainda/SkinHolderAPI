namespace SkinHolderAPI.DTOs.Registros;

public class RegistroPrecioDto
{
    public int ItemId { get; set; }

    public string MarketHashName { get; set; } = string.Empty;

    public int Cantidad { get; set; }

    public decimal? PrecioMedioCompra { get; set; }

    public decimal? PrecioSteam { get; set; }

    public decimal? PrecioCsFloat { get; set; }

    public decimal? PrecioBuff { get; set; }
}
