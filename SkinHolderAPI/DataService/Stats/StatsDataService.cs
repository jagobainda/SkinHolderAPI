using Microsoft.EntityFrameworkCore;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.Models;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.DataService.Stats;

public interface IStatsDataService
{
    public Task<List<RegistroRow>> GetRegistrosAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken);
    public Task<List<RegistroRow>> GetEvolutionRowsAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken);
    public Task<List<SessionActivityRow>> GetSessionActivityAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken);
    public Task<RegistroRow?> GetLatestRegistroAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken);
    public Task<RegistroRow?> GetLatestAtOrBeforeAsync(int userId, (DateOnly? From, DateOnly? To) bounds, DateTime cutoff, CancellationToken cancellationToken);
    public Task<DateTime?> GetFirstRegistroDateAsync(int userId, CancellationToken cancellationToken);
    public Task<RegistroRow?> GetRegistroAsync(int userId, long registroId, CancellationToken cancellationToken);
    public Task<RegistroRow?> GetPreviousRegistroAsync(int userId, RegistroRow registro, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken);
    public Task<RegistroPage> GetRegistrosPageAsync(int userId, (DateOnly? From, DateOnly? To) bounds, int page, int pageSize, CancellationToken cancellationToken);
    public Task<List<HoldingRow>> GetHoldingsAsync(int userId, int? itemId, CancellationToken cancellationToken);
    public Task<decimal?> GetCurrentInvestedAsync(int userId, CancellationToken cancellationToken);
    public Task<List<PriceRow>> GetPricesAsync(int userId, (DateOnly? From, DateOnly? To) bounds, long[]? registroIds, int[]? itemIds, CancellationToken cancellationToken);
}

