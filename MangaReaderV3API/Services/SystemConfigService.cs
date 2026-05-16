using System.Collections.Concurrent;
using System.Text.Json;
using Cronos;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Data.Repositories;
using MangaReaderAPI.Services.Interfaces;

namespace MangaReaderAPI.Services;

public class SystemConfigService : ISystemConfigService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SystemConfigService> _logger;
    private readonly ConcurrentDictionary<string, string> _cache = new();
    private readonly ConcurrentDictionary<string, (string DataType, string? ValidationRule, string? DefaultValue)> _metadata = new();
    private volatile bool _initialized;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    public SystemConfigService(IServiceScopeFactory scopeFactory, ILogger<SystemConfigService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public T GetValue<T>(string key, T defaultValue)
    {
        // Don't attempt lazy DB initialization — return defaults until RefreshCacheAsync is called.
        // Lazy init via sync-over-async causes deadlocks during DI resolution at startup.
        if (!_initialized || !_cache.TryGetValue(key, out var stringValue))
            return defaultValue;

        try
        {
            return ConvertValue<T>(stringValue);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to convert config value for key {Key}, using default", key);
            return defaultValue;
        }
    }

    public async Task SetValueAsync(string key, string value, string userId, string? reason = null)
    {
        await EnsureInitializedAsync();

        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<ISystemConfigRepository>();

        var config = await repo.GetByKeyAsync(key)
            ?? throw new KeyNotFoundException($"Config key '{key}' not found");

        var (isValid, error) = ValidateValue(key, value, config.DataType, config.ValidationRule);
        if (!isValid)
            throw new ArgumentException(error);

        var oldValue = config.Value;
        config.Value = value;
        config.UpdatedBy = userId;
        await repo.UpdateAsync(config);

        await repo.CreateAuditAsync(new SystemConfigAudit
        {
            Key = key,
            OldValue = oldValue,
            NewValue = value,
            ChangedBy = userId,
            ChangeReason = reason
        });

        _cache[key] = value;
        _logger.LogInformation("Config {Key} updated from '{OldValue}' to '{NewValue}' by {User}", key, oldValue, value, userId);
    }

    public async Task<(int Updated, List<string> Errors)> BatchUpdateAsync(
        List<UpdateSystemConfigRequest> updates, string userId, string? reason = null)
    {
        await EnsureInitializedAsync();

        var errors = new List<string>();
        var updated = 0;

        foreach (var update in updates)
        {
            try
            {
                await SetValueAsync(update.Key, update.Value, userId, update.ChangeReason ?? reason);
                updated++;
            }
            catch (Exception ex)
            {
                errors.Add($"{update.Key}: {ex.Message}");
            }
        }

        return (updated, errors);
    }

    public async Task RefreshCacheAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<ISystemConfigRepository>();
        var configs = await repo.GetAllAsync();

        _cache.Clear();
        _metadata.Clear();

        foreach (var config in configs)
        {
            _cache[config.Key] = config.Value;
            _metadata[config.Key] = (config.DataType, config.ValidationRule, config.DefaultValue);
        }

        _initialized = true;
        _logger.LogInformation("System config cache refreshed with {Count} entries", configs.Count);
    }

    public async Task<IEnumerable<SystemConfigDto>> GetAllConfigsAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<ISystemConfigRepository>();
        var configs = await repo.GetAllAsync();
        return configs.Select(MapToDto);
    }

    public async Task<IEnumerable<SystemConfigDto>> GetConfigsByCategoryAsync(string category)
    {
        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<ISystemConfigRepository>();
        var configs = await repo.GetByCategoryAsync(category);
        return configs.Select(MapToDto);
    }

    public async Task<IEnumerable<SystemConfigAuditDto>> GetAuditHistoryAsync(string key)
    {
        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<ISystemConfigRepository>();
        var audits = await repo.GetAuditHistoryAsync(key);
        return audits.Select(a => new SystemConfigAuditDto
        {
            Id = a.Id,
            Key = a.Key,
            OldValue = a.OldValue,
            NewValue = a.NewValue,
            ChangedBy = a.ChangedBy,
            ChangedAt = a.ChangedAt,
            ChangeReason = a.ChangeReason
        });
    }

    public (bool IsValid, string? Error) ValidateValue(string key, string value, string dataType, string? validationRule)
    {
        switch (dataType)
        {
            case "Int":
                if (!int.TryParse(value, out var intVal))
                    return (false, $"Value must be an integer");
                if (validationRule != null)
                {
                    var rule = JsonSerializer.Deserialize<JsonElement>(validationRule);
                    if (rule.TryGetProperty("min", out var min) && intVal < min.GetInt32())
                        return (false, $"Value must be >= {min.GetInt32()}");
                    if (rule.TryGetProperty("max", out var max) && intVal > max.GetInt32())
                        return (false, $"Value must be <= {max.GetInt32()}");
                }
                break;

            case "Bool":
                if (!bool.TryParse(value, out _))
                    return (false, "Value must be 'true' or 'false'");
                break;

            case "Cron":
                if (string.IsNullOrWhiteSpace(value))
                    return (false, "Cron expression cannot be empty");
                try
                {
                    var trimmed = value.Trim();
                    var format = trimmed.Split(' ').Length == 6
                        ? CronFormat.IncludeSeconds
                        : CronFormat.Standard;
                    CronExpression.Parse(trimmed, format);
                }
                catch (CronFormatException ex)
                {
                    return (false, $"Invalid cron expression: {ex.Message}");
                }
                break;

            case "String":
                // No specific validation for strings
                break;
        }

        return (true, null);
    }

    public async Task ResetToDefaultAsync(string key, string userId)
    {
        await EnsureInitializedAsync();

        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<ISystemConfigRepository>();

        var config = await repo.GetByKeyAsync(key)
            ?? throw new KeyNotFoundException($"Config key '{key}' not found");

        if (config.DefaultValue == null)
            throw new InvalidOperationException($"Config key '{key}' has no default value");

        var oldValue = config.Value;
        config.Value = config.DefaultValue;
        config.UpdatedBy = userId;
        await repo.UpdateAsync(config);

        await repo.CreateAuditAsync(new SystemConfigAudit
        {
            Key = key,
            OldValue = oldValue,
            NewValue = config.DefaultValue,
            ChangedBy = userId,
            ChangeReason = "Reset to default"
        });

        _cache[key] = config.DefaultValue;
    }

    private async Task EnsureInitializedAsync()
    {
        if (_initialized) return;

        await _initLock.WaitAsync();
        try
        {
            if (_initialized) return;
            try
            {
                await RefreshCacheAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Config cache initialization failed (table may not exist yet). Using defaults.");
            }
        }
        finally
        {
            _initLock.Release();
        }
    }

    private static T ConvertValue<T>(string value)
    {
        var type = typeof(T);

        if (type == typeof(int))
            return (T)(object)int.Parse(value);
        if (type == typeof(bool))
            return (T)(object)bool.Parse(value);
        if (type == typeof(string))
            return (T)(object)value;
        if (type == typeof(TimeSpan))
            return (T)(object)TimeSpan.Parse(value);
        if (type == typeof(double))
            return (T)(object)double.Parse(value);

        throw new InvalidOperationException($"Unsupported config type: {type.Name}");
    }

    private static SystemConfigDto MapToDto(SystemConfig config) => new()
    {
        Id = config.Id,
        Key = config.Key,
        Category = config.Category,
        Value = config.Value,
        DataType = config.DataType,
        DefaultValue = config.DefaultValue,
        Description = config.Description,
        RequiresRestart = config.RequiresRestart,
        ValidationRule = config.ValidationRule,
        UpdatedAt = config.UpdatedAt,
        UpdatedBy = config.UpdatedBy
    };
}
