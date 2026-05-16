using MangaReaderAPI.Data.Models;

namespace MangaReaderAPI.Data.Repositories;

public interface ISystemConfigRepository
{
    Task<List<SystemConfig>> GetAllAsync();
    Task<List<SystemConfig>> GetByCategoryAsync(string category);
    Task<SystemConfig?> GetByKeyAsync(string key);
    Task UpdateAsync(SystemConfig config);
    Task BulkUpdateAsync(IEnumerable<SystemConfig> configs);
    Task CreateAuditAsync(SystemConfigAudit audit);
    Task<List<SystemConfigAudit>> GetAuditHistoryAsync(string key, int limit = 50);
    Task UpsertAsync(SystemConfig config);
}
