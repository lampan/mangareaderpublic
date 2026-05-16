using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;
using MassTransit;
using System.Diagnostics;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;

namespace MangaReaderAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class AdminController(
    IConnectionMultiplexer redis,
    IBusControl busControl,
    AppDbContext dbContext,
    IRabbitMQService rabbitMQService,
    ILogger<AdminController> logger) : ControllerBase
{
    private readonly IConnectionMultiplexer _redis = redis;
    private readonly IBusControl _busControl = busControl;
    private readonly AppDbContext _dbContext = dbContext;
    private readonly IRabbitMQService _rabbitMQService = rabbitMQService;
    private readonly ILogger<AdminController> _logger = logger;

    [HttpGet("system/health")]
    public async Task<IActionResult> GetSystemHealth()
    {
        var sw = Stopwatch.StartNew();

        bool dbHealthy = false;
        long dbLatency = 0;
        try
        {
            dbHealthy = await _dbContext.Database.CanConnectAsync();
            dbLatency = sw.ElapsedMilliseconds;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "DB Health Check failed");
        }

        sw.Restart();
        bool redisHealthy = _redis.IsConnected;
        long redisLatency = sw.ElapsedMilliseconds;
        var redisInfo = redisHealthy ? _redis.GetServer(_redis.GetEndPoints()[0]).Info("Memory") : null;

        var nodes = await _rabbitMQService.GetNodesAsync();
        var rabbitHealthy = nodes.Any(n => n.Running);

        return Ok(new
        {
            Database = new { Status = dbHealthy ? "Healthy" : "Unhealthy", LatencyMs = dbLatency },
            Redis = new
            {
                Status = redisHealthy ? "Healthy" : "Unhealthy",
                LatencyMs = redisLatency,
                MemoryUsage = redisHealthy ? redisInfo?[0].FirstOrDefault(x => x.Key == "used_memory_human").Value : "N/A"
            },
            RabbitMQ = new { Status = rabbitHealthy ? "Healthy" : "Unhealthy", Info = nodes.FirstOrDefault() }
        });
    }

    [HttpGet("queues")]
    public async Task<IActionResult> GetQueueMetrics()
    {
        var queues = await _rabbitMQService.GetQueuesAsync();
        return Ok(queues);
    }

    [HttpGet("cache/keys")]
    public IActionResult GetCacheKeys([FromQuery] string? pattern, [FromQuery] int count = 100)
    {
        if (!_redis.IsConnected) return StatusCode(503, "Redis is not connected");

        var server = _redis.GetServer(_redis.GetEndPoints()[0]);
        var keys = server.Keys(pattern: pattern ?? "*", pageSize: count).Take(count).Select(k => k.ToString());

        return Ok(keys);
    }

    [HttpGet("cache/metrics")]
    public IActionResult GetCacheMetrics()
    {
        if (!_redis.IsConnected) return StatusCode(503, "Redis is not connected");

        var server = _redis.GetServer(_redis.GetEndPoints()[0]);
        var info = server.Info();

        var result = info.ToDictionary(g => g.Key, g => g.ToDictionary(k => k.Key, v => v.Value));
        return Ok(result);
    }

    [HttpPost("cache/clear")]
    public async Task<IActionResult> ClearCache([FromQuery] string? pattern)
    {
        if (!_redis.IsConnected) return StatusCode(503, "Redis is not connected");

        var server = _redis.GetServer(_redis.GetEndPoints()[0]);
        var keys = server.Keys(pattern: pattern ?? "*").ToArray();
        var db = _redis.GetDatabase();

        foreach (var key in keys)
        {
            await db.KeyDeleteAsync(key);
        }

        _logger.LogInformation("Cleared {Count} keys from Redis matching pattern {Pattern}", keys.Length, pattern ?? "*");
        return Ok(new { ClearedCount = keys.Length });
    }

    [HttpPost("queues/stop")]
    public async Task<IActionResult> StopBus()
    {
        await _busControl.StopAsync();
        return Ok(new { Message = "Message bus stopped" });
    }

    [HttpPost("queues/start")]
    public async Task<IActionResult> StartBus()
    {
        await _busControl.StartAsync();
        return Ok(new { Message = "Message bus started" });
    }
}
