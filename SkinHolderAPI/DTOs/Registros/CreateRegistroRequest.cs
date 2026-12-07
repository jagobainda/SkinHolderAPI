using SkinHolderAPI.Utils;

namespace SkinHolderAPI.DTOs.Registros;

public class CreateRegistroRequest
{
    public List<RegistroPrecioRequest> Precios { get; set; } = [];
}

public class RegistroPrecioRequest
{
    public int ItemId { get; set; }

    public decimal? PrecioSteam { get; set => field = Amount.Round(value); }

    public decimal? PrecioCsFloat { get; set => field = Amount.Round(value); }

    public decimal? PrecioBuff { get; set => field = Amount.Round(value); }
}
