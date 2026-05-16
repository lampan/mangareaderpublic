using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Repositories;
using MangaReaderAPI.Services.Interfaces;

namespace MangaReaderAPI.Services;

public class SystemConfigSeederService(IServiceScopeFactory scopeFactory, ILogger<SystemConfigSeederService> logger) : IHostedService
{
    private static readonly List<SystemConfig> DefaultConfigs =
    [
        // Cache
        new() { Key = "Cache.DefaultTTLMinutes", Category = "Cache", Value = "5", DataType = "Int", DefaultValue = "5", Description = "Default cache TTL in minutes", ValidationRule = """{"min":1,"max":1440}""" },
        new() { Key = "Cache.LongTTLMinutes", Category = "Cache", Value = "60", DataType = "Int", DefaultValue = "60", Description = "Long cache TTL in minutes (used for stable data)", ValidationRule = """{"min":1,"max":1440}""" },
        new() { Key = "Cache.ShortTTLMinutes", Category = "Cache", Value = "1", DataType = "Int", DefaultValue = "1", Description = "Short cache TTL in minutes (used for frequently changing data)", ValidationRule = """{"min":1,"max":60}""" },
        new() { Key = "Cache.SlidingExpirationMinutes", Category = "Cache", Value = "30", DataType = "Int", DefaultValue = "30", Description = "Default sliding expiration for binary cache entries (pages)", ValidationRule = """{"min":1,"max":1440}""" },
        new() { Key = "Cache.PruneMaxItems", Category = "Cache", Value = "1000", DataType = "Int", DefaultValue = "1000", Description = "Maximum number of cache items before pruning", ValidationRule = """{"min":100,"max":50000}""" },

        // FileProcessing
        new() { Key = "FileProcessing.ThumbnailMaxDimension", Category = "FileProcessing", Value = "600", DataType = "Int", DefaultValue = "600", Description = "Maximum pixel dimension for generated thumbnails", ValidationRule = """{"min":100,"max":2000}""" },
        new() { Key = "FileProcessing.ScanBatchSize", Category = "FileProcessing", Value = "100", DataType = "Int", DefaultValue = "100", Description = "Number of files to queue per batch during directory scan", ValidationRule = """{"min":10,"max":1000}""" },
        new() { Key = "FileProcessing.ScanBatchDelayMs", Category = "FileProcessing", Value = "200", DataType = "Int", DefaultValue = "200", Description = "Delay in milliseconds between scan batches", ValidationRule = """{"min":0,"max":5000}""" },
        new() { Key = "FileProcessing.BulkThreshold", Category = "FileProcessing", Value = "50", DataType = "Int", DefaultValue = "50", Description = "Number of files to buffer before bulk database insert", ValidationRule = """{"min":10,"max":500}""" },

        // MangaPageService
        new() { Key = "MangaPageService.PreGeneratePageThumbnailCount", Category = "MangaPageService", Value = "3", DataType = "Int", DefaultValue = "3", Description = "Number of page thumbnails to pre-generate on manga details/page access (0 disables)", ValidationRule = """{"min":0,"max":20}""" },

        // Performance
        new() { Key = "Performance.MetricsHistoryLimit", Category = "Performance", Value = "100", DataType = "Int", DefaultValue = "100", Description = "Number of historical measurements to keep per metric", ValidationRule = """{"min":10,"max":10000}""" },
        new() { Key = "Performance.ReportingIntervalMinutes", Category = "Performance", Value = "5", DataType = "Int", DefaultValue = "5", Description = "Interval in minutes for performance metrics reporting", RequiresRestart = true, ValidationRule = """{"min":1,"max":60}""" },

        // Security
        new() { Key = "Security.LockoutDurationMinutes", Category = "Security", Value = "15", DataType = "Int", DefaultValue = "15", Description = "Account lockout duration in minutes after failed login attempts", RequiresRestart = true, ValidationRule = """{"min":1,"max":1440}""" },

        // Queue (MassTransit)
        new() { Key = "Queue.PrefetchCount", Category = "Queue", Value = "8", DataType = "Int", DefaultValue = "8", Description = "Number of messages to prefetch from the queue", RequiresRestart = true, ValidationRule = """{"min":1,"max":64}""" },
        new() { Key = "Queue.ConcurrentMessageLimit", Category = "Queue", Value = "4", DataType = "Int", DefaultValue = "4", Description = "Maximum concurrent message processing limit", RequiresRestart = true, ValidationRule = """{"min":1,"max":32}""" },
        new() { Key = "Queue.RetryCount", Category = "Queue", Value = "3", DataType = "Int", DefaultValue = "3", Description = "Number of retry attempts for failed messages", RequiresRestart = true, ValidationRule = """{"min":0,"max":10}""" },
        new() { Key = "Queue.RetryInitialDelaySeconds", Category = "Queue", Value = "1", DataType = "Int", DefaultValue = "1", Description = "Initial delay in seconds before first retry", RequiresRestart = true, ValidationRule = """{"min":1,"max":60}""" },
        new() { Key = "Queue.RetryIncrementalDelaySeconds", Category = "Queue", Value = "2", DataType = "Int", DefaultValue = "2", Description = "Incremental delay in seconds added for each subsequent retry", RequiresRestart = true, ValidationRule = """{"min":1,"max":60}""" },

        // Hangfire
        new() { Key = "Hangfire.StaleJobTimeoutMinutes", Category = "Hangfire", Value = "60", DataType = "Int", DefaultValue = "60", Description = "Minutes after which a running job is considered stale", RequiresRestart = true, ValidationRule = """{"min":5,"max":1440}""" },
        new() { Key = "Hangfire.StaleJobCheckIntervalMinutes", Category = "Hangfire", Value = "15", DataType = "Int", DefaultValue = "15", Description = "Interval in minutes for checking stale jobs", RequiresRestart = true, ValidationRule = """{"min":1,"max":60}""" },
        new() { Key = "Hangfire.WeeklyHealthCheckCron", Category = "Hangfire", Value = "0 3 * * 0", DataType = "Cron", DefaultValue = "0 3 * * 0", Description = "Cron expression for weekly health check (default: Sunday 3 AM)", RequiresRestart = true },
        new() { Key = "Hangfire.DailyOrphanCheckCron", Category = "Hangfire", Value = "0 4 * * *", DataType = "Cron", DefaultValue = "0 4 * * *", Description = "Cron expression for daily orphan check (default: daily 4 AM)", RequiresRestart = true },
    ];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SeedAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to seed system config");
        }
    }

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<ISystemConfigRepository>();

        var existingConfigs = await repo.GetAllAsync();
        var existingKeys = existingConfigs.Select(c => c.Key).ToHashSet();

        var newCount = 0;
        var updatedCount = 0;

        foreach (var defaultConfig in DefaultConfigs)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!existingKeys.Contains(defaultConfig.Key))
            {
                await repo.UpsertAsync(defaultConfig);
                newCount++;
            }
            else
            {
                // Update metadata (description, validation rules) for existing entries
                var existing = existingConfigs.First(c => c.Key == defaultConfig.Key);
                if (existing.Description != defaultConfig.Description ||
                    existing.ValidationRule != defaultConfig.ValidationRule ||
                    existing.DefaultValue != defaultConfig.DefaultValue ||
                    existing.DataType != defaultConfig.DataType ||
                    existing.RequiresRestart != defaultConfig.RequiresRestart)
                {
                    await repo.UpsertAsync(defaultConfig);
                    updatedCount++;
                }
            }
        }

        if (newCount > 0 || updatedCount > 0)
            logger.LogInformation("System config seeded: {New} new, {Updated} updated", newCount, updatedCount);
        else
            logger.LogInformation("System config already up to date");

        // Pre-warm the config cache
        var configService = scope.ServiceProvider.GetRequiredService<ISystemConfigService>();
        await configService.RefreshCacheAsync();
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
