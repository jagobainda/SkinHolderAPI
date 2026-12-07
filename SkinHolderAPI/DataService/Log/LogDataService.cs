using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.Models.Logs;

namespace SkinHolderAPI.DataService.Log;

public interface ILogDataService
{
    public Task<bool> AddLogAsync(Logger logger);
    public Task<bool> DeleteOldLogsAsync(DateTime cutoffDate);
}

public class LogDataService(SkinHolderLogDbContext dbContext, ILogger<LogDataService> logger) : ILogDataService
{
    private readonly SkinHolderLogDbContext _dbContext = dbContext;
    private readonly ILogger<LogDataService> _logger = logger;

    public async Task<bool> AddLogAsync(Logger logger)
    {
        _dbContext.Loggers.Add(logger);
        await _dbContext.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteOldLogsAsync(DateTime cutoffDate)
    {
        try
        {
            var oldLogs = _dbContext.Loggers.Where(log => log.LogDateTime < cutoffDate);

            _dbContext.Loggers.RemoveRange(oldLogs);

            await _dbContext.SaveChangesAsync();

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en DeleteOldLogsAsync para cutoffDate={CutoffDate}", cutoffDate);
            return false;
        }
    }
}
