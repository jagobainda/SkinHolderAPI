using SkinHolderAPI.Utils;
using System.ComponentModel.DataAnnotations;

namespace SkinHolderAPI.DTOs.UserItemsDto;

public class UpdateUserItemRequest
{
    [Range(1, 1_000_000)]
    public int Cantidad { get; set; }

    [Range(0d, 99_999_999.99d)]
    public decimal? PrecioMedioCompra { get; set => field = Amount.Round(value); }
}

public class CreateUserItemRequest : UpdateUserItemRequest
{
    public int ItemId { get; set; }
}
