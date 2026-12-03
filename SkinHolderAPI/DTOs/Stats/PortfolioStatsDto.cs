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

public record PortfolioChangeDto(IReadOnlyDictionary<string, ChangeDto?> Markets);

public record RegistroChangeDto(RegistroPointDto Baseline, IReadOnlyDictionary<string, ChangeDto?> Markets);

public record PortfolioMarketDto(decimal? Value, ChangeDto? ProfitLoss, ChangeDto? Drawdown)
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
    RegistroPointDto? LastRegistro,
    IReadOnlyList<string> BestMarkets,
    IReadOnlyDictionary<string, PortfolioMarketDto> Markets,
    IReadOnlyDictionary<string, PortfolioChangeDto?> Changes)
{
    /// <summary>Current quantity times current average purchase price, summed across holdings.</summary>
    public decimal Invested { get; init; } = Invested;
}

public record EvolutionPointDto(RegistroPointDto Registro, IReadOnlyDictionary<string, decimal?> Values);

public record EvolutionDto(
    IReadOnlyList<EvolutionPointDto> Points,
    decimal InvestedLine,
    bool IsApproximation)
{
    /// <summary>Current invested amount used as a constant reference line at all snapshot dates. This line is approximate for historical dates.</summary>
    public decimal InvestedLine { get; init; } = InvestedLine;
}
