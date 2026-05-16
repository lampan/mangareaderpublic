using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Services.Interfaces;

public interface IMangaPageService
{
    Task<Stream?> GetPageStreamAsync(int mangaId, int pageNumber, CancellationToken ct = default);
    Task<Stream?> GetPageThumbnailStreamAsync(int mangaId, int pageNumber, CancellationToken ct = default);
    Task<PageListResponse?> GetPageListAsync(int mangaId, CancellationToken ct = default);

    /// <summary>
    /// Pre-generates page thumbnails for the first N pages of a manga.
    /// Used during import to avoid on-demand thumbnail generation lag.
    /// </summary>
    /// <param name="mangaId">The manga ID</param>
    /// <param name="pageCount">Number of pages to pre-generate (default 10)</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>Number of thumbnails successfully generated</returns>
    Task<int> PreGeneratePageThumbnailsAsync(int mangaId, int pageCount = 10, CancellationToken ct = default);
}
