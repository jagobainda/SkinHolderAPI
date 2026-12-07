using Microsoft.EntityFrameworkCore;
using Npgsql;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.Models;

namespace SkinHolderAPI.DataService.UserItems;

public interface IUserItemsDataService
{
    public Task<List<Useritem>> GetUserItemsAsync(int userId, CancellationToken cancellationToken);
    public Task<Useritem?> GetUserItemAsync(int userId, long userItemId, CancellationToken cancellationToken);
    public Task<bool> ItemExistsAsync(int itemId, CancellationToken cancellationToken);
    public Task<bool> CreateUserItemAsync(Useritem userItem, CancellationToken cancellationToken);
    public Task UpdateUserItemAsync(int userId, long userItemId, int cantidad, decimal? precioMedioCompra, CancellationToken cancellationToken);
    public Task<bool> DeleteUserItemAsync(int userId, long userItemId, CancellationToken cancellationToken);
}

public class UserItemsDataService(SkinHolderDbContext context) : IUserItemsDataService
{
    public Task<List<Useritem>> GetUserItemsAsync(int userId, CancellationToken cancellationToken) =>
        WithItem(Owned(userId)).OrderBy(userItem => userItem.Item.Markethashname).ToListAsync(cancellationToken);

    public Task<Useritem?> GetUserItemAsync(int userId, long userItemId, CancellationToken cancellationToken) =>
        WithItem(Owned(userId, userItemId)).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> ItemExistsAsync(int itemId, CancellationToken cancellationToken) =>
        context.Items.AnyAsync(item => item.Itemid == itemId, cancellationToken);

    public async Task<bool> CreateUserItemAsync(Useritem userItem, CancellationToken cancellationToken)
    {
        if (await Owned(userItem.Userid).AnyAsync(existing => existing.Itemid == userItem.Itemid, cancellationToken)) return false;

        context.Useritems.Add(userItem);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_useritems_userid_itemid" })
        {
            return false;
        }
    }

    public Task UpdateUserItemAsync(int userId, long userItemId, int cantidad, decimal? precioMedioCompra, CancellationToken cancellationToken) =>
        Owned(userId, userItemId).ExecuteUpdateAsync(setters => setters
            .SetProperty(userItem => userItem.Cantidad, cantidad)
            .SetProperty(userItem => userItem.Preciomediocompra, precioMedioCompra), cancellationToken);

    public async Task<bool> DeleteUserItemAsync(int userId, long userItemId, CancellationToken cancellationToken) =>
        await Owned(userId, userItemId).ExecuteDeleteAsync(cancellationToken) > 0;

    private IQueryable<Useritem> Owned(int userId) => context.Useritems.Where(userItem => userItem.Userid == userId);

    private IQueryable<Useritem> Owned(int userId, long userItemId) => Owned(userId).Where(userItem => userItem.Useritemid == userItemId);

    private static IQueryable<Useritem> WithItem(IQueryable<Useritem> userItems) => userItems.AsNoTracking().Include(userItem => userItem.Item);
}
