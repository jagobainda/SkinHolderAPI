using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SkinHolderAPI.Application.Items;
using SkinHolderAPI.DTOs.Items;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Route("[controller]")]
[Authorize]
[ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
public class ItemsController(IItemsLogic itemsLogic) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<List<ItemDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<ItemDto>>> Get(CancellationToken cancellationToken) =>
        Ok(await itemsLogic.GetItemsAsync(cancellationToken));
}
