using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MangaReaderAPI.Extensions;
using MangaReaderAPI.Services;
using Microsoft.AspNetCore.Mvc;

namespace MangaReaderAPI.Controllers
{
    /// <summary>
    /// Controller for debug operations - only available in development
    /// </summary>
    [ApiController]
    [Route("api/debug")]
    public class MangaDebugController : ControllerBase
    {
        private readonly ILogger<MangaDebugController> _logger;
        //        private readonly MangaFileScanner _mangaFileScanner; // Commented out as DebugFilenameParsingAsync is removed
        private readonly FileProcessingHelper _fileProcessingHelper;
        private readonly IWebHostEnvironment _environment;

        public MangaDebugController(
            ILogger<MangaDebugController> logger,
            //            MangaFileScanner mangaFileScanner, // Commented out
            FileProcessingHelper fileProcessingHelper,
            IWebHostEnvironment environment)
        {
            _logger = logger;
            //            _mangaFileScanner = mangaFileScanner; // Commented out
            _fileProcessingHelper = fileProcessingHelper;
            _environment = environment;
        }

        /// <summary>
        /// Debug endpoint to analyze filename parsing on a sample of files
        /// </summary>
        /// <param name="directoryPath">Directory to scan for manga files</param>
        /// <param name="sampleSize">Number of files to analyze (default 20)</param>
        /// <returns>A report with detailed information about the filename parsing results</returns>
        [HttpGet("filename-parsing")]
        public IActionResult DebugFilenameParsing([FromQuery] string directoryPath, [FromQuery] int sampleSize = 20)
        {
            if (_environment.IsProduction())
            {
                return this.ApiNotFound("This endpoint is not available in production.");
            }
            // Method body removed as _mangaFileScanner.DebugFilenameParsingAsync is no longer available
            _logger.LogWarning("DebugFilenameParsing endpoint was called, but its functionality has been removed.");
            return Ok("DebugFilenameParsing functionality has been removed as it relied on the removed ParseFilename feature.");
        }

        /// <summary>
        /// Debug endpoint to test parsing a single filename
        /// </summary>
        /// <param name="filename">The filename to parse</param>
        /// <returns>The parsed filename data</returns>
        [HttpGet("parse-filename")]
        public IActionResult ParseSingleFilename([FromQuery] string filename)
        {
            if (_environment.IsProduction())
            {
                return this.ApiNotFound("This endpoint is not available in production.");
            }
            // Method body removed as _fileProcessingHelper.ParseFilename is no longer available
            _logger.LogWarning("ParseSingleFilename endpoint was called, but its functionality has been removed.");
            return Ok("ParseSingleFilename functionality has been removed.");
        }
    }
}