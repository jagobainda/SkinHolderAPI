namespace SkinHolderAPI.DTOs.UserItemsDto;

public class UserItemDto
{
    public long UserItemId { get; set; }

    public int ItemId { get; set; }

    public string MarketHashName { get; set; } = string.Empty;

    public int Cantidad { get; set; }

    public decimal? PrecioMedioCompra { get; set; }
}
