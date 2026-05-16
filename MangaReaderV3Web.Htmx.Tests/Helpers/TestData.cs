using MangaReaderV3Web.Htmx.Models;

namespace MangaReaderV3Web.Htmx.Tests.Helpers;

public static class TestData
{
    public static MangaDto CreateManga(
        int id = 1,
        string title = "Test Manga",
        int totalPages = 25,
        string? description = "A test manga description",
        double? rating = 4.5,
        int viewCount = 100,
        string? language = "English",
        string? categoryName = null,
        int? categoryId = null,
        int tagCount = 5,
        int authorCount = 1,
        int artistCount = 0)
    {
        var manga = new MangaDto
        {
            MangaId = id,
            Title = title,
            Description = description,
            TotalPages = totalPages,
            Rating = rating,
            ViewCount = viewCount,
            Language = language,
            DateAdded = new DateTimeOffset(2024, 6, 15, 0, 0, 0, TimeSpan.Zero),
            LastViewed = new DateTimeOffset(2024, 12, 1, 0, 0, 0, TimeSpan.Zero),
            CategoryId = categoryId
        };

        if (categoryName is not null || categoryId.HasValue)
        {
            manga.Category = new CategoryDto
            {
                CategoryId = categoryId ?? 1,
                CategoryName = categoryName ?? "Test Category"
            };
        }

        for (var i = 0; i < tagCount; i++)
            manga.MangaTags.Add(new MangaTagDto { TagId = i + 1, TagName = $"Tag{i + 1}" });

        for (var i = 0; i < authorCount; i++)
            manga.MangaAuthors.Add(new MangaAuthorDto { AuthorId = i + 1, AuthorName = $"Author{i + 1}" });

        for (var i = 0; i < artistCount; i++)
            manga.MangaArtists.Add(new MangaArtistDto { ArtistId = i + 1, ArtistName = $"Artist{i + 1}" });

        return manga;
    }

    public static PagedResult<MangaDto> CreatePagedResult(
        int itemCount = 5,
        int pageNumber = 1,
        int pageSize = 24,
        int totalCount = 50,
        int? totalPages = null)
    {
        var items = new List<MangaDto>();
        for (var i = 0; i < itemCount; i++)
        {
            items.Add(CreateManga(
                id: (pageNumber - 1) * pageSize + i + 1,
                title: $"Manga {(pageNumber - 1) * pageSize + i + 1}",
                tagCount: i % 2 == 0 ? 5 : 2,
                authorCount: 1,
                categoryName: i % 3 == 0 ? "Action" : null,
                categoryId: i % 3 == 0 ? 1 : null));
        }

        return new PagedResult<MangaDto>
        {
            Items = items,
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalCount = totalCount,
            TotalPages = totalPages ?? (int)Math.Ceiling((double)totalCount / pageSize)
        };
    }

    public static PagedResult<MangaDto> CreateEmptyResult() => new()
    {
        Items = [],
        PageNumber = 1,
        PageSize = 24,
        TotalCount = 0,
        TotalPages = 0
    };

    public static PagedResult<MangaDto> CreateSinglePageResult(int itemCount = 5) =>
        CreatePagedResult(itemCount: itemCount, totalCount: itemCount, totalPages: 1);

    public static List<CategoryDto> CreateCategories() =>
    [
        new CategoryDto
        {
            CategoryId = 1,
            CategoryName = "Action",
            SubCategories =
            [
                new CategoryDto { CategoryId = 3, CategoryName = "Shonen", ParentCategoryId = 1 },
                new CategoryDto { CategoryId = 4, CategoryName = "Seinen", ParentCategoryId = 1 }
            ]
        },
        new CategoryDto
        {
            CategoryId = 2,
            CategoryName = "Romance",
            SubCategories =
            [
                new CategoryDto { CategoryId = 5, CategoryName = "Shoujo", ParentCategoryId = 2 }
            ]
        }
    ];

    public static List<CategoryDto> CreateFlatCategories() =>
    [
        new CategoryDto { CategoryId = 1, CategoryName = "Action" },
        new CategoryDto { CategoryId = 2, CategoryName = "Comedy" },
        new CategoryDto { CategoryId = 3, CategoryName = "Drama" }
    ];

    public static MangaChapterGroupDto CreateChapterGroup(int mangaId = 1) =>
        new()
        {
            Id = 10,
            Title = "Test Chapter Group",
            Description = "Group used in tests",
            CreatedAt = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Chapters =
            [
                new MangaChapterLinkDto
                {
                    MangaId = mangaId - 1,
                    MangaTitle = $"Chapter Manga {mangaId - 1}",
                    ChapterNumber = 1,
                    ChapterTitle = "Chapter 1"
                },
                new MangaChapterLinkDto
                {
                    MangaId = mangaId,
                    MangaTitle = $"Chapter Manga {mangaId}",
                    ChapterNumber = 2,
                    ChapterTitle = "Chapter 2"
                },
                new MangaChapterLinkDto
                {
                    MangaId = mangaId + 1,
                    MangaTitle = $"Chapter Manga {mangaId + 1}",
                    ChapterNumber = 3,
                    ChapterTitle = "Chapter 3"
                }
            ]
        };

    public static List<SearchSuggestionDto> CreateSearchSuggestions() =>
    [
        new SearchSuggestionDto
        {
            Type = "tag",
            Value = "schoolgirl",
            Prefix = "female",
            SearchTerm = "female:schoolgirl",
            Count = 42
        },
        new SearchSuggestionDto
        {
            Type = "artist",
            Value = "tomoe",
            SearchTerm = "artist:tomoe",
            Count = 12
        }
    ];

    public static List<ReadingProgressDto> CreateReadingProgress() =>
    [
        new ReadingProgressDto
        {
            MangaId = 1,
            MangaTitle = "Test Manga 1",
            CurrentPage = 12,
            TotalPages = 25,
            ProgressPercent = 48,
            LastReadAt = new DateTimeOffset(2025, 1, 12, 10, 0, 0, TimeSpan.Zero)
        },
        new ReadingProgressDto
        {
            MangaId = 2,
            MangaTitle = "Another Manga",
            CurrentPage = 3,
            TotalPages = 50,
            ProgressPercent = 6,
            LastReadAt = new DateTimeOffset(2025, 1, 11, 9, 0, 0, TimeSpan.Zero)
        }
    ];
}
