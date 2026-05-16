using MassTransit;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;

namespace MangaReaderAPI.Controllers;

/// <summary>
/// Controller for database backup and restore operations.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class BackupController(
    IBackupService backupService,
    IConfiguration configuration,
    ILogger<BackupController> logger,
    IPublishEndpoint publishEndpoint,
    IPendingJobService pendingJobService) : ControllerBase
{
    private readonly IBackupService _backupService = backupService;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<BackupController> _logger = logger;
    private readonly IPublishEndpoint _publishEndpoint = publishEndpoint;
    private readonly IPendingJobService _pendingJobService = pendingJobService;

    /// <summary>
    /// Creates a backup of the current database state.
    /// </summary>
    /// <returns>Accepted if the job was queued.</returns>
    [HttpPost("create")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> CreateBackup()
    {
        try
        {
            var userId = User.Identity?.Name ?? "Unknown";
            _logger.LogInformation("Backup creation requested by user {User}", userId);

            var jobId = Guid.NewGuid().ToString();
            
            // Use existing method: JobType + Identifier (JobId)
            await _pendingJobService.TryAddPendingJobAsync("CreateBackup", jobId);

            await _publishEndpoint.Publish<ICreateBackupJob>(new 
            {
                JobId = jobId,
                UserId = userId
            });

            return Accepted(new { Message = "Backup creation queued", JobId = jobId });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to queue backup creation");
            return StatusCode(500, new ApiErrorResponse
            {
                StatusCode = 500,
                ErrorCode = "BackupQueueFailed",
                Message = $"Failed to create backup: {ex.Message}"
            });
        }
    }

    /// <summary>
    /// Restores the database from a backup file (current format).
    /// </summary>
    /// <param name="request">The restore request containing the file path.</param>
    /// <returns>Result of the restore operation.</returns>
    [HttpPost("restore")]
    [ProducesResponseType(typeof(BackupResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> RestoreBackup([FromBody] RestoreBackupRequest request)
    {
        if (string.IsNullOrEmpty(request.FilePath))
        {
            return BadRequest(new ApiErrorResponse
            {
                StatusCode = 400,
                ErrorCode = "InvalidRequest",
                Message = "FilePath is required"
            });
        }

        try
        {
            var userId = User.Identity?.Name ?? "Unknown";
            _logger.LogInformation("Backup restore requested from {FilePath} by user {User}",
                request.FilePath, userId);

            var jobId = Guid.NewGuid().ToString();
            await _pendingJobService.TryAddPendingJobAsync("RestoreBackup", jobId);

            await _publishEndpoint.Publish<IRestoreBackupJob>(new
            {
                JobId = jobId,
                FilePath = request.FilePath,
                UserId = userId
            });

            return Accepted(new { Message = "Backup restore queued", JobId = jobId });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to restore backup from {FilePath}", request.FilePath);
            return StatusCode(500, new ApiErrorResponse
            {
                StatusCode = 500,
                ErrorCode = "RestoreFailed",
                Message = $"Failed to restore backup: {ex.Message}"
            });
        }
    }

    /// <summary>
    /// Imports manga data from an old backup format file.
    /// Matches entries by filename and updates existing manga with metadata.
    /// </summary>
    /// <param name="request">The import request containing the file path.</param>
    /// <returns>Result of the import operation.</returns>
    [HttpPost("import-old")]
    [ProducesResponseType(typeof(BackupResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ImportOldBackup([FromBody] RestoreBackupRequest request)
    {
        if (string.IsNullOrEmpty(request.FilePath))
        {
            return BadRequest(new ApiErrorResponse
            {
                StatusCode = 400,
                ErrorCode = "InvalidRequest",
                Message = "FilePath is required"
            });
        }

        try
        {
            var userId = User.Identity?.Name ?? "Unknown";
            _logger.LogInformation("Old backup import requested from {FilePath} by user {User}",
                request.FilePath, userId);

            var jobId = Guid.NewGuid().ToString();
            await _pendingJobService.TryAddPendingJobAsync("ImportOldBackup", jobId);

            await _publishEndpoint.Publish<IImportOldBackupJob>(new
            {
                JobId = jobId,
                FilePath = request.FilePath,
                UserId = userId
            });

            return Accepted(new { Message = "Old backup import queued", JobId = jobId });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to import old backup from {FilePath}", request.FilePath);
            return StatusCode(500, new ApiErrorResponse
            {
                StatusCode = 500,
                ErrorCode = "ImportFailed",
                Message = $"Failed to import old backup: {ex.Message}"
            });
        }
    }

    /// <summary>
    /// Uploads a backup file to a temporary location for processing.
    /// </summary>
    /// <param name="file">The backup file to upload.</param>
    /// <returns>The temporary file path on the server.</returns>
    [HttpPost("upload-temp")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [RequestSizeLimit(1024L * 1024 * 1024)] // 1GB limit
    public async Task<IActionResult> UploadTempBackup(IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new ApiErrorResponse
            {
                StatusCode = 400,
                ErrorCode = "InvalidFile",
                Message = "No file uploaded or file is empty"
            });
        }

        if (!file.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new ApiErrorResponse
            {
                StatusCode = 400,
                ErrorCode = "InvalidFileType",
                Message = "Only JSON files are allowed"
            });
        }

        try
        {
            var backupDirectory = _configuration.GetValue<string>("BackupSettings:Directory") ?? "Backups";
            var tempDirectory = Path.Combine(backupDirectory, "temp");
            Directory.CreateDirectory(tempDirectory);

            var tempFileName = $"upload_{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}.json";
            var tempFilePath = Path.Combine(tempDirectory, tempFileName);

            try
            {
                await using var stream = new FileStream(tempFilePath, FileMode.Create);
                await file.CopyToAsync(stream);
            }
            catch
            {
                // Clean up temp file on failure
                if (System.IO.File.Exists(tempFilePath))
                    System.IO.File.Delete(tempFilePath);
                throw;
            }

            _logger.LogInformation("Uploaded temp backup file to {FilePath} ({Size} bytes)",
                tempFilePath, file.Length);

            return Ok(tempFilePath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload temp backup file");
            return StatusCode(500, new ApiErrorResponse
            {
                StatusCode = 500,
                ErrorCode = "UploadFailed",
                Message = $"Failed to upload file: {ex.Message}"
            });
        }
    }

    /// <summary>
    /// Downloads a backup file.
    /// </summary>
    /// <param name="filePath">The path to the backup file.</param>
    /// <returns>The backup file for download.</returns>
    [HttpGet("download")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public IActionResult DownloadBackup([FromQuery] string filePath)
    {
        if (string.IsNullOrEmpty(filePath))
        {
            return BadRequest(new ApiErrorResponse
            {
                StatusCode = 400,
                ErrorCode = "InvalidRequest",
                Message = "FilePath is required"
            });
        }

        // Security: Only allow downloading from backup directory
        var backupDirectory = _configuration.GetValue<string>("BackupSettings:Directory") ?? "Backups";
        var fullBackupPath = Path.GetFullPath(backupDirectory);
        var requestedPath = Path.GetFullPath(filePath);

        if (!IsPathWithinDirectory(fullBackupPath, requestedPath))
        {
            return BadRequest(new ApiErrorResponse
            {
                StatusCode = 400,
                ErrorCode = "InvalidPath",
                Message = "Can only download files from backup directory"
            });
        }

        // Security: Use the validated path (requestedPath) not the original filePath
        if (!System.IO.File.Exists(requestedPath))
        {
            return NotFound(new ApiErrorResponse
            {
                StatusCode = 404,
                ErrorCode = "FileNotFound",
                Message = "Backup file not found"
            });
        }

        var stream = System.IO.File.OpenRead(requestedPath);
        var fileName = Path.GetFileName(requestedPath);

        return File(stream, "application/json", fileName);
    }

    private static bool IsPathWithinDirectory(string rootDirectory, string path)
    {
        var normalizedRoot = Path.TrimEndingDirectorySeparator(rootDirectory);
        var normalizedPath = Path.TrimEndingDirectorySeparator(path);

        // Allow exact directory match and strict child-path matches only.
        if (string.Equals(normalizedRoot, normalizedPath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var rootWithSeparator = normalizedRoot + Path.DirectorySeparatorChar;
        return normalizedPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Request to restore or import a backup.
/// </summary>
public class RestoreBackupRequest
{
    /// <summary>
    /// The path to the backup file.
    /// </summary>
    public string? FilePath { get; set; }
}

/// <summary>
/// Response for backup creation.
/// </summary>
public class CreateBackupResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
}
