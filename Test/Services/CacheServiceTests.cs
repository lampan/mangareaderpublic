using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    /// <summary>
    /// Unit tests for CacheService covering serialization, compression,
    /// invalidation, and round-trip caching behavior.
    /// </summary>
    [Trait("Category", "Services")]
    public class CacheServiceTests : IDisposable
    {
        private readonly ITestOutputHelper _output;
        private readonly Mock<IDistributedCache> _distributedCacheMock;
        private readonly Mock<ILogger<CacheService>> _loggerMock;
        private readonly Mock<IPerformanceMetricsService> _metricsMock;
        private readonly CacheService _cacheService;
        private readonly Dictionary<string, byte[]> _cacheStorage;

        public CacheServiceTests(ITestOutputHelper output)
        {
            _output = output;
            _distributedCacheMock = new Mock<IDistributedCache>();
            _loggerMock = new Mock<ILogger<CacheService>>();
            _metricsMock = new Mock<IPerformanceMetricsService>();
            _cacheStorage = [];

            // Setup mock to use in-memory dictionary as backing store
            SetupDistributedCacheMock();

            // Mock performance metrics
            _metricsMock.Setup(m => m.MeasureOperation(It.IsAny<string>()))
                .Returns(Mock.Of<IDisposable>());

            _cacheService = new CacheService(
                _distributedCacheMock.Object,
                _loggerMock.Object,
                _metricsMock.Object,
                new Microsoft.IO.RecyclableMemoryStreamManager());
        }

        private void SetupDistributedCacheMock()
        {
            // GetAsync - return from dictionary
            _distributedCacheMock
                .Setup(c => c.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string key, CancellationToken _) =>
                {
                    _cacheStorage.TryGetValue(key, out var value);
                    return value;
                });

            // SetAsync - store in dictionary
            _distributedCacheMock
                .Setup(c => c.SetAsync(
                    It.IsAny<string>(),
                    It.IsAny<byte[]>(),
                    It.IsAny<DistributedCacheEntryOptions>(),
                    It.IsAny<CancellationToken>()))
                .Callback<string, byte[], DistributedCacheEntryOptions, CancellationToken>(
                    (key, value, options, token) =>
                    {
                        _cacheStorage[key] = value;
                    })
                .Returns(Task.CompletedTask);

            // RemoveAsync - remove from dictionary
            _distributedCacheMock
                .Setup(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback<string, CancellationToken>((key, _) => _cacheStorage.Remove(key))
                .Returns(Task.CompletedTask);
        }

        #region Basic Add/Get Tests

        [Fact]
        public async Task AddToCacheAsync_WithSimpleString_ShouldStore()
        {
            // Arrange
            var key = "test:simple_string";
            var value = "Hello, Cache!";

            // Act
            await _cacheService.AddToCacheAsync(key, value);

            // Assert - check that SetAsync was called
            _distributedCacheMock.Verify(
                c => c.SetAsync(
                    It.IsAny<string>(),
                    It.IsAny<byte[]>(),
                    It.IsAny<DistributedCacheEntryOptions>(),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GetFromCacheAsync_WithCachedItem_ShouldRetrieveAsync()
        {
            // Arrange
            var key = "test:retrieve";
            var value = "Cached Value";
            await _cacheService.AddToCacheAsync(key, value);

            // Act
            var result = await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            result.Should().Be(value);
        }

        [Fact]
        public async Task GetFromCacheAsync_WithMissingKey_ShouldReturnDefaultAsync()
        {
            // Arrange
            var key = "test:nonexistent";

            // Act
            var result = await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Complex Object Tests

        [Fact]
        public async Task AddAndGet_WithMangaDTO_ShouldRoundTripAsync()
        {
            // Arrange
            var key = "manga:dto:123";
            var mangaDto = new MangaDTO
            {
                MangaId = 123,
                Title = "Test Manga",
                ThumbnailPath = "/path/to/thumbnail.webp",
                TotalPages = 50,
                Language = "English"
            };

            // Act
            await _cacheService.AddToCacheAsync(key, mangaDto);
            var result = await _cacheService.GetFromCacheAsync<MangaDTO>(key);

            // Assert
            result.Should().NotBeNull();
            result!.MangaId.Should().Be(123);
            result.Title.Should().Be("Test Manga");
            result.ThumbnailPath.Should().Be("/path/to/thumbnail.webp");
            result.TotalPages.Should().Be(50);
        }

        [Fact]
        public async Task AddAndGet_WithMangaEntity_ShouldRoundTripAsync()
        {
            // Arrange
            var key = "manga:entity:456";
            var manga = new Manga
            {
                MangaId = 456,
                Title = "Full Manga Entity",
                FilePath = "/path/to/file.cbz",
                ThumbnailPath = "/path/to/thumb.webp",
                TotalPages = 100,
                Language = "Japanese",
                Rating = 5,
                ViewCount = 42
            };

            // Act
            await _cacheService.AddToCacheAsync(key, manga);
            var result = await _cacheService.GetFromCacheAsync<Manga>(key);

            // Assert
            result.Should().NotBeNull();
            result!.MangaId.Should().Be(456);
            result.Title.Should().Be("Full Manga Entity");
            result.TotalPages.Should().Be(100);
            result.Rating.Should().Be(5);
            result.ViewCount.Should().Be(42);
        }

        [Fact]
        public async Task AddAndGet_WithMangaList_ShouldRoundTripAsync()
        {
            // Arrange
            var key = "manga:list:all";
            var mangaList = new List<MangaDTO>
            {
                new() { MangaId = 1, Title = "Manga One" },
                new() { MangaId = 2, Title = "Manga Two" },
                new() { MangaId = 3, Title = "Manga Three" }
            };

            // Act
            await _cacheService.AddToCacheAsync(key, mangaList);
            var result = await _cacheService.GetFromCacheAsync<List<MangaDTO>>(key);

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(3);
            result![0].Title.Should().Be("Manga One");
            result[2].MangaId.Should().Be(3);
        }

        #endregion

        #region Compression Tests

        [Fact]
        public async Task AddToCacheAsync_WithLargeData_ShouldCompressAsync()
        {
            // Arrange - Create data larger than 1KB threshold
            var key = "test:large_data";
            var largeString = new string('X', 2000); // 2KB of data

            // Act
            await _cacheService.AddToCacheAsync(key, largeString);

            // Assert - Key should be stored with compressed: prefix
            _cacheStorage.Should().ContainKey($"compressed:{key}");
            _cacheStorage.Should().NotContainKey(key);
        }

        [Fact]
        public async Task AddAndGet_WithLargeData_ShouldDecompressCorrectlyAsync()
        {
            // Arrange
            var key = "test:large_roundtrip";
            var largeString = new string('Y', 3000);

            // Act
            await _cacheService.AddToCacheAsync(key, largeString);
            var result = await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            result.Should().Be(largeString);
        }

        [Fact]
        public async Task AddToCacheAsync_WithSmallData_ShouldNotCompressAsync()
        {
            // Arrange - Create data smaller than 1KB threshold
            var key = "test:small_data";
            var smallString = "Short string";

            // Act
            await _cacheService.AddToCacheAsync(key, smallString);

            // Assert - Key should NOT have compressed: prefix
            _cacheStorage.Should().NotContainKey($"compressed:{key}");
            _cacheStorage.Should().ContainKey(key);
        }

        #endregion

        #region Invalidation Tests

        [Fact]
        public async Task InvalidateCacheAsync_ShouldRemoveAllKeysAsync()
        {
            // Arrange
            await _cacheService.AddToCacheAsync("key1", "value1");
            await _cacheService.AddToCacheAsync("key2", "value2");
            await _cacheService.AddToCacheAsync("key3", "value3");

            // Act
            await _cacheService.InvalidateCacheAsync();

            // Assert
            var result1 = await _cacheService.GetFromCacheAsync<string>("key1");
            var result2 = await _cacheService.GetFromCacheAsync<string>("key2");
            result1.Should().BeNull();
            result2.Should().BeNull();
        }

        [Fact]
        public async Task InvalidateCachePatternAsync_ShouldRemoveMatchingKeysAsync()
        {
            // Arrange
            await _cacheService.AddToCacheAsync("manga:id:1", "mangaData1");
            await _cacheService.AddToCacheAsync("manga:id:2", "mangaData2");
            await _cacheService.AddToCacheAsync("user:session:abc", "sessionData");

            // Act - Invalidate only manga keys
            var count = await _cacheService.InvalidateCachePatternAsync("manga:");

            // Assert
            count.Should().Be(2);
            var mangaResult = await _cacheService.GetFromCacheAsync<string>("manga:id:1");
            var userResult = await _cacheService.GetFromCacheAsync<string>("user:session:abc");
            mangaResult.Should().BeNull();
            userResult.Should().Be("sessionData"); // Should still exist
        }

        [Fact]
        public async Task InvalidateCachePatternAsync_WithEmptyPattern_ShouldReturnZeroAsync()
        {
            // Arrange
            await _cacheService.AddToCacheAsync("key1", "value1");

            // Act
            var count = await _cacheService.InvalidateCachePatternAsync("");

            // Assert
            count.Should().Be(0);
        }

        #endregion

        #region Pruning Tests

        [Fact]
        public async Task PruneCacheAsync_WhenUnderLimit_ShouldNotRemoveAnythingAsync()
        {
            // Arrange
            await _cacheService.AddToCacheAsync("key1", "value1");
            await _cacheService.AddToCacheAsync("key2", "value2");

            // Act
            var removedCount = await _cacheService.PruneCacheAsync(maxItems: 10);

            // Assert
            removedCount.Should().Be(0);
        }

        [Fact]
        public async Task PruneCacheAsync_WhenOverLimit_ShouldRemoveExcessAsync()
        {
            // Arrange - Add more items than limit
            for (int i = 0; i < 5; i++)
            {
                await _cacheService.AddToCacheAsync($"prune:key{i}", $"value{i}");
            }

            // Act - Prune to max 2 items
            var removedCount = await _cacheService.PruneCacheAsync(maxItems: 2);

            // Assert
            removedCount.Should().Be(3); // 5 - 2 = 3 removed
        }

        #endregion

        #region Metrics Tests

        [Fact]
        public async Task GetFromCacheAsync_OnCacheMiss_ShouldRecordMetricAsync()
        {
            // Arrange
            var key = "nonexistent:key";

            // Act
            await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            _metricsMock.Verify(
                m => m.RecordMetric("Cache_Misses", 1),
                Times.Once);
        }

        [Fact]
        public async Task GetFromCacheAsync_OnCacheHit_ShouldRecordMetricAsync()
        {
            // Arrange
            var key = "hit:key";
            await _cacheService.AddToCacheAsync(key, "value");

            // Act
            await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            _metricsMock.Verify(
                m => m.RecordMetric("Cache_Hits", 1),
                Times.Once);
        }

        #endregion

        #region Byte Caching Tests

        [Fact]
        public async Task AddBytesToCacheAsync_WithSmallData_ShouldStoreDirectlyAsync()
        {
            // Arrange
            var key = "test:bytes:small";
            var data = new byte[] { 1, 2, 3, 4, 5 };

            // Act
            await _cacheService.AddBytesToCacheAsync(key, data);

            // Assert
            _distributedCacheMock.Verify(
                c => c.SetAsync(
                    key,  // Should NOT have compressed: prefix for small data
                    It.IsAny<byte[]>(),
                    It.IsAny<DistributedCacheEntryOptions>(),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task AddBytesToCacheAsync_WithLargeData_ShouldNotCompressAsync()
        {
            // Arrange - Create data larger than 1KB threshold
            var key = "test:bytes:large";
            var data = new byte[2000]; // 2KB of data
            new Random(42).NextBytes(data);

            // Act
            await _cacheService.AddBytesToCacheAsync(key, data);

            // Assert - Raw bytes should NOT be compressed (typically already-compressed images)
            _cacheStorage.Should().ContainKey(key);
            _cacheStorage.Should().NotContainKey($"compressed:{key}");
        }

        [Fact]
        public async Task GetBytesFromCacheAsync_WithCachedData_ShouldRetrieveAsync()
        {
            // Arrange
            var key = "test:bytes:retrieve";
            var data = new byte[] { 10, 20, 30, 40, 50 };
            await _cacheService.AddBytesToCacheAsync(key, data);

            // Act
            var result = await _cacheService.GetBytesFromCacheAsync(key);

            // Assert
            result.Should().NotBeNull();
            result.Should().BeEquivalentTo(data);
        }

        [Fact]
        public async Task GetBytesFromCacheAsync_WithMissingKey_ShouldReturnNullAsync()
        {
            // Arrange
            var key = "test:bytes:nonexistent";

            // Act
            var result = await _cacheService.GetBytesFromCacheAsync(key);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task AddAndGetBytes_WithLargeData_ShouldRoundTripCorrectlyAsync()
        {
            // Arrange - Large data that will be compressed
            var key = "test:bytes:roundtrip";
            var data = new byte[5000];
            new Random(123).NextBytes(data);

            // Act
            await _cacheService.AddBytesToCacheAsync(key, data);
            var result = await _cacheService.GetBytesFromCacheAsync(key);

            // Assert
            result.Should().NotBeNull();
            result.Should().BeEquivalentTo(data);
        }

        [Fact]
        public async Task AddBytesToCacheAsync_WithCustomExpiration_ShouldStoreAsync()
        {
            // Arrange
            var key = "test:bytes:expiration";
            var data = new byte[] { 100, 200 };
            var expiration = TimeSpan.FromMinutes(15);

            // Act
            await _cacheService.AddBytesToCacheAsync(key, data, expiration);

            // Assert
            _distributedCacheMock.Verify(
                c => c.SetAsync(
                    It.IsAny<string>(),
                    It.IsAny<byte[]>(),
                    It.Is<DistributedCacheEntryOptions>(o => o.SlidingExpiration == expiration),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task AddBytesToCacheAsync_PageImageSimulation_ShouldRoundTripAsync()
        {
            // Arrange - Simulate a page image (typical manga page is 500KB-2MB)
            var key = "manga_page:123:1";
            var imageData = new byte[100000]; // 100KB simulated image
            new Random(456).NextBytes(imageData);

            // Act
            await _cacheService.AddBytesToCacheAsync(key, imageData, TimeSpan.FromMinutes(30));
            var result = await _cacheService.GetBytesFromCacheAsync(key);

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(100000);
            result.Should().BeEquivalentTo(imageData);
        }

        #endregion

        public void Dispose()
        {
            _cacheStorage.Clear();
        }
    }
}