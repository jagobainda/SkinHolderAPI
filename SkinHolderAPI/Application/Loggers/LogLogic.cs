using SkinHolderAPI.DataService.Log;
using SkinHolderAPI.DTOs.Loggers;
using SkinHolderAPI.Models.Logs;

namespace SkinHolderAPI.Application.Loggers;

public interface ILogLogic
{
    public Task<bool> AddLogAsync(LoggerDto logger, int? userId);
    public Task<bool> DeleteOldLogsAsync(DateTime cutoffDate);
}

public class LogLogic(ILogDataService logDataService, ILogger<LogLogic> logger) : ILogLogic
{
    private readonly ILogDataService _logDataService = logDataService;
    private readonly ILogger<LogLogic> _logger = logger;

    public Task<bool> AddLogAsync(LoggerDto logger, int? userId) => _logDataService.AddLogAsync(new Logger
    {
        LogDescription = logger.LogDescription,
        LogDateTime = DateTime.Now,
        LogTypeId = (int)logger.LogTypeId,
        LogPlaceId = (int)logger.LogPlaceId,
        UserId = userId
    });

    public async Task<bool> DeleteOldLogsAsync(DateTime cutoffDate)
    {
        _logger.LogInformation("DeleteOldLogsAsync llamado con cutoffDate={CutoffDate}", cutoffDate);

        try
        {
            var result = await _logDataService.DeleteOldLogsAsync(cutoffDate);

            if (!result)
                _logger.LogWarning("DeleteOldLogsAsync: la operación devolvió false para cutoffDate={CutoffDate}", cutoffDate);
            else
                _logger.LogInformation("DeleteOldLogsAsync completado para cutoffDate={CutoffDate}", cutoffDate);

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en DeleteOldLogsAsync para cutoffDate={CutoffDate}", cutoffDate);
            return false;
        }
    }
}

public enum LogType
{
    Info = 1,
    Warning = 2,
    Error = 3
}

public enum LogPlace
{
    Desktop = 1,
    Android = 2,
    Api = 3
}
