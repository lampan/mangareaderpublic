using System.Security.Claims;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MangaReaderAPI.Controllers;

/// <summary>
/// Controller for managing system configuration settings.
/// All endpoints require Admin role authorization.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class SystemConfigController(ISystemConfigService configService) : ControllerBase
{
    /// <summary>
    /// Gets all system configuration settings grouped by category.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<SystemConfigDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<SystemConfigDto>>> GetAll()
    {
        var configs = await configService.GetAllConfigsAsync();
        return Ok(configs);
    }

    /// <summary>
    /// Gets system configuration settings for a specific category.
    /// </summary>
    /// <param name="category">The category name (e.g., Cache, Queue, FileProcessing)</param>
    [HttpGet("category/{category}")]
    [ProducesResponseType(typeof(IEnumerable<SystemConfigDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<SystemConfigDto>>> GetByCategory(string category)
    {
        var configs = await configService.GetConfigsByCategoryAsync(category);
        return Ok(configs);
    }

    /// <summary>
    /// Updates a single system configuration setting.
    /// </summary>
    [HttpPut]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(string), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Update([FromBody] UpdateSystemConfigRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Key) || request.Key.Length > 500)
            return BadRequest("Invalid configuration key");
        if (request.Value?.Length > 10000)
            return BadRequest("Configuration value too long");

        try
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
            await configService.SetValueAsync(request.Key, request.Value, userId, request.ChangeReason);
            return Ok(new { message = $"Config '{request.Key}' updated successfully" });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// Updates multiple system configuration settings in a batch.
    /// </summary>
    [HttpPut("batch")]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(object), StatusCodes.Status207MultiStatus)]
    public async Task<ActionResult> BatchUpdate([FromBody] BatchUpdateSystemConfigRequest request)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var (updated, errors) = await configService.BatchUpdateAsync(request.Updates, userId);

        if (errors.Count == 0)
            return Ok(new { updated, message = $"{updated} config(s) updated successfully" });

        return StatusCode(StatusCodes.Status207MultiStatus, new { updated, errors });
    }

    /// <summary>
    /// Resets a configuration setting to its default value.
    /// </summary>
    /// <param name="key">The configuration key to reset</param>
    [HttpPost("reset/{key}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(string), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> ResetToDefault(string key)
    {
        try
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
            await configService.ResetToDefaultAsync(key, userId);
            return Ok(new { message = $"Config '{key}' reset to default" });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// Gets the audit history for a specific configuration key.
    /// </summary>
    /// <param name="key">The configuration key</param>
    [HttpGet("{key}/history")]
    [ProducesResponseType(typeof(IEnumerable<SystemConfigAuditDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<SystemConfigAuditDto>>> GetHistory(string key)
    {
        var history = await configService.GetAuditHistoryAsync(key);
        return Ok(history);
    }

    /// <summary>
    /// Refreshes the in-memory configuration cache from the database.
    /// </summary>
    [HttpPost("refresh")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult> RefreshCache()
    {
        await configService.RefreshCacheAsync();
        return Ok(new { message = "Config cache refreshed" });
    }
}
