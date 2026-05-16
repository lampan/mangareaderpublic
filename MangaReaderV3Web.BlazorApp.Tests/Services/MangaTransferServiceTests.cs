using MangaReaderV3Web.Generated;
using MangaReaderV3Web.BlazorApp.Client.Services;
using Xunit;

namespace MangaReaderV3Web.BlazorApp.Tests.Services;

public class MangaTransferServiceTests
{
    private readonly MangaTransferService _service;
    // Must match MaxCacheSize constant in MangaTransferService
    private const int MaxCacheSize = 150;

    public MangaTransferServiceTests()
    {
        _service = new MangaTransferService();
    }

    private static MangaDTO CreateTestManga(int id, string title = "Test") =>
        new() { MangaId = id, Title = $"{title} {id}" };

    #region GetCachedManga Tests

    [Fact]
    public void GetCachedManga_WhenNotCached_ReturnsNull()
    {
        // Act
        var result = _service.GetCachedManga(999);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void GetCachedManga_WhenCached_ReturnsManga()
    {
        // Arrange
        var manga = CreateTestManga(1);
        _service.CacheManga(manga);

        // Act
        var result = _service.GetCachedManga(1);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(1, result.MangaId);
        Assert.Equal("Test 1", result.Title);
    }

    [Fact]
    public void GetCachedManga_ShouldReturnSameInstance()
    {
        // Arrange
        var manga = CreateTestManga(42);
        _service.CacheManga(manga);

        // Act
        var result1 = _service.GetCachedManga(42);
        var result2 = _service.GetCachedManga(42);

        // Assert
        Assert.Same(result1, result2);
    }

    #endregion

    #region CacheManga Tests

    [Fact]
    public void CacheManga_ShouldStoreManga()
    {
        // Arrange
        var manga = CreateTestManga(1);

        // Act
        _service.CacheManga(manga);

        // Assert
        Assert.Equal(1, _service.CacheCount);
        Assert.NotNull(_service.GetCachedManga(1));
    }

    [Fact]
    public void CacheManga_ShouldUpdateCurrentManga()
    {
        // Arrange
        var manga = CreateTestManga(1);

        // Act
        _service.CacheManga(manga);

        // Assert - backward compatibility check
        Assert.NotNull(_service.CurrentManga);
        Assert.Equal(1, _service.CurrentManga.MangaId);
    }

    [Fact]
    public void CacheManga_WhenNull_ShouldNotStore()
    {
        // Act
        _service.CacheManga(null!);

        // Assert
        Assert.Equal(0, _service.CacheCount);
    }

    [Fact]
    public void CacheManga_WhenAtCapacity_ShouldEvictOldest()
    {
        // Arrange - fill cache to max
        for (int i = 1; i <= MaxCacheSize; i++)
        {
            _service.CacheManga(CreateTestManga(i));
        }
        Assert.Equal(MaxCacheSize, _service.CacheCount);

        // Act - add one more item
        _service.CacheManga(CreateTestManga(MaxCacheSize + 1));

        // Assert
        Assert.Equal(MaxCacheSize, _service.CacheCount);
        Assert.Null(_service.GetCachedManga(1)); // Oldest (1) evicted
        Assert.NotNull(_service.GetCachedManga(MaxCacheSize + 1)); // Newest present
        Assert.NotNull(_service.GetCachedManga(2)); // 2nd oldest still present
    }

    [Fact]
    public void CacheManga_WhenUpdatingExisting_ShouldMoveToFront()
    {
        // Arrange - fill cache
        for (int i = 1; i <= MaxCacheSize; i++)
        {
            _service.CacheManga(CreateTestManga(i));
        }

        // Act - re-cache item 1 (moves it to front)
        _service.CacheManga(CreateTestManga(1, "Updated"));

        // Add a new item - should evict item 2 (now oldest), not item 1
        _service.CacheManga(CreateTestManga(MaxCacheSize + 1));

        // Assert
        Assert.Equal(MaxCacheSize, _service.CacheCount);
        Assert.NotNull(_service.GetCachedManga(1)); // Item 1 still present (was moved to front)
        Assert.Null(_service.GetCachedManga(2)); // Item 2 evicted (was oldest)
        Assert.NotNull(_service.GetCachedManga(MaxCacheSize + 1)); // New item present
    }

    [Fact]
    public void CacheManga_ShouldUpdateExistingEntry()
    {
        // Arrange
        var original = CreateTestManga(1, "Original");
        var updated = CreateTestManga(1, "Updated");
        _service.CacheManga(original);

        // Act
        _service.CacheManga(updated);

        // Assert
        var result = _service.GetCachedManga(1);
        Assert.NotNull(result);
        Assert.Equal("Updated 1", result.Title);
        Assert.Equal(1, _service.CacheCount); // Still only 1 item
    }

    #endregion

    #region IsCacheStale Tests

    [Fact]
    public void IsCacheStale_WhenNotCached_ReturnsTrue()
    {
        // Act
        var result = _service.IsCacheStale(999);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void IsCacheStale_WhenFresh_ReturnsFalse()
    {
        // Arrange
        _service.CacheManga(CreateTestManga(1));

        // Act
        var result = _service.IsCacheStale(1);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void IsCacheStale_WhenJustCached_ReturnsFalse()
    {
        // Arrange
        _service.CacheManga(CreateTestManga(1));

        // Act - check immediately after caching
        var result = _service.IsCacheStale(1);

        // Assert
        Assert.False(result);
    }

    #endregion

    #region InvalidateManga Tests

    [Fact]
    public void InvalidateManga_ShouldRemoveFromCache()
    {
        // Arrange
        _service.CacheManga(CreateTestManga(1));
        _service.CacheManga(CreateTestManga(2));
        Assert.Equal(2, _service.CacheCount);

        // Act
        _service.InvalidateManga(1);

        // Assert
        Assert.Equal(1, _service.CacheCount);
        Assert.Null(_service.GetCachedManga(1));
        Assert.NotNull(_service.GetCachedManga(2));
    }

    [Fact]
    public void InvalidateManga_WhenNotCached_ShouldNotThrow()
    {
        // Act & Assert - should not throw
        var exception = Record.Exception(() => _service.InvalidateManga(999));
        Assert.Null(exception);
    }

    [Fact]
    public void InvalidateManga_ShouldAllowRecaching()
    {
        // Arrange
        _service.CacheManga(CreateTestManga(1, "Original"));
        _service.InvalidateManga(1);

        // Act
        _service.CacheManga(CreateTestManga(1, "New"));

        // Assert
        var result = _service.GetCachedManga(1);
        Assert.NotNull(result);
        Assert.Equal("New 1", result.Title);
    }

    #endregion

    #region CacheCount Tests

    [Fact]
    public void CacheCount_WhenEmpty_ReturnsZero()
    {
        // Assert
        Assert.Equal(0, _service.CacheCount);
    }

    [Fact]
    public void CacheCount_ShouldReturnCorrectCount()
    {
        // Arrange
        _service.CacheManga(CreateTestManga(1));
        _service.CacheManga(CreateTestManga(2));
        _service.CacheManga(CreateTestManga(3));

        // Assert
        Assert.Equal(3, _service.CacheCount);
    }

    [Fact]
    public void CacheCount_AfterInvalidation_ShouldDecrease()
    {
        // Arrange
        _service.CacheManga(CreateTestManga(1));
        _service.CacheManga(CreateTestManga(2));
        Assert.Equal(2, _service.CacheCount);

        // Act
        _service.InvalidateManga(1);

        // Assert
        Assert.Equal(1, _service.CacheCount);
    }

    #endregion

    #region LRU Order Tests

    [Fact]
    public void GetCachedManga_ShouldUpdateLruOrder()
    {
        // Arrange - fill cache
        for (int i = 1; i <= MaxCacheSize; i++)
        {
            _service.CacheManga(CreateTestManga(i));
        }

        // Act - access item 1 (moves it to front of LRU)
        _ = _service.GetCachedManga(1);

        // Add new item - should evict item 2 (now oldest), not item 1
        _service.CacheManga(CreateTestManga(MaxCacheSize + 1));

        // Assert
        Assert.NotNull(_service.GetCachedManga(1)); // Still present
        Assert.Null(_service.GetCachedManga(2)); // Evicted
    }

    [Fact]
    public void LruEviction_ShouldEvictInCorrectOrder()
    {
        // Arrange - fill cache
        for (int i = 1; i <= MaxCacheSize; i++)
        {
            _service.CacheManga(CreateTestManga(i));
        }

        // Act - add 5 more items (should evict 1-5)
        for (int i = MaxCacheSize + 1; i <= MaxCacheSize + 5; i++)
        {
            _service.CacheManga(CreateTestManga(i));
        }

        // Assert
        Assert.Equal(MaxCacheSize, _service.CacheCount);
        for (int i = 1; i <= 5; i++)
        {
            Assert.Null(_service.GetCachedManga(i)); // 1-5 evicted
        }
        for (int i = 6; i <= MaxCacheSize + 5; i++)
        {
            Assert.NotNull(_service.GetCachedManga(i)); // 6-(MaxCacheSize+5) present
        }
    }

    #endregion

    #region LibraryCache Tests

    [Fact]
    public void LibraryCache_ShouldBeAccessible()
    {
        // Assert
        Assert.NotNull(_service.LibraryCache);
        Assert.Empty(_service.LibraryCache);
    }

    [Fact]
    public void LibraryCache_ShouldStorePagedResults()
    {
        // Arrange
        var pagedResult = new PagedResultOfMangaDTO
        {
            Items = [CreateTestManga(1), CreateTestManga(2)],
            TotalCount = 2,
            PageNumber = 1,
            TotalPages = 1
        };

        // Act
        _service.SetLibraryResult("test_1_24", pagedResult);

        // Assert
        Assert.True(_service.LibraryCache.ContainsKey("test_1_24"));
        Assert.True(_service.TryGetFreshLibraryResult("test_1_24", out var cached));
        Assert.NotNull(cached);
        Assert.Equal(2, cached.TotalCount);
    }

    #endregion

    #region Thread Safety Tests

    [Fact]
    public async Task CacheManga_ShouldBeThreadSafeAsync()
    {
        // Arrange
        var tasks = new List<Task>();

        // Act - concurrent writes (more than cache size to test eviction)
        for (int i = 0; i < MaxCacheSize + 50; i++)
        {
            var id = i;
            tasks.Add(Task.Run(() => _service.CacheManga(CreateTestManga(id))));
        }

        await Task.WhenAll([.. tasks]);

        // Assert - should not throw and count should be at max capacity (LRU limit)
        Assert.True(_service.CacheCount <= MaxCacheSize);
    }

    [Fact]
    public async Task GetCachedManga_ShouldBeThreadSafeAsync()
    {
        // Arrange
        for (int i = 1; i <= 10; i++)
        {
            _service.CacheManga(CreateTestManga(i));
        }

        var tasks = new List<Task>();

        // Act - concurrent reads
        for (int i = 0; i < 100; i++)
        {
            var id = (i % 10) + 1;
            tasks.Add(Task.Run(() => _service.GetCachedManga(id)));
        }

        // Assert - should not throw
        await Task.WhenAll([.. tasks]);
    }

    #endregion
}
