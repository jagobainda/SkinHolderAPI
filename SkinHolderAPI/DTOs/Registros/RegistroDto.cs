namespace SkinHolderAPI.DTOs.Registros;

public class RegistroDto
{
    public long RegistroId { get; set; }

    public DateTimeOffset FechaHora { get; set; }

    public decimal? TotalSteam { get; set; }

    public decimal? TotalCsFloat { get; set; }

    public decimal? TotalBuff { get; set; }
}
