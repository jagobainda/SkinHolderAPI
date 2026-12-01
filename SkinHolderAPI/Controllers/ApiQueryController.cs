using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SkinHolderAPI.Application.Apis;
using SkinHolderAPI.DTOs.ApiQuery;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Route("[controller]")]
[Authorize]
[EnableRateLimiting(RateLimitPolicies.External)]
public class ApiQueryController(IApiQueryLogic apiQueryLogic) : ControllerBase
{
    private readonly IApiQueryLogic _apiQueryLogic = apiQueryLogic;

    /// <summary>Consulta los precios de GamerPay para los ítems indicados.</summary>
    [HttpPost("GetGamerPayPrices")]
    [ProducesResponseType<List<GamerPayItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetGamerPayPrices([FromBody] List<string> itemNames)
    {
        if (itemNames == null || itemNames.Count == 0) return BadRequest("Item names cannot be null or empty.");
        if (itemNames.Count > 250) return BadRequest("Too many item names.");
        if (itemNames.Any(n => string.IsNullOrWhiteSpace(n) || n.Length > 300)) return BadRequest("Invalid item name detected.");

        var prices = await _apiQueryLogic.GetGamerPayItemPricesAsync(itemNames);

        return Ok(prices);
    }

    /// <summary>Consulta los precios de CSFloat para los ítems indicados.</summary>
    [HttpPost("GetCSFloatPrices")]
    [ProducesResponseType<List<CSFloatItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetCSFloatPrices([FromBody] List<string> itemNames)
    {
        if (itemNames == null || itemNames.Count == 0) return BadRequest("Item names cannot be null or empty.");
        if (itemNames.Count > 250) return BadRequest("Too many item names.");
        if (itemNames.Any(n => string.IsNullOrWhiteSpace(n) || n.Length > 300)) return BadRequest("Invalid item name detected.");

        var prices = await _apiQueryLogic.GetCSFloatItemPricesAsync(itemNames);

        return Ok(prices);
    }
}
