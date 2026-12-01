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
    private readonly IRegistrosLogic _registrosLogic = registrosLogic;

    /// <summary>Consulta el último registro de cartera del usuario.</summary>
    [HttpGet("GetLastRegistro")]
    [ProducesResponseType<RegistroDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetLastRegistro()
    {
        var userId = GetUserId();

        var registro = await _registrosLogic.GetLastRegistroAsync(userId);

        if (registro == null) return BadRequest();

        return Ok(registro);
    }

    /// <summary>Consulta los registros de cartera del usuario.</summary>
    [HttpGet]
    [ProducesResponseType<List<RegistroDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Get()
    {
        var userId = GetUserId();

        var registros = await _registrosLogic.GetRegistrosAsync(userId);

        if (registros.Count == 0) return NoContent();

        return Ok(registros);
    }

    /// <summary>Crea un registro de cartera y devuelve su identificador.</summary>
    [HttpPost]
    [ProducesResponseType<long>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] RegistroDto registroDto)
    {
        if (registroDto == null) return BadRequest("Registro cannot be null");

        var userId = GetUserId();

        if (userId != registroDto.Userid) return BadRequest("User ID mismatch.");

        if (registroDto == null) return BadRequest("Registro cannot be null");

        var registroId = await _registrosLogic.CreateRegistroAsync(registroDto);

        return registroId != 0 ? Ok(registroId) : BadRequest("Failed to create registro.");
    }

    /// <summary>Elimina un registro de cartera propio.</summary>
    [HttpDelete]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<string>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(long registroId)
    {
        if (registroId < 1) return BadRequest("Invalid registroId.");

        var userId = GetUserId();

        var registro = await _registrosLogic.GetRegistroAsync(registroId);

        if (registro == null) return NotFound("Registro not found.");

        if (registro.Userid != userId) return Forbid();

        var success = await _registrosLogic.DeleteRegistroAsync(registroId);

        return success ? Ok("Registro deleted successfully.") : BadRequest("Failed to delete registro.");
    }

    private int GetUserId() => User.GetUserId();
}
