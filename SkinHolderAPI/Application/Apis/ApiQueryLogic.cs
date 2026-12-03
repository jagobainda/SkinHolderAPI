using MapsterMapper;
using SkinHolderAPI.Application.Shared;
using SkinHolderAPI.DataService.Apis;
using SkinHolderAPI.DTOs.ApiQuery;

namespace SkinHolderAPI.Application.Apis;

public interface IApiQueryLogic
{
    public Task<List<CSFloatItemDto>> GetCSFloatItemPricesAsync(List<string> marketHashNames);
}

public class ApiQueryLogic(IApiQueryDataService apiQueryDataService, IMapper mapper, IConfiguration config, ILogger<ApiQueryLogic> logger) : BaseLogic(mapper, config, logger), IApiQueryLogic
{
    private readonly IApiQueryDataService _apiQueryDataService = apiQueryDataService;

    public async Task<List<CSFloatItemDto>> GetCSFloatItemPricesAsync(List<string> marketHashNames)
    {
        _logger.LogInformation("GetCSFloatItemPricesAsync llamado con {Count} items", marketHashNames.Count);

        try
        {
            var apiKeys = _config.GetSection("CSFloatKey").Get<string[]>() ?? [];

            if (apiKeys.Length == 0)
                _logger.LogWarning("No se encontraron API keys de CSFloat en la configuración");

            var result = await _apiQueryDataService.GetCSFloatItemPricesAsync(marketHashNames, apiKeys);

            if (result.Count == 0)
                _logger.LogWarning("GetCSFloatItemPricesAsync no devolvió resultados para {Count} items solicitados", marketHashNames.Count);
            else
                _logger.LogInformation("GetCSFloatItemPricesAsync completado: {ResultCount}/{RequestedCount} items encontrados", result.Count, marketHashNames.Count);

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en GetCSFloatItemPricesAsync con {Count} items", marketHashNames.Count);
            throw;
        }
    }
}
