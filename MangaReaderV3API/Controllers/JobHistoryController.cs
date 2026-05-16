using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MangaReaderAPI.Controllers
{
    [Route("api/admin/history")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class JobHistoryController : ControllerBase
    {
        private readonly IJobHistoryService _historyService;

        public JobHistoryController(IJobHistoryService historyService)
        {
            _historyService = historyService;
        }

        /// <summary>
        /// Gets job history with a simple limit (legacy endpoint)
        /// </summary>
        [HttpGet]
        public async Task<ActionResult<List<JobHistory>>> GetHistory([FromQuery] int limit = 50)
        {
            var history = await _historyService.GetJobHistoryAsync(limit);
            return Ok(history);
        }

        /// <summary>
        /// Searches job history with filters and pagination
        /// </summary>
        [HttpPost("search")]
        public async Task<ActionResult<PagedResult<JobHistory>>> SearchHistory([FromBody] JobHistoryFilterRequest request)
        {
            var result = await _historyService.GetJobHistoryPagedAsync(request);
            return Ok(result);
        }
    }
}
