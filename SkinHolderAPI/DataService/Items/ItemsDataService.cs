using Microsoft.EntityFrameworkCore;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.DTOs.Items;
using SkinHolderAPI.Models;

namespace SkinHolderAPI.DataService.Items;

public sealed record CatalogSyncResult(int Inserted, int AlreadyExisting);

public interface IItemsDataService
{
    public Task<List<ItemDto>> GetItemsAsync(CancellationToken cancellationToken = default);
    public Task<CatalogSyncResult> InsertMissingItemsAsync(IReadOnlyCollection<string> marketHashNames, CancellationToken cancellationToken = default);
}

public class ItemsDataService(SkinHolderDbContext context) : IItemsDataService
{
    private const int InsertBatchSize = 500;

    public Task<List<ItemDto>> GetItemsAsync(CancellationToken cancellationToken = default) =>
        context.Items
            .AsNoTracking()
            .OrderBy(item => item.Markethashname)
            .Select(item => new ItemDto
            {
                ItemId = item.Itemid,
                MarketHashName = item.Markethashname
            })
            .ToListAsync(cancellationToken);

    public async Task<CatalogSyncResult> InsertMissingItemsAsync(IReadOnlyCollection<string> marketHashNames, CancellationToken cancellationToken = default)
    {
        var candidates = new HashSet<string>(marketHashNames, StringComparer.Ordinal);
        if (candidates.Count == 0)
            return new CatalogSyncResult(0, 0);

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var existingNames = await context.Items
            .AsNoTracking()
            .Select(item => item.Markethashname)
            .ToListAsync(cancellationToken);
        var existing = new HashSet<string>(existingNames, StringComparer.Ordinal);

        var missing = new List<string>();
        var alreadyExisting = 0;
        foreach (var name in candidates)
            if (existing.Contains(name))
                alreadyExisting++;
            else
                missing.Add(name);

        if (missing.Count > 0)
        {
            var previousAutoDetect = context.ChangeTracker.AutoDetectChangesEnabled;
            context.ChangeTracker.AutoDetectChangesEnabled = false;
            try
            {
                foreach (var batch in missing.Chunk(InsertBatchSize))
                {
                    context.Items.AddRange(batch.Select(name => new Item { Markethashname = name }));
                    await context.SaveChangesAsync(cancellationToken);
                    context.ChangeTracker.Clear();
                }
            }
            finally
            {
                context.ChangeTracker.AutoDetectChangesEnabled = previousAutoDetect;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return new CatalogSyncResult(missing.Count, alreadyExisting);
    }
}
