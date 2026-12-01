namespace SkinHolderAPI.DTOs.Stats;

public record RegistroPointDto(long RegistroId, DateTimeOffset Date)
{
    /// <summary>Timestamp in Europe/Madrid with the offset for the stored wall time.</summary>
    public DateTimeOffset Date { get; init; } = Date;
}

public record ChangeDto(decimal Absolute, decimal? Percent)
{
    /// <summary>Percentage change in percentage points. Null when the baseline is zero.</summary>
    public decimal? Percent { get; init; } = Percent;
}

public record PortfolioChangeDto(RegistroPointDto Baseline, IReadOnlyDictionary<string, ChangeDto?> Markets);

public record PriceExtremeDto(RegistroPointDto Registro, decimal Value);

public record PortfolioMarketDto(decimal? Value, ChangeDto? ProfitLoss, PriceExtremeDto? Maximum, PriceExtremeDto? Minimum, ChangeDto? Drawdown)
{
    /// <summary>Compares the latest stored total with the cost basis of current holdings. This comparison is approximate.</summary>
    public ChangeDto? ProfitLoss { get; init; } = ProfitLoss;
}

public record StatsSummaryDto(
    decimal Invested,
    bool ProfitLossIsApproximation,
    int DistinctItems,
    long Units,
    int RegistroCount,
    RegistroPointDto? FirstRegistro,
    RegistroPointDto? LastRegistro,
    IReadOnlyList<string> BestMarkets,
    IReadOnlyDictionary<string, PortfolioMarketDto> Markets,
    IReadOnlyDictionary<string, PortfolioChangeDto?> Changes)
{
    /// <summary>Current quantity times current average purchase price, summed across holdings.</summary>
    public decimal Invested { get; init; } = Invested;
}

public record EvolutionPointDto(RegistroPointDto Registro, DateTimeOffset? PeriodStart, IReadOnlyDictionary<string, decimal?> Values)
{
    /// <summary>Start of the selected calendar period at midnight in Europe/Madrid. Null for per-registro points.</summary>
    public DateTimeOffset? PeriodStart { get; init; } = PeriodStart;
}

public record DrawdownPointDto(RegistroPointDto Registro, ChangeDto Change);

public record DrawdownEpisodeDto(RegistroPointDto Peak, RegistroPointDto Valley, RegistroPointDto? Recovery, ChangeDto Change);

public record PeriodReturnDto(DateTimeOffset PeriodStart, RegistroPointDto Close, ChangeDto? Change)
{
    /// <summary>Start of the calendar period at midnight in Europe/Madrid.</summary>
    public DateTimeOffset PeriodStart { get; init; } = PeriodStart;
}

public record StreaksDto(int LongestPositive, int LongestNegative, int Current)
{
    /// <summary>Consecutive positive periods as a positive count or consecutive negative periods as a negative count.</summary>
    public int Current { get; init; } = Current;
}

public record PeriodPerformanceDto(
    IReadOnlyList<PeriodReturnDto> Periods,
    PeriodReturnDto? Best,
    PeriodReturnDto? Worst,
    decimal? Volatility,
    decimal? PositivePercent,
    StreaksDto Streaks)
{
    /// <summary>Population standard deviation of observed period returns in percentage points, without annualization.</summary>
    public decimal? Volatility { get; init; } = Volatility;

    /// <summary>Share of observed returns greater than zero, in percentage points.</summary>
    public decimal? PositivePercent { get; init; } = PositivePercent;
}

public record MarketPerformanceDto(
    IReadOnlyList<DrawdownPointDto> Drawdown,
    DrawdownEpisodeDto? MaximumDrawdown,
    IReadOnlyDictionary<string, PeriodPerformanceDto> ByPeriod);

public record EvolutionDto(
    IReadOnlyList<EvolutionPointDto> Points,
    decimal InvestedLine,
    bool IsApproximation,
    IReadOnlyDictionary<string, MarketPerformanceDto> Performance)
{
    /// <summary>Current invested amount used as a constant reference line at all snapshot dates. This line is approximate for historical dates.</summary>
    public decimal InvestedLine { get; init; } = InvestedLine;
}
