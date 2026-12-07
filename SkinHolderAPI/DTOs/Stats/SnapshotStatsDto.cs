namespace SkinHolderAPI.DTOs.Stats;

public record RegistroStatsDto(RegistroPointDto Registro, IReadOnlyDictionary<string, decimal?> Totals, RegistroChangeDto? Previous);

public record RegistroStatsItemDto(int ItemId, string Name, long Quantity, IReadOnlyDictionary<string, PricedHoldingDto> Markets);

public record RegistroDetailDto(RegistroPointDto Registro, IReadOnlyDictionary<string, decimal?> Totals, bool IsApproximation, IReadOnlyList<RegistroStatsItemDto> Items);

public record AttributionImpactDto(decimal Value, decimal? SharePercent);

public record AttributionItemDto(int ItemId, string Name, long Quantity, string Status, IReadOnlyDictionary<string, AttributionImpactDto?> Markets);

public record AttributionMarketDto(ChangeDto? TotalChange, decimal EstimatedContributions, decimal? Residual);

public record AttributionDto(
    RegistroPointDto? Baseline,
    bool IsApproximation,
    IReadOnlyList<AttributionItemDto> Items,
    IReadOnlyDictionary<string, AttributionMarketDto> Markets);

public record ActivityBucketDto(DateTimeOffset Start, int Count);

public record ActivityGapDto(RegistroPointDto From, RegistroPointDto To, decimal Hours);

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
    SessionActivityDto Sessions);
