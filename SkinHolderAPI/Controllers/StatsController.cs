using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SkinHolderAPI.Application.Stats;
using SkinHolderAPI.DTOs.Stats;
using SkinHolderAPI.Utils;
using System.ComponentModel.DataAnnotations;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Authorize]
[Route("stats")]
[TypeFilter(typeof(StatsDateRangeFilter))]
[ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
public class StatsController(IStatsLogic statsLogic) : ControllerBase
{
    /// <summary>Returns the portfolio totals, current cost basis and changes across the selected snapshots.</summary>
    [HttpGet("summary")]
    [ProducesResponseType<StatsSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<StatsSummaryDto>> GetSummaryAsync([FromQuery] StatsQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetSummaryAsync(User.GetUserId(), query, cancellationToken));

    /// <summary>Returns the portfolio time series, drawdowns and returns by Madrid calendar day, week and month.</summary>
    [HttpGet("evolution")]
    [ProducesResponseType<EvolutionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<EvolutionDto>> GetEvolutionAsync([FromQuery] StatsEvolutionQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetEvolutionAsync(User.GetUserId(), query, cancellationToken));

    /// <summary>Estimates each item's contribution to a change between two of the current user's snapshots.</summary>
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
        return attribution == null ? NotFound() : Ok(attribution);
    }

    /// <summary>Compares historical market totals, ranks item spreads and estimates sale proceeds on priced holdings.</summary>
    [HttpGet("markets")]
    [ProducesResponseType<MarketsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<MarketsDto>> GetMarketsAsync([FromQuery] StatsQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetMarketsAsync(User.GetUserId(), query, cancellationToken));

    /// <summary>Returns a page of current holdings valued at the latest selected snapshot, with historical price and cost metrics.</summary>
    [HttpGet("items")]
    [ProducesResponseType<ItemsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<ItemsDto>> GetItemsAsync([FromQuery] StatsPageQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetItemsAsync(User.GetUserId(), query, cancellationToken));

    /// <summary>Returns the stored unit price series and estimated values based on the current quantity of a catalogue item.</summary>
    [HttpGet("items/{itemId}/history")]
    [ProducesResponseType<ItemHistoryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<ItemHistoryDto>> GetItemHistoryAsync(
        [FromRoute, Range(1, int.MaxValue)] int itemId, [FromQuery] StatsQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetItemHistoryAsync(User.GetUserId(), itemId, query, cancellationToken));

    /// <summary>Ranks gains and losses by percentage and estimated holding value for the requested lookback.</summary>
    [HttpGet("movers")]
    [ProducesResponseType<MoversDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<MoversDto>> GetMoversAsync([FromQuery] StatsMoversQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetMoversAsync(User.GetUserId(), query, cancellationToken));

    /// <summary>Groups current holdings by item category and measures concentration in the latest selected snapshot.</summary>
    [HttpGet("composition")]
    [ProducesResponseType<CompositionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<CompositionDto>> GetCompositionAsync([FromQuery] StatsQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetCompositionAsync(User.GetUserId(), query, cancellationToken));

    /// <summary>Returns snapshot frequency and intervals, and login activity by client, device and Madrid calendar month.</summary>
    [HttpGet("activity")]
    [ProducesResponseType<ActivityDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<ActivityDto>> GetActivityAsync([FromQuery] StatsDateQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetActivityAsync(User.GetUserId(), query, cancellationToken));

    /// <summary>Returns a page of stored portfolio snapshots with the change from the previous snapshot.</summary>
    [HttpGet("registros")]
    [ProducesResponseType<PageDto<RegistroStatsDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<PageDto<RegistroStatsDto>>> GetRegistrosAsync([FromQuery] StatsPageQuery query, CancellationToken cancellationToken) =>
        Ok(await statsLogic.GetRegistrosAsync(User.GetUserId(), query, cancellationToken));

    /// <summary>Returns a stored portfolio snapshot, its item prices and estimated values at current quantities.</summary>
    [HttpGet("registros/{registroId}")]
    [ProducesResponseType<RegistroDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<RegistroDetailDto>> GetRegistroAsync(
        [FromRoute, Range(1L, long.MaxValue)] long registroId, [FromQuery] StatsMarketQuery query, CancellationToken cancellationToken)
    {
        var registro = await statsLogic.GetRegistroAsync(User.GetUserId(), registroId, query.Market, cancellationToken);
        return registro == null ? NotFound() : Ok(registro);
    }
}

public class StatsDateRangeFilter(IStatsLogic statsLogic) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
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
}
