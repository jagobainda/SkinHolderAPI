namespace SkinHolderAPI.DTOs.Stats;

public record PageDto<T>(int Page, int PageSize, int TotalCount, IReadOnlyList<T> Items);

public record ItemMarketDto(
    decimal? Price,
    decimal? Value,
    ChangeDto? ProfitLoss,
    IReadOnlyDictionary<string, ChangeDto?> Changes,
    decimal? BreakEven);

public record HoldingDto(
    int ItemId,
    string Name,
    long Quantity,
    decimal? AveragePurchasePrice,
    decimal? Invested,
    IReadOnlyDictionary<string, ItemMarketDto> Markets);

public record ItemsDto(
    RegistroPointDto? Registro,
    IReadOnlyDictionary<string, RegistroPointDto?> Baselines,
    bool IsApproximation,
    PageDto<HoldingDto> Holdings);

public record PricedHoldingDto(decimal? Price, decimal? Value);

public record ItemSnapshotDto(RegistroPointDto Registro, IReadOnlyDictionary<string, PricedHoldingDto> Markets);

public record ItemHistoryDto(int ItemId, string? Name, long Quantity, bool IsApproximation, IReadOnlyList<ItemSnapshotDto> History);

public record MoverDto(int ItemId, string Name, long Quantity, ChangeDto Change);

public record MarketMoversDto(IReadOnlyList<MoverDto> RisersByPercent, IReadOnlyList<MoverDto> FallersByPercent);

public record MoversDto(RegistroPointDto? Registro, RegistroPointDto? Baseline, IReadOnlyDictionary<string, MarketMoversDto> Markets);

public record ItemCategoryDto(string Type, string? Wear, bool IsStatTrak, bool IsSouvenir, string? Weapon);

public record CompositionGroupDto(string Group, int Items, long Units, decimal? Value);

public record ParetoPointDto(int Items, decimal CumulativePercent);

public record ConcentrationDto(decimal? Top1Percent, decimal? Top5Percent, decimal? Top10Percent, decimal? Hhi, IReadOnlyList<ParetoPointDto> Pareto);

public record MarketCompositionDto(IReadOnlyDictionary<string, IReadOnlyList<CompositionGroupDto>> Groups, ConcentrationDto Concentration);

public record CompositionDto(RegistroPointDto? Registro, bool IsApproximation, IReadOnlyDictionary<string, MarketCompositionDto> Markets);
