using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Services.Interfaces;

public interface ISystemConfigService
{
    T GetValue<T>(string key, T defaultValue);
    Task SetValueAsync(string key, string value, string userId, string? reason = null);
    Task<(int Updated, List<string> Errors)> BatchUpdateAsync(List<UpdateSystemConfigRequest> updates, string userId, string? reason = null);
    Task RefreshCacheAsync();
    Task<IEnumerable<SystemConfigDto>> GetAllConfigsAsync();
    Task<IEnumerable<SystemConfigDto>> GetConfigsByCategoryAsync(string category);
    Task<IEnumerable<SystemConfigAuditDto>> GetAuditHistoryAsync(string key);
    (bool IsValid, string? Error) ValidateValue(string key, string value, string dataType, string? validationRule);
    Task ResetToDefaultAsync(string key, string userId);
}
