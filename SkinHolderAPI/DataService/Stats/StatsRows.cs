namespace SkinHolderAPI.DataService.Stats;

public record MarketAmounts(decimal Steam, decimal GamerPay, decimal CSFloat);

public record RegistroRow(long Id, DateTime Date, MarketAmounts Totals);

public record SessionActivityRow(string Client, string? Device, DateTime CreatedAt, DateTime LastUsedAt,
    DateTime ExpiresAt, DateTime? RevokedAt);

public record HoldingRow(int ItemId, string Name, int Quantity, decimal AveragePrice);

public record HoldingsTotals(int DistinctItems, long Units, decimal Invested);

public record PriceRow(long Id, int ItemId, string Name, long RegistroId, DateTime Date, MarketAmounts Prices);

public record PriceExtremesRow(
    int ItemId, string Market, decimal MaximumPrice, long MaximumRegistroId, DateTime MaximumDate,
    decimal MinimumPrice, long MinimumRegistroId, DateTime MinimumDate);

public record RegistroPage(int TotalCount, IReadOnlyList<RegistroRow> Rows, RegistroRow? Previous);
