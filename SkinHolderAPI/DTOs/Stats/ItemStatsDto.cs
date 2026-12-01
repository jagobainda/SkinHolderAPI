namespace SkinHolderAPI.DTOs.Stats;

public record PageDto<T>(int Page, int PageSize, int TotalCount, IReadOnlyList<T> Items);

public record ItemMarketDto(
    decimal? Price,
    decimal? Value,
    ChangeDto? ProfitLoss,
    decimal? WeightPercent,
    IReadOnlyDictionary<string, ChangeDto?> Changes,
    PriceExtremeDto? MaximumPrice,
    PriceExtremeDto? MinimumPrice,
    decimal? BreakEven)
{
    /// <summary>Price at the latest selected snapshot times current quantity. This value is approximate.</summary>
    public decimal? Value { get; init; } = Value;

    /// <summary>Compares the estimated snapshot value with the current cost basis.</summary>
    public ChangeDto? ProfitLoss { get; init; } = ProfitLoss;

    /// <summary>Share of the total estimated value of priced current holdings, in percentage points.</summary>
    public decimal? WeightPercent { get; init; } = WeightPercent;

    /// <summary>Estimated change in holding value using current quantity at both dates, with the percentage change in unit price.</summary>
    public IReadOnlyDictionary<string, ChangeDto?> Changes { get; init; } = Changes;

    /// <summary>Estimated gross unit sale price needed to recover the current average purchase price after sale fees.</summary>
    public decimal? BreakEven { get; init; } = BreakEven;
}

public record HoldingDto(
    int ItemId,
    string Name,
    long Quantity,
    decimal AveragePurchasePrice,
    decimal Invested,
    IReadOnlyDictionary<string, ItemMarketDto> Markets);

public record PositionGroupDto(int Count, decimal Value, decimal ProfitLoss)
{
    /// <summary>Estimated snapshot value using current holdings. Currency matches the stored prices.</summary>
    public decimal Value { get; init; } = Value;
}

public record PositionsDto(PositionGroupDto Profit, PositionGroupDto Loss, PositionGroupDto BreakEven, int UnpricedCount);

public record ItemsDto(
    RegistroPointDto? Registro,
    IReadOnlyDictionary<string, RegistroPointDto?> Baselines,
    bool IsApproximation,
    PageDto<HoldingDto> Holdings,
    IReadOnlyDictionary<string, PositionsDto> Positions);

public record PricedHoldingDto(decimal? Price, decimal? Value)
{
    /// <summary>Historical unit price times current quantity. This value is approximate.</summary>
    public decimal? Value { get; init; } = Value;
}

public record ItemSnapshotDto(RegistroPointDto Registro, IReadOnlyDictionary<string, PricedHoldingDto> Markets);

public record ItemHistoryDto(int ItemId, string? Name, long Quantity, bool IsApproximation, IReadOnlyList<ItemSnapshotDto> History);

public record MoverDto(int ItemId, string Name, long Quantity, ChangeDto Change)
{
    /// <summary>Absolute change in estimated value using current quantity, with the percentage change in unit price.</summary>
    public ChangeDto Change { get; init; } = Change;
}

public record MarketMoversDto(
    IReadOnlyList<MoverDto> RisersByPercent,
    IReadOnlyList<MoverDto> FallersByPercent,
    IReadOnlyList<MoverDto> RisersByValue,
    IReadOnlyList<MoverDto> FallersByValue);

public record MoversDto(
    string Period,
    RegistroPointDto? Registro,
    RegistroPointDto? Baseline,
    bool IsApproximation,
    IReadOnlyDictionary<string, MarketMoversDto> Markets);

public record ItemCategoryDto(string Type, string? Wear, bool IsStatTrak, bool IsSouvenir, string? Weapon);

public record CompositionGroupDto(string Group, int Items, long Units, decimal? Value)
{
    /// <summary>Estimated value based on the latest selected snapshot and current quantities. Null when no item in the group has a price.</summary>
    public decimal? Value { get; init; } = Value;
}

public record ParetoPointDto(int Items, decimal CumulativePercent)
{
    /// <summary>Share of priced holding value represented by the leading items, in percentage points.</summary>
    public decimal CumulativePercent { get; init; } = CumulativePercent;
}

public record ConcentrationDto(decimal? Top1Percent, decimal? Top5Percent, decimal? Top10Percent, decimal? Hhi, IReadOnlyList<ParetoPointDto> Pareto)
{
    /// <summary>Share of priced holding value in the largest estimated position, in percentage points.</summary>
    public decimal? Top1Percent { get; init; } = Top1Percent;

    /// <summary>Share of priced holding value in up to five largest estimated positions, in percentage points.</summary>
    public decimal? Top5Percent { get; init; } = Top5Percent;

    /// <summary>Share of priced holding value in up to ten largest estimated positions, in percentage points.</summary>
    public decimal? Top10Percent { get; init; } = Top10Percent;

    /// <summary>Sum of squared value shares of priced holdings on a zero-to-one scale.</summary>
    public decimal? Hhi { get; init; } = Hhi;
}

public record MarketCompositionDto(IReadOnlyDictionary<string, IReadOnlyList<CompositionGroupDto>> Groups, ConcentrationDto Concentration);

public record CompositionDto(RegistroPointDto? Registro, bool IsApproximation, IReadOnlyDictionary<string, MarketCompositionDto> Markets);
