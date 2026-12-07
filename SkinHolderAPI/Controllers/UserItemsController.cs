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
    [HttpGet]
    [EndpointSummary("Consulta las posiciones actuales del usuario.")]
    [ProducesResponseType<List<UserItemDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<UserItemDto>>> GetAsync(CancellationToken cancellationToken) =>
        Ok(await userItemsLogic.GetUserItemsAsync(User.GetUserId(), cancellationToken));

    [HttpPost]
    [EndpointSummary("Crea una posición para el usuario autenticado.")]
    [ProducesResponseType<UserItemDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CreateAsync([FromBody] CreateUserItemRequest request, CancellationToken cancellationToken)
    {
        var (userItem, error) = await userItemsLogic.CreateUserItemAsync(User.GetUserId(), request, cancellationToken);
        return error is null ? StatusCode(StatusCodes.Status201Created, userItem) : this.ApiProblem(error);
    }

    [HttpPut("{userItemId:long}")]
    [EndpointSummary("Actualiza una posición del usuario autenticado.")]
    [ProducesResponseType<UserItemDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> UpdateAsync(long userItemId, [FromBody] UpdateUserItemRequest request, CancellationToken cancellationToken) =>
        await userItemsLogic.UpdateUserItemAsync(User.GetUserId(), userItemId, request, cancellationToken) is { } userItem
            ? Ok(userItem)
            : this.ApiProblem(ApiErrors.UserItemNotFound);

    [HttpDelete("{userItemId:long}")]
    [EndpointSummary("Elimina una posición del usuario autenticado sin tocar su histórico.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteAsync(long userItemId, CancellationToken cancellationToken) =>
        await userItemsLogic.DeleteUserItemAsync(User.GetUserId(), userItemId, cancellationToken)
            ? NoContent()
            : this.ApiProblem(ApiErrors.UserItemNotFound);
}
