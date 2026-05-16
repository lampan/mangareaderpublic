using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Extensions;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MassTransit;

namespace MangaReaderAPI.Controllers
{
    /// <summary>
    /// Controller for managing manga ingestion and administrative tasks
    /// </summary>
    [ApiController]
    [Route("api/manga-management")]
    [Authorize(Roles = "Admin")]
    public class MangaManagementController : ControllerBase
    {
        private readonly IMangaFileScanner _mangaFileScanner;
        private readonly ILogger<MangaManagementController> _logger;
        private readonly IPublishEndpoint _publishEndpoint;

        public MangaManagementController(
            IMangaFileScanner mangaFileScanner,
            ILogger<MangaManagementController> logger,
            IPublishEndpoint publishEndpoint)
        {
            _mangaFileScanner = mangaFileScanner;
            _logger = logger;
            _publishEndpoint = publishEndpoint;
        }

        /// <summary>
        /// Adds a single manga file to the library
        /// </summary>
        /// <param name="request">The file path request</param>
        /// <returns>The added manga or result of the operation</returns>
        [HttpPost("file")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> AddMangaFile([FromBody] MangaFileRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.FilePath))
            {
                return this.ApiBadRequest("File path is required");
            }

            try
            {
                _logger.LogInformation("Request to add manga file: {FilePath}", request.FilePath);

                if (!System.IO.File.Exists(request.FilePath))
                {
                    return this.ApiNotFound($"File not found: {request.FilePath}");
                }

                var manga = await _mangaFileScanner.ProcessMangaFileAsync(request.FilePath, forceUpdate: false, cancellationToken: HttpContext.RequestAborted);

                if (manga != null)
                {
                    return Ok(new { Message = "Manga added successfully", MangaId = manga.MangaId, Title = manga.Title });
                }
                else
                {
                    // This could mean it exists or is invalid
                    return Ok(new { Message = "File processed but no new manga added (duplicate or unsupported)" });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error adding manga file: {FilePath}", request.FilePath);
                return this.ApiServerError();
            }
        }

        /// <summary>
        /// Scans a directory for manga files via MassTransit
        /// </summary>
        /// <param name="request">The directory path request</param>
        /// <returns>Scan results</returns>
        [HttpPost("directory")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ScanDirectory([FromBody] MangaDirectoryRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.DirectoryPath))
            {
                return this.ApiBadRequest("Directory path is required");
            }

            try
            {
                _logger.LogInformation("Request to scan directory via queue: {DirectoryPath}", request.DirectoryPath);

                if (!System.IO.Directory.Exists(request.DirectoryPath))
                {
                    return this.ApiNotFound($"Directory not found: {request.DirectoryPath}");
                }

                await _publishEndpoint.Publish<IScanDirectoryJob>(new
                {
                    DirectoryPath = request.DirectoryPath,
                    ForceUpdate = false
                });

                return Ok(new
                {
                    Message = "Directory scan enqueued",
                    DirectoryPath = request.DirectoryPath
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error enqueuing directory scan: {DirectoryPath}", request.DirectoryPath);
                return this.ApiServerError();
            }
        }
    }

    /// <summary>
    /// Request model for adding a manga file
    /// </summary>
    public class MangaFileRequest
    {
        public string FilePath { get; set; } = string.Empty;
    }

    /// <summary>
    /// Request model for scanning a directory
    /// </summary>
    public class MangaDirectoryRequest
    {
        public string DirectoryPath { get; set; } = string.Empty;
    }
}