using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SkinHolderAPI.Application.Apis;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Route("[controller]")]
[Authorize]
[EnableRateLimiting(RateLimitPolicies.External)]
public class ApiQueryController(IApiQueryLogic apiQueryLogic) : ControllerBase
{
    private readonly IApiQueryLogic _apiQueryLogic = apiQueryLogic;

    [HttpPost("GetGamerPayPrices")]
    public async Task<IActionResult> GetGamerPayPrices([FromBody] List<string> itemNames)
    {
        if (itemNames == null || itemNames.Count == 0) return BadRequest("Item names cannot be null or empty.");
        if (itemNames.Count > 250) return BadRequest("Too many item names.");
        if (itemNames.Any(n => string.IsNullOrWhiteSpace(n) || n.Length > 300)) return BadRequest("Invalid item name detected.");

        var prices = await _apiQueryLogic.GetGamerPayItemPricesAsync(itemNames);

        return Ok(prices);
    }

    [HttpPost("GetCSFloatPrices")]
    public async Task<IActionResult> GetCSFloatPrices([FromBody] List<string> itemNames)
    {
        if (itemNames == null || itemNames.Count == 0) return BadRequest("Item names cannot be null or empty.");
        if (itemNames.Count > 250) return BadRequest("Too many item names.");
        if (itemNames.Any(n => string.IsNullOrWhiteSpace(n) || n.Length > 300)) return BadRequest("Invalid item name detected.");

        var prices = await _apiQueryLogic.GetCSFloatItemPricesAsync(itemNames);

        return Ok(prices);
    }
}
