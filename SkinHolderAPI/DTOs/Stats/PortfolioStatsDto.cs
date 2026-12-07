namespace SkinHolderAPI.DTOs.Stats;

public record RegistroPointDto(long RegistroId, DateTimeOffset Date);

public record ChangeDto(decimal Absolute, decimal? Percent);

public record PortfolioChangeDto(IReadOnlyDictionary<string, ChangeDto?> Markets);

public record RegistroChangeDto(RegistroPointDto Baseline, IReadOnlyDictionary<string, ChangeDto?> Markets);

public record PortfolioMarketDto(decimal? Value, ChangeDto? ProfitLoss, ChangeDto? Drawdown);

public record StatsSummaryDto(
    decimal? Invested,
    bool ProfitLossIsApproximation,
    int DistinctItems,
    long Units,
    int RegistroCount,
    RegistroPointDto? LastRegistro,
    IReadOnlyList<string> BestMarkets,
    IReadOnlyDictionary<string, PortfolioMarketDto> Markets,
    IReadOnlyDictionary<string, PortfolioChangeDto?> Changes);

public record EvolutionPointDto(RegistroPointDto Registro, IReadOnlyDictionary<string, decimal?> Values, decimal? Invested);

public record EvolutionDto(
    IReadOnlyList<EvolutionPointDto> Points,
    decimal? InvestedLine,
    bool IsApproximation);
