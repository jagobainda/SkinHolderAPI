using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.Application.Stats;
using SkinHolderAPI.DTOs.Stats;
using SkinHolderAPI.Utils;
using System.ComponentModel.DataAnnotations;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Authorize]
[Route("stats")]
[TypeFilter(typeof(StatsQueryFilter))]
[ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
public class StatsController(IStatsLogic statsLogic) : ControllerBase
{
    [HttpGet("summary")]
    [ProducesResponseType<StatsSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<StatsSummaryDto>> GetSummaryAsync([FromQuery] StatsQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetSummaryAsync(User.GetUserId(), query, cancellationToken));

    [HttpGet("evolution")]
    [ProducesResponseType<EvolutionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<EvolutionDto>> GetEvolutionAsync([FromQuery] StatsQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetEvolutionAsync(User.GetUserId(), query, cancellationToken));

    [HttpGet("attribution")]
    [ProducesResponseType<AttributionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<AttributionDto>> GetAttributionAsync(
        [FromQuery, BindRequired, Range(1L, long.MaxValue)] long registroId,
        [FromQuery, Range(1L, long.MaxValue)] long? compareTo,
        [FromQuery] StatsMarketQuery query,
        CancellationToken cancellationToken)
    {
        if (compareTo == registroId)
        {
            ModelState.AddModelError(nameof(compareTo), "CompareTo must refer to a different snapshot.");
            return ValidationProblem(ModelState);
        }

        var attribution = await statsLogic.GetAttributionAsync(User.GetUserId(), registroId, compareTo, query.Market, cancellationToken);
        return attribution == null ? RegistroNotFound() : Ok(attribution);
    }

    [HttpGet("items")]
    [ProducesResponseType<ItemsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<ItemsDto>> GetItemsAsync([FromQuery] StatsPageQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetItemsAsync(User.GetUserId(), query, cancellationToken));

    [HttpGet("items/{itemId}/history")]
    [ProducesResponseType<ItemHistoryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<ItemHistoryDto>> GetItemHistoryAsync(
        [FromRoute, Range(1, int.MaxValue)] int itemId, [FromQuery] StatsQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetItemHistoryAsync(User.GetUserId(), itemId, query, cancellationToken));

    [HttpGet("movers")]
    [ProducesResponseType<MoversDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<MoversDto>> GetMoversAsync([FromQuery] StatsMoversQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetMoversAsync(User.GetUserId(), query, cancellationToken));

    [HttpGet("composition")]
    [ProducesResponseType<CompositionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<CompositionDto>> GetCompositionAsync([FromQuery] StatsQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetCompositionAsync(User.GetUserId(), query, cancellationToken));

    [HttpGet("activity")]
    [ProducesResponseType<ActivityDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<ActivityDto>> GetActivityAsync([FromQuery] StatsDateQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetActivityAsync(User.GetUserId(), query, cancellationToken));

    [HttpGet("registros")]
    [ProducesResponseType<PageDto<RegistroStatsDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<PageDto<RegistroStatsDto>>> GetRegistrosAsync([FromQuery] StatsPageQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetRegistrosAsync(User.GetUserId(), query, cancellationToken));

    [HttpGet("registros/{registroId}")]
    [ProducesResponseType<RegistroDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<RegistroDetailDto>> GetRegistroAsync(
        [FromRoute, Range(1L, long.MaxValue)] long registroId, [FromQuery] StatsMarketQuery query, CancellationToken cancellationToken)
    {
        var registro = await statsLogic.GetRegistroAsync(User.GetUserId(), registroId, query.Market, cancellationToken);
        return registro == null ? RegistroNotFound() : Ok(registro);
    }

    private ObjectResult RegistroNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, extensions: AuthHttp.Extensions("registro_not_found"));
}

public class StatsQueryFilter(IStatsLogic statsLogic) : ActionFilterAttribute, IAlwaysRunResultFilter
{
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var query = context.ActionArguments.Values.OfType<StatsDateQuery>().FirstOrDefault();
        if (query is { From: null, To: { } to } &&
            await statsLogic.ExceedsHistoricalRangeAsync(context.HttpContext.User.GetUserId(), to, context.HttpContext.RequestAborted))
        {
            context.ModelState.AddModelError(nameof(StatsDateQuery.To), StatsDateQuery.MaximumRangeError);
            context.Result = ((ControllerBase)context.Controller).ValidationProblem(context.ModelState);
            return;
        }

        await next();
    }

    public override void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is ObjectResult { Value: ValidationProblemDetails problem })
            problem.Extensions.TryAdd("code", AuthErrors.ValidationFailed);
    }
}
