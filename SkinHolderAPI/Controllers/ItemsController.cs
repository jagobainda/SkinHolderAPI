using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SkinHolderAPI.Application.Items;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Route("[controller]")]
[Authorize]
public class ItemsController(IItemsLogic itemsLogic) : ControllerBase
{
    public readonly IItemsLogic _itemsLogic = itemsLogic;

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var items = await _itemsLogic.GetItemsAsync();

        return Ok(items);
    }
}
