using System.Net;
using System.Text;
using System.Text.Json;
using MangaReaderV3Web.Htmx.Models;
using Microsoft.AspNetCore.WebUtilities;

namespace MangaReaderV3Web.Htmx.Tests.Helpers;

public class MockApiHandler : HttpMessageHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    // ── Manga / search data ────────────────────────────────────────────────────

    public PagedResult<MangaDto> SearchResult { get; set; } = TestData.CreatePagedResult();
    public List<CategoryDto> CategoriesResult { get; set; } = TestData.CreateCategories();
    public Dictionary<int, MangaDto> MangaById { get; set; } = new()
    {
        [1] = TestData.CreateManga(1, "Test Manga 1", tagCount: 5, authorCount: 1, artistCount: 1,
            categoryName: "Action", categoryId: 1),
        [2] = TestData.CreateManga(2, "Another Manga", totalPages: 50, tagCount: 0)
    };
    public Dictionary<int, MangaChapterGroupDto> ChapterGroupByMangaId { get; set; } = new();
    public List<SearchSuggestionDto> SearchSuggestionsResult { get; set; } = TestData.CreateSearchSuggestions();
    public List<ReadingProgressDto> ReadingProgressResult { get; set; } = TestData.CreateReadingProgress();

    // ── Favorites data ─────────────────────────────────────────────────────────

    public record FavCategoryData(int FavoriteCategoryId, string Name);

    /// <summary>Categories returned by GET /api/Favorites/categories.</summary>
    public List<FavCategoryData> FavoriteCategories { get; set; } =
    [
        new(1, "Reading"),
        new(2, "Want to Read")
    ];

    /// <summary>Flat favorite entries returned by GET /api/Favorites/my.</summary>
    public List<(int MangaId, string CategoryName)> MyFavorites { get; set; } = [];

    /// <summary>When true, all /api/Favorites/* requests return 401.</summary>
    public bool FavoritesReturnUnauthorized { get; set; } = false;

    // ── Behaviour flags ────────────────────────────────────────────────────────

    public bool LoginShouldSucceed { get; set; } = true;
    public bool RegisterShouldSucceed { get; set; } = true;
    public bool UpdateReadingProgressShouldSucceed { get; set; } = true;

    // ── Captured requests ──────────────────────────────────────────────────────

    public List<HttpRequestMessage> CapturedRequests { get; } = [];
    public AdvancedSearchRequest? LastSearchRequest { get; private set; }
    public UpdateReadingProgressRequestDto? LastUpdateProgressRequest { get; private set; }
    public string? LastAuthRequestBody { get; private set; }
    public (int MangaId, string CategoryName)? LastAddedFavorite { get; private set; }
    public (int MangaId, string CategoryName)? LastRemovedFavorite { get; private set; }
    public string? LastCreatedCategoryName { get; private set; }
    public int? LastDeletedCategoryId { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        CapturedRequests.Add(request);

        var path = request.RequestUri?.AbsolutePath ?? "";

        // ── Favorites endpoints ────────────────────────────────────────────────

        if (path.StartsWith("/api/Favorites", StringComparison.Ordinal))
        {
            if (FavoritesReturnUnauthorized)
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);

            // GET /api/Favorites/categories
            if (path == "/api/Favorites/categories" && request.Method == HttpMethod.Get)
                return JsonResponse(FavoriteCategories.Select(c => new { favoriteCategoryId = c.FavoriteCategoryId, name = c.Name }));

            // POST /api/Favorites/categories?name=...
            if (path == "/api/Favorites/categories" && request.Method == HttpMethod.Post)
            {
                var q = QueryHelpers.ParseQuery(request.RequestUri?.Query ?? "");
                var name = q.TryGetValue("name", out var n) ? n.ToString() : "";
                LastCreatedCategoryName = name;
                var newId = FavoriteCategories.Count > 0
                    ? FavoriteCategories.Max(c => c.FavoriteCategoryId) + 1 : 1;
                var cat = new FavCategoryData(newId, name);
                FavoriteCategories.Add(cat);
                return JsonResponse(new { favoriteCategoryId = cat.FavoriteCategoryId, name = cat.Name });
            }

            // GET /api/Favorites/categories/{id}/manga
            if (path.StartsWith("/api/Favorites/categories/", StringComparison.Ordinal)
                && path.EndsWith("/manga", StringComparison.Ordinal)
                && request.Method == HttpMethod.Get)
            {
                var segments = path.Split('/');
                if (segments.Length >= 5 && int.TryParse(segments[^2], out var catId))
                {
                    var catName = FavoriteCategories.FirstOrDefault(c => c.FavoriteCategoryId == catId)?.Name;
                    var ids = catName is not null
                        ? MyFavorites.Where(f => f.CategoryName == catName).Select(f => f.MangaId).ToList()
                        : (List<int>)[];
                    var mangaList = ids
                        .Where(id => MangaById.ContainsKey(id))
                        .Select(id => ToGeneratedManga(MangaById[id]))
                        .ToList();
                    return JsonResponse(mangaList);
                }
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            // DELETE /api/Favorites/categories/{id}
            if (path.StartsWith("/api/Favorites/categories/", StringComparison.Ordinal)
                && request.Method == HttpMethod.Delete)
            {
                var segment = path.Split('/').Last();
                if (int.TryParse(segment, out var catId))
                {
                    LastDeletedCategoryId = catId;
                    FavoriteCategories.RemoveAll(c => c.FavoriteCategoryId == catId);
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            // GET /api/Favorites/my
            if (path == "/api/Favorites/my" && request.Method == HttpMethod.Get)
                return JsonResponse(new
                {
                    items = MyFavorites.Select(f => new { mangaId = f.MangaId, favoriteCategoryName = f.CategoryName }),
                    totalCount = MyFavorites.Count,
                    pageNumber = 1,
                    pageSize = 1000,
                    totalPages = 1
                });

            // POST /api/Favorites/add
            if (path == "/api/Favorites/add" && request.Method == HttpMethod.Post)
            {
                if (request.Content is not null)
                {
                    var body = await request.Content.ReadAsStringAsync(cancellationToken);
                    using var doc = JsonDocument.Parse(body);
                    var mangaId = doc.RootElement.GetProperty("mangaId").GetInt32();
                    var catName = doc.RootElement.GetProperty("favoriteCategoryName").GetString() ?? "";
                    LastAddedFavorite = (mangaId, catName);
                    if (!MyFavorites.Contains((mangaId, catName)))
                        MyFavorites.Add((mangaId, catName));
                }
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            // DELETE /api/Favorites/remove?mangaId=...&categoryName=...
            if (path == "/api/Favorites/remove" && request.Method == HttpMethod.Delete)
            {
                var q = QueryHelpers.ParseQuery(request.RequestUri?.Query ?? "");
                var mangaId = q.TryGetValue("mangaId", out var mid) && int.TryParse(mid, out var id) ? id : 0;
                var catName = q.TryGetValue("categoryName", out var cn) ? cn.ToString() : "";
                LastRemovedFavorite = (mangaId, catName);
                MyFavorites.RemoveAll(f => f.MangaId == mangaId && f.CategoryName == catName);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        // ── Manga endpoints ────────────────────────────────────────────────────

        // POST /api/Manga/search/advanced
        if (path == "/api/Manga/search/advanced" && request.Method == HttpMethod.Post)
        {
            if (request.Content is not null)
            {
                var body = await request.Content.ReadAsStringAsync(cancellationToken);
                LastSearchRequest = JsonSerializer.Deserialize<AdvancedSearchRequest>(body, JsonOptions);
            }

            return JsonResponse(ToGeneratedSearchResult(SearchResult));
        }

        // GET /api/Manga/categories
        if (path == "/api/Manga/categories" && request.Method == HttpMethod.Get)
            return JsonResponse(CategoriesResult);

        // GET /api/Manga/search/suggestions
        if (path == "/api/Manga/search/suggestions" && request.Method == HttpMethod.Get)
        {
            var queryMap = QueryHelpers.ParseQuery(request.RequestUri?.Query ?? string.Empty);
            var query = queryMap.TryGetValue("query", out var queryValue) ? queryValue.ToString() : string.Empty;
            if (string.IsNullOrWhiteSpace(query))
                return JsonResponse(new List<SearchSuggestionDto>());

            var filtered = SearchSuggestionsResult
                .Where(s => s.SearchTerm.Contains(query, StringComparison.OrdinalIgnoreCase)
                            || s.Value.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList();
            return JsonResponse(filtered);
        }

        // GET /api/Manga/{id}
        if (path.StartsWith("/api/Manga/", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
        {
            var segment = path.Split('/').Last();
            if (int.TryParse(segment, out var id) && MangaById.TryGetValue(id, out var manga))
                return JsonResponse(ToGeneratedManga(manga));
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        // GET /api/chapters/manga/{id}
        if (path.StartsWith("/api/chapters/manga/", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
        {
            var segment = path.Split('/').Last();
            if (int.TryParse(segment, out var id) && ChapterGroupByMangaId.TryGetValue(id, out var group))
                return JsonResponse(group);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        // GET /api/user/reading/progress
        if (path == "/api/user/reading/progress" && request.Method == HttpMethod.Get)
            return JsonResponse(ReadingProgressResult);

        // GET /api/user/reading/progress/{id}
        if (path.StartsWith("/api/user/reading/progress/", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
        {
            var segment = path.Split('/').Last();
            if (int.TryParse(segment, out var id))
            {
                var progress = ReadingProgressResult.FirstOrDefault(p => p.MangaId == id);
                if (progress is null)
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
                return JsonResponse(progress);
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        // PUT /api/user/reading/progress/{id}
        if (path.StartsWith("/api/user/reading/progress/", StringComparison.Ordinal) && request.Method == HttpMethod.Put)
        {
            var segment = path.Split('/').Last();
            if (!int.TryParse(segment, out var mangaId))
                return new HttpResponseMessage(HttpStatusCode.NotFound);

            if (!UpdateReadingProgressShouldSucceed)
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);

            if (request.Content is not null)
            {
                var body = await request.Content.ReadAsStringAsync(cancellationToken);
                LastUpdateProgressRequest = JsonSerializer.Deserialize<UpdateReadingProgressRequestDto>(body, JsonOptions);
            }

            var existing = ReadingProgressResult.FirstOrDefault(p => p.MangaId == mangaId);
            if (existing is null)
            {
                existing = new ReadingProgressDto
                {
                    MangaId = mangaId,
                    MangaTitle = $"Manga {mangaId}",
                    TotalPages = 100
                };
                ReadingProgressResult.Add(existing);
            }

            existing.CurrentPage = Math.Max(1, LastUpdateProgressRequest?.CurrentPage ?? 1);
            existing.ProgressPercent = existing.TotalPages > 0
                ? Math.Round((double)existing.CurrentPage / existing.TotalPages * 100, 1)
                : 0;
            existing.LastReadAt = DateTimeOffset.UtcNow;

            return JsonResponse(existing);
        }

        // POST /api/Auth/login
        if (path == "/api/Auth/login" && request.Method == HttpMethod.Post)
        {
            if (request.Content is not null)
                LastAuthRequestBody = await request.Content.ReadAsStringAsync(cancellationToken);

            if (LoginShouldSucceed)
                return JsonResponse(new { accessToken = "test-jwt-token", refreshToken = "test-refresh-token" });
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        // POST /api/Auth/refresh-token
        if (path == "/api/Auth/refresh-token" && request.Method == HttpMethod.Post)
            return JsonResponse(new { accessToken = "test-jwt-token", refreshToken = "test-refresh-token" });

        // POST /api/Auth/register
        if (path == "/api/Auth/register" && request.Method == HttpMethod.Post)
        {
            if (request.Content is not null)
                LastAuthRequestBody = await request.Content.ReadAsStringAsync(cancellationToken);

            if (RegisterShouldSucceed)
                return JsonResponse("Registered");
            return JsonResponse(new[] { "Username already exists" }, HttpStatusCode.BadRequest);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage JsonResponse<T>(T data, HttpStatusCode statusCode = HttpStatusCode.OK) => new(statusCode)
    {
        Content = new StringContent(
            JsonSerializer.Serialize(data, JsonOptions),
            Encoding.UTF8,
            "application/json")
    };

    private static object ToGeneratedSearchResult(PagedResult<MangaDto> result) => new
    {
        result.TotalCount,
        result.PageNumber,
        result.PageSize,
        result.TotalPages,
        Items = result.Items.Select(ToGeneratedManga).ToList()
    };

    private static object ToGeneratedManga(MangaDto manga) => new
    {
        manga.MangaId,
        manga.Title,
        manga.Description,
        manga.Publisher,
        manga.Language,
        manga.TotalPages,
        manga.ThumbnailPath,
        Rating = manga.Rating.HasValue ? (int?)Math.Round(manga.Rating.Value) : null,
        manga.ViewCount,
        manga.DateAdded,
        LastViewed = manga.LastViewed ?? DateTimeOffset.UtcNow,
        manga.CategoryId,
        Category = manga.Category is null ? null : new
        {
            manga.Category.CategoryId,
            manga.Category.CategoryName,
            manga.Category.ParentCategoryId,
            SubCategories = manga.Category.SubCategories.Select(ToGeneratedCategory).ToList()
        },
        MangaTags = manga.MangaTags.Select(t => new
        {
            MangaTagId = 0,
            mangaId = manga.MangaId,
            t.TagId,
            t.TagName,
            Prefix = string.Empty
        }).ToList(),
        MangaAuthors = manga.MangaAuthors.Select(a => new
        {
            mangaId = manga.MangaId,
            a.AuthorId,
            Name = a.AuthorName,
            Description = string.Empty
        }).ToList(),
        MangaArtists = manga.MangaArtists.Select(a => new
        {
            mangaId = manga.MangaId,
            a.ArtistId,
            Name = a.ArtistName,
            Description = string.Empty
        }).ToList(),
        MangaSeries = manga.MangaSeries.Select(s => new
        {
            mangaId = manga.MangaId,
            s.SeriesId,
            Name = s.SeriesName
        }).ToList(),
        Parodies = manga.Parodies,
        Characters = manga.Characters,
        MangaEvents = manga.MangaEvents.Select(e => new
        {
            mangaId = manga.MangaId,
            e.EventId,
            e.Name,
            Description = string.Empty
        }).ToList(),
        MangaGroups = manga.MangaGroups.Select(g => new
        {
            mangaId = manga.MangaId,
            g.GroupId,
            g.Name
        }).ToList()
    };

    private static object ToGeneratedCategory(CategoryDto category) => new
    {
        category.CategoryId,
        category.CategoryName,
        category.ParentCategoryId,
        SubCategories = category.SubCategories.Select(ToGeneratedCategory).ToList()
    };
}
