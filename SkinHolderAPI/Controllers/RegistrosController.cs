using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SkinHolderAPI.Application.Registros;
using SkinHolderAPI.DTOs.Registros;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Route("[controller]")]
[Authorize]
public class RegistrosController(IRegistrosLogic registrosLogic) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Consulta los registros de cartera del usuario, del más reciente al más antiguo.")]
    [ProducesResponseType<List<RegistroDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<RegistroDto>>> GetAsync(CancellationToken cancellationToken) =>
        Ok(await registrosLogic.GetRegistrosAsync(User.GetUserId(), cancellationToken));

    [HttpGet("last")]
    [EndpointSummary("Consulta el último registro de cartera del usuario.")]
    [ProducesResponseType<RegistroDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetLastAsync(CancellationToken cancellationToken) =>
        await registrosLogic.GetLastRegistroAsync(User.GetUserId(), cancellationToken) is { } registro
            ? Ok(registro)
            : this.ApiProblem(ApiErrors.RegistroNotFound);

    [HttpPost]
    [EndpointSummary("Crea un registro de cartera con los precios de las posiciones actuales en una sola transacción.")]
    [ProducesResponseType<RegistroDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> CreateAsync([FromBody] CreateRegistroRequest request, CancellationToken cancellationToken)
    {
        var (registro, error) = await registrosLogic.CreateRegistroAsync(User.GetUserId(), request, cancellationToken);
        return error is null ? StatusCode(StatusCodes.Status201Created, registro) : this.ApiProblem(error);
    }

    [HttpGet("{registroId:long}/precios")]
    [EndpointSummary("Consulta los precios guardados en un registro propio.")]
    [ProducesResponseType<List<RegistroPrecioDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetPreciosAsync(long registroId, CancellationToken cancellationToken) =>
        await registrosLogic.GetPreciosAsync(User.GetUserId(), registroId, cancellationToken) is { } precios
            ? Ok(precios)
            : this.ApiProblem(ApiErrors.RegistroNotFound);

    [HttpDelete("{registroId:long}")]
    [EndpointSummary("Elimina un registro propio y sus precios.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteAsync(long registroId, CancellationToken cancellationToken) =>
        await registrosLogic.DeleteRegistroAsync(User.GetUserId(), registroId, cancellationToken)
            ? NoContent()
            : this.ApiProblem(ApiErrors.RegistroNotFound);
}
