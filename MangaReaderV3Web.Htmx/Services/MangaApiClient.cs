using System.Net.Http.Headers;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.Htmx.Models;
using HtmxAdvancedSearchRequest = MangaReaderV3Web.Htmx.Models.AdvancedSearchRequest;

namespace MangaReaderV3Web.Htmx.Services;

public class MangaApiClient(
    IMangaClient mangaClient,
    IReadingProgressClient readingProgressClient,
    IChapterGroupClient chapterGroupClient,
    IHttpContextAccessor httpContextAccessor,
    BrowserApiUrlBuilder browserApiUrlBuilder)
{
    public async Task<PagedResult<MangaDto>> AdvancedSearchAsync(HtmxAdvancedSearchRequest request)
    {
        ApplyAuthHeader(mangaClient);

        var response = await mangaClient.AdvancedSearchAsync(new MangaReaderV3Web.Generated.AdvancedSearchRequest
        {
            Query = request.Query,
            Term = request.Term,
            TagIds = request.TagIds,
            CategoryIds = request.CategoryIds,
            AuthorIds = request.AuthorIds,
            ArtistIds = request.ArtistIds,
            SeriesIds = request.SeriesIds,
            Language = request.Language,
            SortBy = request.SortBy,
            Descending = request.Descending,
            PageNumber = request.PageNumber,
            PageSize = request.PageSize
        });

        return MapPagedResult(response);
    }

    public async Task<List<CategoryDto>> GetCategoriesAsync()
    {
        ApplyAuthHeader(mangaClient);
        var categories = await mangaClient.GetAllCategoriesAsync();
        return categories.Select(MapCategory).ToList();
    }

    public async Task<MangaDto?> GetMangaByIdAsync(int id)
    {
        ApplyAuthHeader(mangaClient);
        try
        {
            var manga = await mangaClient.GetByIdAsync(id, includeDetails: true);
            return MapManga(manga);
        }
        catch (ApiException ex) when (ex.StatusCode == 404)
        {
            return null;
        }
    }

    public async Task IncrementViewCountAsync(int id)
    {
        try
        {
            await mangaClient.IncrementViewCountAsync(id);
        }
        catch (ApiException)
        {
            // Best-effort; don't fail the page load
        }
    }

    public async Task<MangaChapterGroupDto?> GetChapterGroupForMangaAsync(int mangaId)
    {
        ApplyAuthHeader(chapterGroupClient);
        try
        {
            var group = await chapterGroupClient.GetGroupForMangaAsync(mangaId);
            return MapChapterGroup(group);
        }
        catch (ApiException ex) when (ex.StatusCode == 404)
        {
            return null;
        }
    }

    public async Task<List<SearchSuggestionDto>> GetSearchSuggestionsAsync(string query, int limitPerType = 5)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        ApplyAuthHeader(mangaClient);
        var suggestions = await mangaClient.GetSearchSuggestionsAsync(query, Math.Clamp(limitPerType, 1, 20));
        return suggestions.Select(MapSuggestion).ToList();
    }

    public async Task<List<ReadingProgressDto>> GetAllReadingProgressAsync(int page = 1, int pageSize = 50)
    {
        ApplyAuthHeader(readingProgressClient);

        try
        {
            var progress = await readingProgressClient.GetAllProgressAsync(
                page: Math.Max(1, page),
                pageSize: Math.Clamp(pageSize, 1, 100));
            return progress.Select(MapReadingProgress).ToList();
        }
        catch (ApiException ex) when (ex.StatusCode is 401 or 403)
        {
            return [];
        }
    }

    public async Task<ReadingProgressDto?> GetReadingProgressAsync(int mangaId)
    {
        ApplyAuthHeader(readingProgressClient);

        try
        {
            var progress = await readingProgressClient.GetProgressAsync(mangaId);
            return MapReadingProgress(progress);
        }
        catch (ApiException ex) when (ex.StatusCode is 404 or 401 or 403)
        {
            return null;
        }
    }

    public async Task<bool> UpdateReadingProgressAsync(int mangaId, int currentPage, int? sessionDurationSeconds = null)
    {
        ApplyAuthHeader(readingProgressClient);

        try
        {
            await readingProgressClient.UpdateProgressAsync(mangaId, new UpdateReadingProgressRequest
            {
                CurrentPage = Math.Max(1, currentPage),
                SessionDurationSeconds = sessionDurationSeconds
            });
            return true;
        }
        catch (ApiException ex) when (ex.StatusCode is 401 or 403)
        {
            return false;
        }
    }

    public string GetThumbnailUrl(int mangaId) => browserApiUrlBuilder.For($"api/Manga/thumbnail/{mangaId}");

    public string GetPageUrl(int mangaId, int pageNumber) => browserApiUrlBuilder.For($"api/Manga/{mangaId}/page/{pageNumber}");

    public string GetPageUrlPrefix(int mangaId) => browserApiUrlBuilder.For($"api/Manga/{mangaId}/page/");

    private void ApplyAuthHeader(IClientBase clientBase)
    {
        if (clientBase.HttpClient is null)
            return;

        var token = httpContextAccessor.HttpContext?.Session.GetString("JwtToken");
        clientBase.HttpClient.DefaultRequestHeaders.Authorization =
            string.IsNullOrWhiteSpace(token)
                ? null
                : new AuthenticationHeaderValue("Bearer", token);
    }

    private static PagedResult<MangaDto> MapPagedResult(PagedResultOfMangaDTO response) => new()
    {
        Items = response.Items?.Select(MapManga).ToList() ?? [],
        TotalCount = response.TotalCount,
        PageNumber = response.PageNumber,
        PageSize = response.PageSize,
        TotalPages = response.TotalPages
    };

    private static MangaDto MapManga(MangaDTO manga) => new()
    {
        MangaId = manga.MangaId,
        Title = manga.Title ?? string.Empty,
        Description = manga.Description,
        Publisher = manga.Publisher,
        Language = manga.Language,
        TotalPages = manga.TotalPages ?? 0,
        ThumbnailPath = manga.ThumbnailPath,
        Rating = manga.Rating,
        ViewCount = manga.ViewCount,
        DateAdded = manga.DateAdded ?? DateTimeOffset.MinValue,
        LastViewed = manga.LastViewed,
        CategoryId = manga.CategoryId,
        Category = manga.Category is null ? null : MapCategory(manga.Category),
        MangaTags = manga.MangaTags?.Select(t => new MangaReaderV3Web.Htmx.Models.MangaTagDto
        {
            TagId = t.TagId,
            TagName = t.TagName ?? string.Empty,
            Prefix = t.Prefix
        }).ToList() ?? [],
        MangaAuthors = manga.MangaAuthors?.Select(a => new MangaReaderV3Web.Htmx.Models.MangaAuthorDto
        {
            AuthorId = a.AuthorId,
            AuthorName = a.Name ?? string.Empty
        }).ToList() ?? [],
        MangaArtists = manga.MangaArtists?.Select(a => new MangaReaderV3Web.Htmx.Models.MangaArtistDto
        {
            ArtistId = a.ArtistId,
            ArtistName = a.Name ?? string.Empty
        }).ToList() ?? [],
        MangaSeries = manga.MangaSeries?.Select(s => new MangaReaderV3Web.Htmx.Models.MangaSeriesDto
        {
            SeriesId = s.SeriesId,
            SeriesName = s.Name ?? string.Empty
        }).ToList() ?? [],
        Parodies = manga.Parodies?.ToList() ?? [],
        Characters = manga.Characters?.ToList() ?? [],
        MangaEvents = manga.MangaEvents?.Select(e => new MangaEventDto
        {
            EventId = e.EventId,
            Name = e.Name ?? string.Empty
        }).ToList() ?? [],
        MangaGroups = manga.MangaGroups?.Select(g => new MangaGroupDto
        {
            GroupId = g.GroupId,
            Name = g.Name ?? string.Empty
        }).ToList() ?? []
    };

    private static CategoryDto MapCategory(CategoryDTO category) => new()
    {
        CategoryId = category.CategoryId,
        CategoryName = category.CategoryName ?? string.Empty,
        ParentCategoryId = category.ParentCategoryId,
        CreatedAt = category.CreatedAt,
        LastModified = category.LastModified,
        SubCategories = category.SubCategories?.Select(MapCategory).ToList() ?? []
    };

    private static SearchSuggestionDto MapSuggestion(SearchSuggestionDTO suggestion) => new()
    {
        Type = suggestion.Type ?? string.Empty,
        Value = suggestion.Value ?? string.Empty,
        Prefix = suggestion.Prefix,
        SearchTerm = suggestion.SearchTerm ?? string.Empty,
        Count = suggestion.Count
    };

    private static ReadingProgressDto MapReadingProgress(UserReadingProgressDTO progress) => new()
    {
        MangaId = progress.MangaId,
        MangaTitle = progress.MangaTitle ?? string.Empty,
        ThumbnailPath = progress.ThumbnailPath,
        CurrentPage = progress.CurrentPage,
        TotalPages = progress.TotalPages,
        ProgressPercent = progress.ProgressPercent,
        IsCompleted = progress.IsCompleted,
        LastReadAt = progress.LastReadAt,
        StartedAt = progress.StartedAt,
        TotalReadingTimeSeconds = progress.TotalReadingTimeSeconds
    };

    private static MangaChapterGroupDto MapChapterGroup(MangaChapterGroupDTO group) => new()
    {
        Id = group.Id,
        Title = group.Title ?? string.Empty,
        Description = group.Description,
        CreatedAt = group.CreatedAt,
        Chapters = group.Chapters?.Select(MapChapterLink).ToList() ?? []
    };

    private static MangaChapterLinkDto MapChapterLink(MangaChapterLinkDTO chapter) => new()
    {
        MangaId = chapter.MangaId,
        MangaTitle = chapter.MangaTitle ?? string.Empty,
        ChapterNumber = chapter.ChapterNumber,
        ChapterTitle = chapter.ChapterTitle,
        ThumbnailPath = chapter.ThumbnailPath,
        TotalPages = chapter.TotalPages
    };
}
