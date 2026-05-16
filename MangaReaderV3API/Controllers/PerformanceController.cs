using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MangaReaderAPI.Extensions;
using MangaReaderAPI.Services.Interfaces;
using System.Collections.Generic;
using MangaReaderAPI.Services;

namespace MangaReaderAPI.Controllers
{
    /// <summary>
    /// Controller for exposing performance metrics.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin")]
    public class PerformanceController : ControllerBase
    {
        private readonly IPerformanceMetricsService _metricsService;

        public PerformanceController(IPerformanceMetricsService metricsService)
        {
            _metricsService = metricsService;
        }

        /// <summary>
        /// Get all recorded performance metrics.
        /// </summary>
        /// <returns>A dictionary of metric names and their last recorded values.</returns>
        [HttpGet("metrics")]
        public ActionResult<Dictionary<string, long>> GetMetrics()
        {
            return Ok(_metricsService.GetAllMetrics());
        }

        /// <summary>
        /// Get detailed performance statistics for all operations.
        /// </summary>
        /// <returns>A dictionary of operation names and their statistics.</returns>
        [HttpGet("statistics")]
        public ActionResult<Dictionary<string, OperationStatistics>> GetStatistics()
        {
            if (_metricsService is PerformanceMetricsService enhancedService)
            {
                return Ok(enhancedService.GetAllStatistics());
            }

            return this.ApiNotFound("Enhanced statistics are not available with the current service implementation.");
        }

        /// <summary>
        /// Get the total number of operations measured.
        /// </summary>
        [HttpGet("total-operations")]
        public ActionResult<long> GetTotalOperations()
        {
            if (_metricsService is PerformanceMetricsService enhancedService)
            {
                return Ok(enhancedService.GetTotalOperationCount());
            }

            return Ok(0);
        }

        /// <summary>
        /// Reset all performance metrics.
        /// </summary>
        [HttpPost("reset")]
        public IActionResult ResetMetrics()
        {
            _metricsService.ResetMetrics();
            return NoContent();
        }
    }
}