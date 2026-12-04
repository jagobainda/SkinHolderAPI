using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SkinHolderAPI.Application.Loggers;
using SkinHolderAPI.DTOs.Loggers;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Route("[controller]")]
[Authorize]
public class LogController(ILogLogic logLogic) : ControllerBase
{
    private readonly ILogLogic _logLogic = logLogic;

    /// <summary>Registra un mensaje de diagnóstico del cliente.</summary>
    [HttpPost("AddLog")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> AddLog([FromBody] LoggerDto loggerDto)
    {
        if (loggerDto == null) return BadRequest("Log cannot be null.");
        if (string.IsNullOrWhiteSpace(loggerDto.LogDescription) || loggerDto.LogDescription.Length > 500) return BadRequest("Invalid log description.");

        var success = await _logLogic.AddLogAsync(loggerDto);

        return Ok(success);
    }
}
