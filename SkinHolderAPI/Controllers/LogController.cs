using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SkinHolderAPI.Application.Loggers;
using SkinHolderAPI.DTOs.Loggers;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Route("[controller]")]
[Authorize]
public class LogController(ILogLogic logLogic) : ControllerBase
{
    [EndpointSummary("Registra un mensaje de diagnóstico del cliente.")]
    [HttpPost("AddLog")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<bool>> AddLog([FromBody] LoggerDto loggerDto) =>
        Ok(await logLogic.AddLogAsync(loggerDto, User.GetUserId()));
}
