using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SkinHolderAPI.Application.Items;
using SkinHolderAPI.DTOs.Items;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Route("[controller]")]
[Authorize]
public class ItemsController(IItemsLogic itemsLogic) : ControllerBase
{
    public readonly IItemsLogic _itemsLogic = itemsLogic;

    /// <summary>Consulta el catálogo de ítems.</summary>
    [HttpGet]
    [ProducesResponseType<List<ItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get()
    {
        var items = await _itemsLogic.GetItemsAsync();

        return Ok(items);
    }
}
