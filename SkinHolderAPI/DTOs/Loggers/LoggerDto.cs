using SkinHolderAPI.Application.Loggers;
using System.ComponentModel.DataAnnotations;

namespace SkinHolderAPI.DTOs.Loggers;

public class LoggerDto
{
    [Required, StringLength(500)]
    public string LogDescription { get; set; } = string.Empty;

    [EnumDataType(typeof(LogType))]
    public LogType LogTypeId { get; set; }

    [EnumDataType(typeof(LogPlace))]
    public LogPlace LogPlaceId { get; set; }
}
