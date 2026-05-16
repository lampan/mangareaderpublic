using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Data.Repositories;
using MangaReaderAPI.Data.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MangaReaderAPI.Controllers
{
    /// <summary>
    /// Controller for managing manga external source tracking
    /// </summary>
    [Authorize(Roles = "Admin")]
    [ApiController]
    [Route("api/manga")]
    public class MangaSourceController(IMangaSourceRepository repository) : ControllerBase
    {
        /// <summary>
        /// Gets all external sources for a manga
        /// </summary>
        [HttpGet("{mangaId}/sources")]
        [ProducesResponseType(typeof(IEnumerable<MangaSourceDTO>), StatusCodes.Status200OK)]
        public async Task<ActionResult<IEnumerable<MangaSourceDTO>>> GetSources(int mangaId)
        {
            var sources = await repository.GetSourcesForMangaAsync(mangaId);
            return Ok(sources);
        }

        /// <summary>
        /// Adds a new external source to a manga
        /// </summary>
        [HttpPost("{mangaId}/sources")]
        [ProducesResponseType(typeof(MangaSourceDTO), StatusCodes.Status200OK)]
        public async Task<ActionResult<MangaSourceDTO>> AddSource(
            int mangaId,
            [FromBody] AddMangaSourceRequest request)
        {
            var source = await repository.AddSourceAsync(
                mangaId,
                request.SourceName,
                request.SourceId,
                request.SourceUrl);

            return Ok(new MangaSourceDTO
            {
                Id = source.Id,
                SourceName = source.SourceName,
                SourceId = source.SourceId,
                SourceUrl = source.SourceUrl,
                SyncStatus = source.SyncStatus.ToString(),
                LastSyncAttempt = source.LastSyncAttempt,
                SyncError = source.SyncError,
                MetadataApplied = source.MetadataApplied
            });
        }

        /// <summary>
        /// Updates the sync status of an external source
        /// </summary>
        [HttpPut("sources/{sourceId}")]
        [ProducesResponseType(typeof(MangaSourceDTO), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<MangaSourceDTO>> UpdateSyncStatus(
            int sourceId,
            [FromBody] UpdateSourceSyncRequest request)
        {
            if (!Enum.TryParse<SourceSyncStatus>(request.SyncStatus, true, out var status))
            {
                return BadRequest($"Invalid sync status: {request.SyncStatus}");
            }

            var source = await repository.UpdateSyncStatusAsync(
                sourceId,
                status,
                request.SyncError,
                request.MetadataApplied);

            if (source == null)
            {
                return NotFound();
            }

            return Ok(new MangaSourceDTO
            {
                Id = source.Id,
                SourceName = source.SourceName,
                SourceId = source.SourceId,
                SourceUrl = source.SourceUrl,
                SyncStatus = source.SyncStatus.ToString(),
                LastSyncAttempt = source.LastSyncAttempt,
                SyncError = source.SyncError,
                MetadataApplied = source.MetadataApplied
            });
        }

        /// <summary>
        /// Deletes an external source from a manga
        /// </summary>
        [HttpDelete("sources/{sourceId}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> DeleteSource(int sourceId)
        {
            var success = await repository.DeleteSourceAsync(sourceId);
            if (!success)
            {
                return NotFound();
            }
            return NoContent();
        }

        /// <summary>
        /// Gets manga IDs that don't have a specific source
        /// </summary>
        [HttpGet("sources/missing/{sourceName}")]
        [ProducesResponseType(typeof(IEnumerable<int>), StatusCodes.Status200OK)]
        public async Task<ActionResult<IEnumerable<int>>> GetMangasWithoutSource(
            string sourceName,
            [FromQuery] int limit = 100)
        {
            var mangaIds = await repository.GetMangaIdsWithoutSourceAsync(sourceName, limit);
            return Ok(mangaIds);
        }

        /// <summary>
        /// Gets manga IDs that have failed sync for a specific source
        /// </summary>
        [HttpGet("sources/failed/{sourceName}")]
        [ProducesResponseType(typeof(IEnumerable<int>), StatusCodes.Status200OK)]
        public async Task<ActionResult<IEnumerable<int>>> GetMangasWithFailedSync(
            string sourceName,
            [FromQuery] int limit = 100)
        {
            var mangaIds = await repository.GetMangaIdsWithFailedSyncAsync(sourceName, limit);
            return Ok(mangaIds);
        }
    }
}
