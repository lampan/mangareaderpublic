using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MangaReaderAPI.Data.Repositories;

public class SystemConfigRepository(AppDbContext context) : ISystemConfigRepository
{
    public async Task<List<SystemConfig>> GetAllAsync()
    {
        return await context.SystemConfigs
            .AsNoTracking()
            .OrderBy(c => c.Category)
            .ThenBy(c => c.Key)
            .ToListAsync();
    }

    public async Task<List<SystemConfig>> GetByCategoryAsync(string category)
    {
        return await context.SystemConfigs
            .AsNoTracking()
            .Where(c => c.Category == category)
            .OrderBy(c => c.Key)
            .ToListAsync();
    }

    public async Task<SystemConfig?> GetByKeyAsync(string key)
    {
        return await context.SystemConfigs
            .FirstOrDefaultAsync(c => c.Key == key);
    }

    public async Task UpdateAsync(SystemConfig config)
    {
        config.UpdatedAt = DateTimeOffset.UtcNow;
        context.SystemConfigs.Update(config);
        await context.SaveChangesAsync();
    }

    public async Task BulkUpdateAsync(IEnumerable<SystemConfig> configs)
    {
        foreach (var config in configs)
        {
            config.UpdatedAt = DateTimeOffset.UtcNow;
            context.SystemConfigs.Update(config);
        }
        await context.SaveChangesAsync();
    }

    public async Task CreateAuditAsync(SystemConfigAudit audit)
    {
        context.SystemConfigAudits.Add(audit);
        await context.SaveChangesAsync();
    }

    public async Task<List<SystemConfigAudit>> GetAuditHistoryAsync(string key, int limit = 50)
    {
        return await context.SystemConfigAudits
            .AsNoTracking()
            .Where(a => a.Key == key)
            .OrderByDescending(a => a.ChangedAt)
            .Take(limit)
            .ToListAsync();
    }

    public async Task UpsertAsync(SystemConfig config)
    {
        var existing = await context.SystemConfigs
            .FirstOrDefaultAsync(c => c.Key == config.Key);

        if (existing == null)
        {
            context.SystemConfigs.Add(config);
        }
        else
        {
            existing.Description = config.Description;
            existing.ValidationRule = config.ValidationRule;
            existing.DefaultValue = config.DefaultValue;
            existing.DataType = config.DataType;
            existing.Category = config.Category;
            existing.RequiresRestart = config.RequiresRestart;
            existing.UpdatedAt = DateTimeOffset.UtcNow;
        }
        await context.SaveChangesAsync();
    }
}
