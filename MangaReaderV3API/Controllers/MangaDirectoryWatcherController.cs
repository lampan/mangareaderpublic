using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Extensions;
using MangaReaderAPI.Models;
using MangaReaderAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MassTransit;

namespace MangaReaderAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin")]
    public class MangaDirectoryWatcherController : ControllerBase
    {
        private readonly ILogger<MangaDirectoryWatcherController> _logger;
        private readonly MangaDirectoryWatcherService _watcherService;
        private readonly MangaDirectoryWatcherOptions _options;
        private readonly IPublishEndpoint _publishEndpoint;

        public MangaDirectoryWatcherController(
            ILogger<MangaDirectoryWatcherController> logger,
            MangaDirectoryWatcherService watcherService,
            IOptions<MangaDirectoryWatcherOptions> options,
            IPublishEndpoint publishEndpoint)
        {
            _logger = logger;
            _watcherService = watcherService;
            _options = options.Value;
            _publishEndpoint = publishEndpoint;
        }

        /// <summary>
        /// Gets all directories being watched
        /// </summary>
        [HttpGet("directories")]
        public ActionResult<IEnumerable<string>> GetWatchedDirectories()
        {
            return Ok(_watcherService.GetWatchedDirectories());
        }

        /// <summary>
        /// Adds a directory to be watched
        /// </summary>
        [HttpPost("directories")]
        public async Task<IActionResult> AddDirectory([FromBody] DirectoryRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.DirectoryPath))
            {
                return this.ApiBadRequest("Directory path cannot be empty");
            }

            try
            {
                await _watcherService.AddDirectoryAsync(request.DirectoryPath);
                return Ok($"Directory added: {request.DirectoryPath}");
            }
            catch (DirectoryNotFoundException ex)
            {
                return this.ApiNotFound(ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error adding directory: {DirectoryPath}", request.DirectoryPath);
                return this.ApiServerError();
            }
        }

        /// <summary>
        /// Removes a directory from being watched
        /// </summary>
        [HttpDelete("directories")]
        public async Task<IActionResult> RemoveDirectory([FromBody] DirectoryRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.DirectoryPath))
            {
                return this.ApiBadRequest("Directory path cannot be empty");
            }

            try
            {
                await _watcherService.RemoveDirectoryAsync(request.DirectoryPath);
                return Ok($"Directory removed: {request.DirectoryPath}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error removing directory: {DirectoryPath}", request.DirectoryPath);
                return this.ApiServerError();
            }
        }

        /// <summary>
        /// Triggers a scan of all watched directories via MassTransit
        /// </summary>
        [HttpPost("scan")]
        public async Task<IActionResult> ScanDirectories()
        {
            try
            {
                await _watcherService.ScanAllDirectoriesAsync(CancellationToken.None);
                return Ok("Scan job enqueued for all watched directories");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error enqueuing scan job");
                return this.ApiServerError();
            }
        }

        /// <summary>
        /// Triggers a scan of a specific directory via MassTransit
        /// </summary>
        [HttpPost("scan/{**directoryPath}")]
        public async Task<IActionResult> ScanDirectory(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
            {
                return this.ApiBadRequest("Directory path cannot be empty");
            }

            try
            {
                if (!_watcherService.IsWatchingDirectory(directoryPath))
                {
                    return this.ApiNotFound($"Directory not being watched: {directoryPath}");
                }

                await _publishEndpoint.Publish<IScanDirectoryJob>(new
                {
                    DirectoryPath = directoryPath,
                    ForceUpdate = false
                });

                return Ok($"Scan job enqueued for directory: {directoryPath}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error enqueuing scan job for directory: {DirectoryPath}", directoryPath);
                return this.ApiServerError();
            }
        }

        /// <summary>
        /// Gets the current scan interval
        /// </summary>
        [HttpGet("interval")]
        public ActionResult<int> GetScanInterval()
        {
            return Ok(_watcherService.GetScanInterval());
        }

        /// <summary>
        /// Sets the scan interval
        /// </summary>
        [HttpPost("interval")]
        public IActionResult SetScanInterval([FromBody] IntervalRequest request)
        {
            if (request.IntervalMinutes < 1)
            {
                return this.ApiBadRequest("Interval must be at least 1 minute");
            }

            try
            {
                _watcherService.SetScanInterval(request.IntervalMinutes);
                return Ok($"Scan interval set to {request.IntervalMinutes} minutes");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error setting scan interval: {IntervalMinutes}", request.IntervalMinutes);
                return this.ApiServerError();
            }
        }

        [HttpGet("config")]
        public ActionResult<MangaDirectoryWatcherOptions> GetConfiguration()
        {
            return Ok(_options);
        }
    }

    public class DirectoryRequest
    {
        public string DirectoryPath { get; set; } = string.Empty;
    }

    public class IntervalRequest
    {
        public int IntervalMinutes { get; set; }
    }
}