public class StatsDataService(SkinHolderDbContext context) : IStatsDataService
{
    public Task<List<RegistroRow>> GetRegistrosAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken) =>
        Project(Registros(userId, bounds).OrderBy(row => row.Fechahora).ThenBy(row => row.Registroid)).ToListAsync(cancellationToken);

    public Task<List<RegistroRow>> GetEvolutionRowsAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken) =>
        Project(Registros(userId, bounds).OrderBy(row => row.Fechahora).ThenBy(row => row.Registroid), includeInvested: true)
            .ToListAsync(cancellationToken);

    public Task<List<SessionActivityRow>> GetSessionActivityAsync(int userId, (DateOnly? From, DateOnly? To) bounds,
        CancellationToken cancellationToken)
    {
        var query = context.Sessions.AsNoTracking().Where(session => session.Userid == userId);
        if (bounds.From is { } from)
        {
            var start = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), SpainTime.Zone);
            query = query.Where(session => session.Createdat >= start);
        }

        if (ExclusiveEnd(bounds.To) is { } exclusiveEnd)
        {
            var end = TimeZoneInfo.ConvertTimeToUtc(exclusiveEnd, SpainTime.Zone);
            query = query.Where(session => session.Createdat < end);
        }

        return query.Select(session => new SessionActivityRow(session.Client, session.Devicename, session.Createdat,
            session.Lastusedat, session.Expiresat, session.Revokedat)).ToListAsync(cancellationToken);
    }

    public Task<RegistroRow?> GetLatestRegistroAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken) =>
        Project(NewestFirst(Registros(userId, bounds))).FirstOrDefaultAsync(cancellationToken);

    public Task<RegistroRow?> GetLatestAtOrBeforeAsync(int userId, (DateOnly? From, DateOnly? To) bounds, DateTime cutoff, CancellationToken cancellationToken) =>
        Project(NewestFirst(Registros(userId, bounds).Where(row => row.Fechahora <= cutoff))).FirstOrDefaultAsync(cancellationToken);

    public Task<DateTime?> GetFirstRegistroDateAsync(int userId, CancellationToken cancellationToken) =>
        Registros(userId, default).OrderBy(row => row.Fechahora).Select(row => (DateTime?)row.Fechahora).FirstOrDefaultAsync(cancellationToken);

    public Task<RegistroRow?> GetRegistroAsync(int userId, long registroId, CancellationToken cancellationToken) =>
        Project(Registros(userId, default).Where(row => row.Registroid == registroId)).FirstOrDefaultAsync(cancellationToken);

    public Task<RegistroRow?> GetPreviousRegistroAsync(int userId, RegistroRow registro, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken) =>
        Project(NewestFirst(Registros(userId, bounds).Where(row =>
            row.Fechahora < registro.Date || (row.Fechahora == registro.Date && row.Registroid < registro.Id))))
        .FirstOrDefaultAsync(cancellationToken);

    public async Task<RegistroPage> GetRegistrosPageAsync(int userId, (DateOnly? From, DateOnly? To) bounds, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = Registros(userId, bounds);
        var count = await query.CountAsync(cancellationToken);
        var skip = (long)(page - 1) * pageSize;
        if (skip >= count) return new RegistroPage(count, [], null);

        var rows = await Project(NewestFirst(query).Skip((int)skip).Take(pageSize + 1)).ToListAsync(cancellationToken);
        if (rows.Count > pageSize)
        {
            var previous = rows[pageSize];
            rows.RemoveAt(pageSize);
            return new RegistroPage(count, rows, previous);
        }

        return new RegistroPage(count, rows, rows.Count == 0 ? null : await GetPreviousRegistroAsync(userId, rows[^1], default, cancellationToken));
    }

    public Task<List<HoldingRow>> GetHoldingsAsync(int userId, int? itemId, CancellationToken cancellationToken)
    {
        var holdings = Holdings(userId);
        if (itemId.HasValue)
            holdings = holdings.Where(row => row.Itemid == itemId.Value);

        return holdings.Select(row => new HoldingRow(row.Itemid, row.Item.Markethashname, row.Cantidad, row.Preciomediocompra)).ToListAsync(cancellationToken);
    }

    public Task<decimal?> GetCurrentInvestedAsync(int userId, CancellationToken cancellationToken) =>
        Holdings(userId).Where(row => row.Preciomediocompra != null).GroupBy(row => row.Userid)
            .Select(group => group.Sum(row => row.Cantidad * row.Preciomediocompra)).FirstOrDefaultAsync(cancellationToken);

    public Task<List<PriceRow>> GetPricesAsync(int userId, (DateOnly? From, DateOnly? To) bounds, long[]? registroIds, int[]? itemIds, CancellationToken cancellationToken)
    {
        if (registroIds is { Length: 0 } || itemIds is { Length: 0 }) return Task.FromResult<List<PriceRow>>([]);

        var query = context.Itemprecios.AsNoTracking().Where(row => row.Registro.Userid == userId);
        if (bounds.From is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue);
            query = query.Where(row => row.Registro.Fechahora >= start);
        }

        if (ExclusiveEnd(bounds.To) is { } end)
        {
            query = query.Where(row => row.Registro.Fechahora < end);
        }

        if (registroIds != null)
            query = query.Where(row => registroIds.Contains(row.Registroid));
        if (itemIds != null)
            query = query.Where(row => itemIds.Contains(row.Itemid));

        return query.Select(row => new PriceRow(row.Itemprecioid, row.Itemid, row.Item.Markethashname, row.Registroid, row.Registro.Fechahora,
            row.Cantidad, new MarketAmounts(row.Preciosteam, row.Preciocsfloat, row.Preciobuff))).ToListAsync(cancellationToken);
    }

    private IQueryable<Useritem> Holdings(int userId) => context.Useritems.AsNoTracking().Where(row => row.Userid == userId);

    private IQueryable<Registro> Registros(int userId, (DateOnly? From, DateOnly? To) bounds)
    {
        var query = context.Registros.AsNoTracking().Where(row => row.Userid == userId);
        if (bounds.From is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue);
            query = query.Where(row => row.Fechahora >= start);
        }

        if (ExclusiveEnd(bounds.To) is { } end)
        {
            query = query.Where(row => row.Fechahora < end);
        }

        return query;
    }

    private static DateTime? ExclusiveEnd(DateOnly? to) =>
        to is { } date && date < DateOnly.MaxValue ? date.AddDays(1).ToDateTime(TimeOnly.MinValue) : null;

    private static IOrderedQueryable<Registro> NewestFirst(IQueryable<Registro> query) =>
        query.OrderByDescending(row => row.Fechahora).ThenByDescending(row => row.Registroid);

    private static IQueryable<RegistroRow> Project(IQueryable<Registro> query, bool includeInvested = false) =>
        query.Select(row => new RegistroRow(row.Registroid, row.Fechahora, new MarketAmounts(row.Totalsteam, row.Totalcsfloat, row.Totalbuff),
            includeInvested && row.Itemprecios.Any(price => price.Preciomediocompra != null)
                ? row.Itemprecios.Sum(price => price.Cantidad * price.Preciomediocompra)
                : null));
}
