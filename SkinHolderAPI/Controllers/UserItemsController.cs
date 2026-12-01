using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SkinHolderAPI.Application.UserItems;
using SkinHolderAPI.DTOs.UserItemsDto;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Route("[controller]")]
[Authorize]
public class UserItemsController(IUserItemsLogic userItemsLogic) : ControllerBase
{
    public readonly IUserItemsLogic _userItemsLogic = userItemsLogic;

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var userId = User.GetUserId();

        var userItems = await _userItemsLogic.GetUserItemsAsync(userId);

        if (userItems.Count == 0) return NotFound("No user items found.");

        return Ok(userItems);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] UserItemDto userItem)
    {
        var userId = User.GetUserId();

        if (userId != userItem.Userid) return BadRequest("User ID mismatch.");

        if (userItem == null) return BadRequest("UserItem cannot be null");

        if (userItem.Cantidad < 1) return BadRequest("Cantidad must be at least 1.");

        var success = await _userItemsLogic.CreateUserItemAsync(userItem);

        return success ? Ok("User item created successfully.") : BadRequest("Failed to create user item.");
    }

    [HttpPut]
    public async Task<IActionResult> Update([FromBody] UserItemDto userItems)
    {
        var userId = User.GetUserId();

        if (userId != userItems.Userid) return BadRequest("User ID mismatch.");

        if (userItems == null) return BadRequest("UserItem cannot be null");

        if (userItems.Cantidad < 0) return BadRequest("Cantidad cannot be negative.");

        var success = await _userItemsLogic.UpdateUserItemAsync(userItems);

        return success ? Ok("User item updated successfully.") : BadRequest("Failed to update user item.");
    }
}
