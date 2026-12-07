using MapsterMapper;
using SkinHolderAPI.Application.Shared;
using SkinHolderAPI.DataService.Registros;
using SkinHolderAPI.DTOs.Registros;
using SkinHolderAPI.Models;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.Registros;

public interface IRegistrosLogic
{
    public Task<List<RegistroDto>> GetRegistrosAsync(int userId, CancellationToken cancellationToken);
    public Task<RegistroDto?> GetLastRegistroAsync(int userId, CancellationToken cancellationToken);
    public Task<List<RegistroPrecioDto>?> GetPreciosAsync(int userId, long registroId, CancellationToken cancellationToken);
    public Task<(RegistroDto? Registro, ApiError? Error)> CreateRegistroAsync(int userId, CreateRegistroRequest request, CancellationToken cancellationToken);
    public Task<bool> DeleteRegistroAsync(int userId, long registroId, CancellationToken cancellationToken);
}

public class RegistrosLogic(IRegistrosDataService registrosDataService, IMapper mapper, IConfiguration config, ILogger<RegistrosLogic> logger) : BaseLogic(mapper, config, logger), IRegistrosLogic
{
    private const int MaxPrecios = 250;

    public async Task<List<RegistroDto>> GetRegistrosAsync(int userId, CancellationToken cancellationToken) =>
        _mapper.Map<List<RegistroDto>>(await registrosDataService.GetRegistrosAsync(userId, cancellationToken));

    public async Task<RegistroDto?> GetLastRegistroAsync(int userId, CancellationToken cancellationToken) =>
        await registrosDataService.GetLastRegistroAsync(userId, cancellationToken) is { } registro ? _mapper.Map<RegistroDto>(registro) : null;

    public async Task<List<RegistroPrecioDto>?> GetPreciosAsync(int userId, long registroId, CancellationToken cancellationToken) =>
        await registrosDataService.GetPreciosAsync(userId, registroId, cancellationToken) is { } precios ? _mapper.Map<List<RegistroPrecioDto>>(precios) : null;

    public async Task<(RegistroDto? Registro, ApiError? Error)> CreateRegistroAsync(int userId, CreateRegistroRequest request, CancellationToken cancellationToken)
    {
        if (Validate(request.Precios) is { } message) return (null, ApiErrors.RegistroPreciosInvalid(message));

        var registro = new Registro
        {
            Userid = userId,
            Fechahora = WholeSeconds(SpainTime.Now),
            Itemprecios = request.Precios.Select(precio => new Itemprecio
            {
                Itemid = precio.ItemId,
                Preciosteam = precio.PrecioSteam,
                Preciocsfloat = precio.PrecioCsFloat,
                Preciobuff = precio.PrecioBuff
            }).ToList()
        };

        if (!await registrosDataService.CreateRegistroAsync(registro, cancellationToken))
            return (null, ApiErrors.RegistroPreciosInvalid("Cada itemId debe ser una posición actual del usuario y cada total no puede superar 999.999.999.999,99."));

        return (_mapper.Map<RegistroDto>(registro), null);
    }

    public Task<bool> DeleteRegistroAsync(int userId, long registroId, CancellationToken cancellationToken) =>
        registrosDataService.DeleteRegistroAsync(userId, registroId, cancellationToken);

    private static string? Validate(List<RegistroPrecioRequest> precios)
    {
        if (precios.Count is < 1 or > MaxPrecios) return "La lista debe tener entre 1 y 250 precios.";
        if (precios.Any(precio => precio is null)) return "Cada elemento de la lista debe ser un precio.";
        if (precios.DistinctBy(precio => precio.ItemId).Count() != precios.Count) return "Cada itemId debe aparecer una sola vez.";
        if (!precios.All(precio => IsValidPrice(precio.PrecioSteam) && IsValidPrice(precio.PrecioCsFloat) && IsValidPrice(precio.PrecioBuff)))
            return "Cada precio debe ser null o estar entre 0,01 y 99.999.999,99.";

        return null;
    }

    private static bool IsValidPrice(decimal? price) => price is null or (>= 0.01m and <= Amount.Max);

    private static DateTime WholeSeconds(DateTime time) => time.AddTicks(-(time.Ticks % TimeSpan.TicksPerSecond));
}
