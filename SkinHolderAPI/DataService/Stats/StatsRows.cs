namespace SkinHolderAPI.DataService.Stats;

public record MarketAmounts(decimal? Steam, decimal? CSFloat, decimal? Buff);

public record RegistroRow(long Id, DateTime Date, MarketAmounts Totals, decimal? Invested = null);

public record SessionActivityRow(string Client, string? Device, DateTime CreatedAt, DateTime LastUsedAt,
    DateTime ExpiresAt, DateTime? RevokedAt);

public record HoldingRow(int ItemId, string Name, int Quantity, decimal? AveragePrice)
{
    public decimal? Invested => Quantity * AveragePrice;
}

public record PriceRow(long Id, int ItemId, string Name, long RegistroId, DateTime Date, int Quantity, MarketAmounts Prices);

public record RegistroPage(int TotalCount, IReadOnlyList<RegistroRow> Rows, RegistroRow? Previous);
