using Microsoft.EntityFrameworkCore;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.Models;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.DataService.Registros;

public interface IRegistrosDataService
{
    public Task<List<Registro>> GetRegistrosAsync(int userId, CancellationToken cancellationToken);
    public Task<Registro?> GetLastRegistroAsync(int userId, CancellationToken cancellationToken);
    public Task<List<Itemprecio>?> GetPreciosAsync(int userId, long registroId, CancellationToken cancellationToken);
    public Task<bool> CreateRegistroAsync(Registro registro, CancellationToken cancellationToken);
    public Task<bool> DeleteRegistroAsync(int userId, long registroId, CancellationToken cancellationToken);
}

public class RegistrosDataService(SkinHolderDbContext context) : IRegistrosDataService
{
    private const decimal MaxTotal = 999_999_999_999.99m;

    public Task<List<Registro>> GetRegistrosAsync(int userId, CancellationToken cancellationToken) =>
        NewestFirst(userId).ToListAsync(cancellationToken);

    public Task<Registro?> GetLastRegistroAsync(int userId, CancellationToken cancellationToken) =>
        NewestFirst(userId).FirstOrDefaultAsync(cancellationToken);

    public async Task<List<Itemprecio>?> GetPreciosAsync(int userId, long registroId, CancellationToken cancellationToken) =>
        await Owned(userId, registroId).AnyAsync(cancellationToken)
            ? await context.Itemprecios.AsNoTracking()
                .Include(precio => precio.Item)
                .Where(precio => precio.Registroid == registroId && precio.Registro.Userid == userId)
                .OrderBy(precio => precio.Item.Markethashname)
                .ToListAsync(cancellationToken)
            : null;

    public async Task<bool> CreateRegistroAsync(Registro registro, CancellationToken cancellationToken)
    {
        var itemIds = registro.Itemprecios.Select(precio => precio.Itemid).ToList();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var positions = await context.Useritems.AsNoTracking()
            .Where(userItem => userItem.Userid == registro.Userid && itemIds.Contains(userItem.Itemid))
            .ToDictionaryAsync(userItem => userItem.Itemid, cancellationToken);

        if (positions.Count != itemIds.Count) return false;

        foreach (var precio in registro.Itemprecios)
        {
            precio.Cantidad = positions[precio.Itemid].Cantidad;
            precio.Preciomediocompra = positions[precio.Itemid].Preciomediocompra;
        }

        registro.Totalsteam = Total(registro.Itemprecios, precio => precio.Preciosteam);
        registro.Totalcsfloat = Total(registro.Itemprecios, precio => precio.Preciocsfloat);
        registro.Totalbuff = Total(registro.Itemprecios, precio => precio.Preciobuff);

        if (registro.Totalsteam > MaxTotal || registro.Totalcsfloat > MaxTotal || registro.Totalbuff > MaxTotal) return false;

        context.Registros.Add(registro);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteRegistroAsync(int userId, long registroId, CancellationToken cancellationToken) =>
        await Owned(userId, registroId).ExecuteDeleteAsync(cancellationToken) > 0;

    private IQueryable<Registro> Owned(int userId) => context.Registros.Where(registro => registro.Userid == userId);

    private IQueryable<Registro> Owned(int userId, long registroId) => Owned(userId).Where(registro => registro.Registroid == registroId);

    private IQueryable<Registro> NewestFirst(int userId) =>
        Owned(userId).AsNoTracking().OrderByDescending(registro => registro.Fechahora).ThenByDescending(registro => registro.Registroid);

    private static decimal? Total(ICollection<Itemprecio> precios, Func<Itemprecio, decimal?> price) =>
        precios.Any(precio => price(precio) is not null) ? precios.Sum(precio => Amount.Round(price(precio) * precio.Cantidad)) : null;
}
