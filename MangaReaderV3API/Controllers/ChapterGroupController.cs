using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Data.Repositories;
using MangaReaderAPI.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MangaReaderAPI.Controllers
{
    /// <summary>
    /// Controller for managing chapter groups (manual series linking)
    /// </summary>
    [Authorize(Roles = "Admin")]
    [ApiController]
    [Route("api/chapters")]
    public class ChapterGroupController(IChapterGroupRepository repository) : ControllerBase
    {
        #region Chapter Groups

        /// <summary>
        /// Gets all chapter groups
        /// </summary>
        [HttpGet("groups")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(IEnumerable<MangaChapterGroupDTO>), StatusCodes.Status200OK)]
        public async Task<ActionResult<IEnumerable<MangaChapterGroupDTO>>> GetAllGroups()
        {
            var groups = await repository.GetAllGroupsAsync();
            return Ok(groups);
        }

        /// <summary>
        /// Gets a specific chapter group with all its chapters
        /// </summary>
        [HttpGet("groups/{groupId}")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(MangaChapterGroupDTO), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<MangaChapterGroupDTO>> GetGroup(int groupId)
        {
            var group = await repository.GetGroupAsync(groupId);
            if (group == null)
            {
                return NotFound();
            }
            return Ok(group);
        }

        /// <summary>
        /// Creates a new chapter group
        /// </summary>
        [HttpPost("groups")]
        [ProducesResponseType(typeof(MangaChapterGroupDTO), StatusCodes.Status200OK)]
        public async Task<ActionResult<MangaChapterGroupDTO>> CreateGroup(
            [FromBody] CreateChapterGroupRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Title))
            {
                return BadRequest("Title is required");
            }

            var group = await repository.CreateGroupAsync(request.Title, request.Description);

            return Ok(new MangaChapterGroupDTO
            {
                Id = group.Id,
                Title = group.Title,
                Description = group.Description,
                CreatedAt = group.CreatedAt,
                Chapters = []
            });
        }

        /// <summary>
        /// Updates a chapter group
        /// </summary>
        [HttpPut("groups/{groupId}")]
        [ProducesResponseType(typeof(MangaChapterGroupDTO), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<MangaChapterGroupDTO>> UpdateGroup(
            int groupId,
            [FromBody] CreateChapterGroupRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Title))
            {
                return BadRequest("Title is required");
            }

            var group = await repository.UpdateGroupAsync(groupId, request.Title, request.Description);
            if (group == null)
            {
                return NotFound();
            }

            // Fetch the full group with chapters
            var fullGroup = await repository.GetGroupAsync(groupId);
            return Ok(fullGroup);
        }

        /// <summary>
        /// Deletes a chapter group and all its links
        /// </summary>
        [HttpDelete("groups/{groupId}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> DeleteGroup(int groupId)
        {
            var success = await repository.DeleteGroupAsync(groupId);
            if (!success)
            {
                return NotFound();
            }
            return NoContent();
        }

        #endregion

        #region Chapter Links

        /// <summary>
        /// Links a manga to a chapter group
        /// </summary>
        [HttpPost("groups/{groupId}/link")]
        [ProducesResponseType(typeof(MangaChapterLinkDTO), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<MangaChapterLinkDTO>> LinkManga(
            int groupId,
            [FromBody] LinkMangaToChapterRequest request)
        {
            try
            {
                var link = await repository.LinkMangaAsync(
                    groupId,
                    request.MangaId,
                    request.ChapterNumber,
                    request.ChapterTitle);

                return Ok(new MangaChapterLinkDTO
                {
                    MangaId = link.MangaId,
                    ChapterNumber = link.ChapterNumber,
                    ChapterTitle = link.ChapterTitle
                });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        /// <summary>
        /// Unlinks a manga from a chapter group
        /// </summary>
        [HttpDelete("groups/{groupId}/link/{mangaId}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> UnlinkManga(int groupId, int mangaId)
        {
            var success = await repository.UnlinkMangaAsync(groupId, mangaId);
            if (!success)
            {
                return NotFound();
            }
            return NoContent();
        }

        /// <summary>
        /// Reorders chapters within a group
        /// </summary>
        [HttpPut("groups/{groupId}/reorder")]
        [ProducesResponseType(typeof(MangaChapterGroupDTO), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<MangaChapterGroupDTO>> ReorderChapters(
            int groupId,
            [FromBody] ReorderChaptersRequest request)
        {
            try
            {
                var newOrder = request.ChapterOrder.Select(c => (c.MangaId, c.ChapterNumber));
                var success = await repository.ReorderChaptersAsync(groupId, newOrder);

                if (!success)
                {
                    return this.ApiNotFound("Group not found or has no chapters");
                }

                var group = await repository.GetGroupAsync(groupId);
                return Ok(group);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        /// <summary>
        /// Gets the chapter group that contains a specific manga
        /// </summary>
        [HttpGet("manga/{mangaId}")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(MangaChapterGroupDTO), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<MangaChapterGroupDTO>> GetGroupForManga(int mangaId)
        {
            var group = await repository.GetGroupForMangaAsync(mangaId);
            if (group == null)
            {
                return NotFound();
            }
            return Ok(group);
        }

        #endregion
    }
}
