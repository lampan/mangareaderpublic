using System.Security.Claims;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Data.Repositories;
using MangaReaderAPI.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MangaReaderAPI.Controllers
{
    /// <summary>
    /// Controller for managing user reading progress and sessions
    /// </summary>
    [Authorize]
    [ApiController]
    [Route("api/user/reading")]
    public class ReadingProgressController(IReadingProgressRepository repository) : ControllerBase
    {
        private const int MaxPageSize = 100;

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("User ID not found in claims.");

        #region Reading Progress

        /// <summary>
        /// Gets reading progress for all manga the user has started reading
        /// </summary>
        [HttpGet("progress")]
        [ProducesResponseType(typeof(IEnumerable<UserReadingProgressDTO>), StatusCodes.Status200OK)]
        public async Task<ActionResult<IEnumerable<UserReadingProgressDTO>>> GetAllProgress(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            if (!IsValidPaging(page, pageSize))
            {
                return BadRequest($"Invalid paging parameters. page must be >= 1 and pageSize must be between 1 and {MaxPageSize}.");
            }

            var progress = await repository.GetAllProgressAsync(UserId, page, pageSize);
            return Ok(progress);
        }

        /// <summary>
        /// Gets reading progress for a specific manga
        /// </summary>
        [HttpGet("progress/{mangaId}")]
        [ProducesResponseType(typeof(UserReadingProgressDTO), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<UserReadingProgressDTO>> GetProgress(int mangaId)
        {
            var progress = await repository.GetProgressAsync(UserId, mangaId);
            if (progress == null)
            {
                return NotFound();
            }

            return Ok(new UserReadingProgressDTO
            {
                MangaId = progress.MangaId,
                MangaTitle = progress.Manga?.Title ?? string.Empty,
                ThumbnailPath = progress.Manga?.ThumbnailPath,
                CurrentPage = progress.CurrentPage,
                TotalPages = progress.Manga?.TotalPages ?? 0,
                ProgressPercent = progress.Manga?.TotalPages > 0
                    ? Math.Round((double)progress.CurrentPage / progress.Manga.TotalPages.Value * 100, 1)
                    : 0,
                IsCompleted = progress.IsCompleted,
                LastReadAt = progress.LastReadAt,
                StartedAt = progress.StartedAt,
                TotalReadingTimeSeconds = progress.TotalReadingTimeSeconds
            });
        }

        /// <summary>
        /// Updates reading progress for a manga (creates if doesn't exist)
        /// </summary>
        [HttpPut("progress/{mangaId}")]
        [ProducesResponseType(typeof(UserReadingProgressDTO), StatusCodes.Status200OK)]
        public async Task<ActionResult<UserReadingProgressDTO>> UpdateProgress(
            int mangaId,
            [FromBody] UpdateReadingProgressRequest request)
        {
            var currentPage = Math.Max(0, request.CurrentPage);
            var progress = await repository.CreateOrUpdateProgressAsync(
                UserId,
                mangaId,
                currentPage,
                request.SessionDurationSeconds);

            return Ok(new UserReadingProgressDTO
            {
                MangaId = progress.MangaId,
                CurrentPage = progress.CurrentPage,
                IsCompleted = progress.IsCompleted,
                LastReadAt = progress.LastReadAt,
                StartedAt = progress.StartedAt,
                TotalReadingTimeSeconds = progress.TotalReadingTimeSeconds
            });
        }

        /// <summary>
        /// Marks a manga as completed
        /// </summary>
        [HttpPost("progress/{mangaId}/complete")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> MarkCompleted(int mangaId)
        {
            var progress = await repository.MarkCompletedAsync(UserId, mangaId);
            if (progress == null)
            {
                return this.ApiNotFound("No reading progress found for this manga");
            }
            return Ok();
        }

        /// <summary>
        /// Deletes reading progress for a manga
        /// </summary>
        [HttpDelete("progress/{mangaId}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> DeleteProgress(int mangaId)
        {
            var success = await repository.DeleteProgressAsync(UserId, mangaId);
            if (!success)
            {
                return NotFound();
            }
            return NoContent();
        }

        #endregion

        #region Reading Sessions

        /// <summary>
        /// Gets reading session history
        /// </summary>
        [HttpGet("history")]
        [ProducesResponseType(typeof(IEnumerable<UserReadingSessionDTO>), StatusCodes.Status200OK)]
        public async Task<ActionResult<IEnumerable<UserReadingSessionDTO>>> GetSessionHistory(
            [FromQuery] int? mangaId = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            if (!IsValidPaging(page, pageSize))
            {
                return BadRequest($"Invalid paging parameters. page must be >= 1 and pageSize must be between 1 and {MaxPageSize}.");
            }

            var sessions = await repository.GetSessionHistoryAsync(UserId, mangaId, page, pageSize);
            return Ok(sessions);
        }

        /// <summary>
        /// Starts a new reading session
        /// </summary>
        [HttpPost("sessions/{mangaId}/start")]
        [ProducesResponseType(typeof(UserReadingSessionDTO), StatusCodes.Status200OK)]
        public async Task<ActionResult<UserReadingSessionDTO>> StartSession(
            int mangaId,
            [FromBody] StartReadingSessionRequest request)
        {
            var session = await repository.StartSessionAsync(UserId, mangaId, request.StartPage);

            return Ok(new UserReadingSessionDTO
            {
                Id = session.Id,
                MangaId = session.MangaId,
                StartPage = session.StartPage,
                EndPage = session.EndPage,
                PagesRead = session.PagesRead,
                StartedAt = session.StartedAt,
                EndedAt = session.EndedAt,
                DurationSeconds = session.DurationSeconds
            });
        }

        /// <summary>
        /// Ends an active reading session
        /// </summary>
        [HttpPost("sessions/{sessionId}/end")]
        [ProducesResponseType(typeof(UserReadingSessionDTO), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<UserReadingSessionDTO>> EndSession(
            int sessionId,
            [FromBody] EndReadingSessionRequest request)
        {
            var session = await repository.EndSessionAsync(UserId, sessionId, request.EndPage);
            if (session == null)
            {
                return this.ApiNotFound("Session not found or already ended");
            }

            return Ok(new UserReadingSessionDTO
            {
                Id = session.Id,
                MangaId = session.MangaId,
                StartPage = session.StartPage,
                EndPage = session.EndPage,
                PagesRead = session.PagesRead,
                StartedAt = session.StartedAt,
                EndedAt = session.EndedAt,
                DurationSeconds = session.DurationSeconds
            });
        }

        /// <summary>
        /// Gets the active reading session for a manga (if any)
        /// </summary>
        [HttpGet("sessions/{mangaId}/active")]
        [ProducesResponseType(typeof(UserReadingSessionDTO), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<UserReadingSessionDTO>> GetActiveSession(int mangaId)
        {
            var session = await repository.GetActiveSessionAsync(UserId, mangaId);
            if (session == null)
            {
                return NotFound();
            }

            return Ok(new UserReadingSessionDTO
            {
                Id = session.Id,
                MangaId = session.MangaId,
                StartPage = session.StartPage,
                EndPage = session.EndPage,
                PagesRead = session.PagesRead,
                StartedAt = session.StartedAt,
                EndedAt = session.EndedAt,
                DurationSeconds = session.DurationSeconds
            });
        }

        #endregion

        private static bool IsValidPaging(int page, int pageSize)
        {
            return page >= 1 && pageSize >= 1 && pageSize <= MaxPageSize;
        }
    }
}
