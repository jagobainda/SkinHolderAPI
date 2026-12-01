namespace SkinHolderAPI.DTOs.Stats;

public record RegistroStatsDto(RegistroPointDto Registro, IReadOnlyDictionary<string, decimal?> Totals, PortfolioChangeDto? Previous);

public record RegistroStatsItemDto(int ItemId, string Name, long Quantity, IReadOnlyDictionary<string, PricedHoldingDto> Markets);

public record RegistroDetailDto(RegistroPointDto Registro, IReadOnlyDictionary<string, decimal?> Totals, bool IsApproximation, IReadOnlyList<RegistroStatsItemDto> Items);

public record AttributionImpactDto(decimal Value, decimal? SharePercent)
{
    /// <summary>Price difference between the two snapshots times current quantity. This contribution is approximate.</summary>
    public decimal Value { get; init; } = Value;

    /// <summary>Contribution as a share of the actual total change, in percentage points. Null when the actual change is unavailable or zero.</summary>
    public decimal? SharePercent { get; init; } = SharePercent;
}

public record AttributionItemDto(int ItemId, string Name, long Quantity, string Status, IReadOnlyDictionary<string, AttributionImpactDto?> Markets);

public record AttributionMarketDto(ChangeDto? TotalChange, decimal EstimatedContributions, decimal? Residual)
{
    /// <summary>Sum of approximate item contributions using current quantities and prices available in both snapshots.</summary>
    public decimal EstimatedContributions { get; init; } = EstimatedContributions;

    /// <summary>Actual snapshot change minus the estimated contributions with prices in both snapshots.</summary>
    public decimal? Residual { get; init; } = Residual;
}

public record AttributionDto(
    RegistroPointDto Registro,
    RegistroPointDto? Baseline,
    bool IsApproximation,
    IReadOnlyList<AttributionItemDto> Items,
    IReadOnlyDictionary<string, AttributionMarketDto> Markets);

public record MarketPairDto(string Market, string ReferenceMarket, decimal? Spread, decimal? Ratio)
{
    /// <summary>Market value minus reference market value, in the same currency as the stored totals.</summary>
    public decimal? Spread { get; init; } = Spread;

    /// <summary>Market value divided by reference market value, as a multiplier.</summary>
    public decimal? Ratio { get; init; } = Ratio;
}

public record MarketComparisonPointDto(RegistroPointDto Registro, IReadOnlyList<MarketPairDto> Comparisons);

public record ItemSpreadDto(int ItemId, string Name, decimal Spread, IReadOnlyDictionary<string, decimal?> Prices);

public record MarketSaleFeeDto(decimal BasePercent, decimal? GamePercent, decimal? MinimumFee, string Basis)
{
    /// <summary>Base fee rate in percentage points.</summary>
    public decimal BasePercent { get; init; } = BasePercent;

    /// <summary>Additional game fee rate in percentage points.</summary>
    public decimal? GamePercent { get; init; } = GamePercent;

    /// <summary>Minimum base fee per sold unit, in the same currency as the stored price.</summary>
    public decimal? MinimumFee { get; init; } = MinimumFee;
}

public record LiquidationDto(decimal? GrossPricedValue, decimal? NetValue, MarketSaleFeeDto? SaleFee, long PricedUnits, long HoldingUnits, string? UnavailableReason)
{
    /// <summary>Estimated gross value of current units with a price in the selected snapshot.</summary>
    public decimal? GrossPricedValue { get; init; } = GrossPricedValue;

    /// <summary>Estimated seller proceeds on priced current units after sale fees. Null when fees or unit prices are unavailable.</summary>
    public decimal? NetValue { get; init; } = NetValue;
}

public record MarketsDto(
    RegistroPointDto? Registro,
    IReadOnlyList<MarketComparisonPointDto> History,
    IReadOnlyDictionary<string, int> Winners,
    int ComparableItems,
    int TiedItems,
    IReadOnlyList<ItemSpreadDto> TopSpreads,
    bool IsLiquidationApproximation,
    IReadOnlyDictionary<string, LiquidationDto> Liquidation);

public record ActivityBucketDto(DateTimeOffset Start, int Count)
{
    /// <summary>Start of the day or month at midnight in Europe/Madrid.</summary>
    public DateTimeOffset Start { get; init; } = Start;
}

public record ActivityGapDto(RegistroPointDto From, RegistroPointDto To, decimal Hours)
{
    /// <summary>Elapsed time between snapshots in hours.</summary>
    public decimal Hours { get; init; } = Hours;
}

public record SessionActivityDto(
    IReadOnlyList<SessionActivityGroupDto> ByClientAndDevice,
    IReadOnlyList<SessionActivityGroupDto> ByClient,
    IReadOnlyList<ActivityBucketDto> Months);

public record SessionActivityGroupDto(string ClientType, string? Device, int Count, DateTimeOffset FirstLoginAt,
    DateTimeOffset LastLoginAt, DateTimeOffset LastUsedAt, int ActiveCount);

public record ActivityDto(
    IReadOnlyList<ActivityBucketDto> Months,
    IReadOnlyList<ActivityBucketDto> Days,
    decimal? AverageIntervalHours,
    ActivityGapDto? LongestGap,
    SessionActivityDto Sessions)
{
    /// <summary>Mean elapsed time in hours between consecutive snapshots. Null with fewer than two snapshots.</summary>
    public decimal? AverageIntervalHours { get; init; } = AverageIntervalHours;
}
