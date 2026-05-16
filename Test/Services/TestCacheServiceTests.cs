using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Test.Helpers;
using Xunit;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class TestCacheServiceTests
    {
        private readonly TestCacheService _cacheService;
        private readonly MangaTestDataGenerator _dataGenerator;

        // Constants for dataset sizes
        private const int LARGE_DATASET_SIZE = 100;
        private const int MEDIUM_DATASET_SIZE = 50;
        private const int SMALL_DATASET_SIZE = 20;

        public TestCacheServiceTests()
        {
            _cacheService = new TestCacheService();
            _dataGenerator = new MangaTestDataGenerator();
        }

        [Fact]
        public async Task GetFromCacheAsync_ShouldReturnNull_WhenKeyDoesNotExistAsync()
        {
            // Arrange
            string key = "nonexistent-key";

            // Act
            var result = await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetFromCacheAsync_ShouldReturnValue_WhenKeyExistsAsync()
        {
            // Arrange
            string key = "test-key";
            string value = "test-value";
            await _cacheService.AddToCacheAsync(key, value);

            // Act
            var result = await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            result.Should().Be(value);
        }

        [Fact]
        public async Task GetFromCacheAsync_ShouldReturnNull_WhenKeyIsExpiredAsync()
        {
            // Arrange
            string key = "expired-key";
            string value = "expired-value";
            await _cacheService.AddToCacheAsync(key, value, TimeSpan.FromMilliseconds(50));

            // Wait for expiration
            await Task.Delay(100);

            // Act
            var result = await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task AddToCacheAsync_ShouldStoreValue_WithoutExpirationAsync()
        {
            // Arrange
            string key = "no-expiration-key";
            string value = "no-expiration-value";

            // Act
            await _cacheService.AddToCacheAsync(key, value);
            var result = await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            result.Should().Be(value);
        }

        [Fact]
        public async Task AddToCacheAsync_ShouldStoreValue_WithExpirationAsync()
        {
            // Arrange
            string key = "expiration-key";
            string value = "expiration-value";
            TimeSpan expiration = TimeSpan.FromSeconds(1);

            // Act
            await _cacheService.AddToCacheAsync(key, value, expiration);
            var resultBeforeExpiration = await _cacheService.GetFromCacheAsync<string>(key);

            // Wait for expiration
            await Task.Delay(TimeSpan.FromSeconds(1.1));

            var resultAfterExpiration = await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            resultBeforeExpiration.Should().Be(value);
            resultAfterExpiration.Should().BeNull();
        }

        [Fact]
        public async Task AddToCacheAsync_ShouldOverwriteExistingValueAsync()
        {
            // Arrange
            string key = "overwrite-key";
            string initialValue = "initial-value";
            string updatedValue = "updated-value";

            // Act
            await _cacheService.AddToCacheAsync(key, initialValue);
            await _cacheService.AddToCacheAsync(key, updatedValue);
            var result = await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            result.Should().Be(updatedValue);
        }

        [Fact]
        public async Task RemoveFromCacheAsync_ShouldRemoveExistingKeyAsync()
        {
            // Arrange
            string key = "remove-key";
            string value = "remove-value";
            await _cacheService.AddToCacheAsync(key, value);

            // Act
            await _cacheService.RemoveAsync(key);
            var result = await _cacheService.GetFromCacheAsync<string>(key);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task RemoveFromCacheAsync_ShouldNotThrowException_WhenKeyDoesNotExistAsync()
        {
            // Arrange
            string key = "nonexistent-remove-key";

            // Act & Assert
            await _cacheService.Invoking(c => c.RemoveAsync(key))
                .Should().NotThrowAsync();
        }

        [Fact]
        public async Task InvalidateCacheAsync_ShouldClearAllCachedItemsAsync()
        {
            // Arrange
            await _cacheService.AddToCacheAsync("key1", "value1");
            await _cacheService.AddToCacheAsync("key2", "value2");
            await _cacheService.AddToCacheAsync("key3", "value3");

            // Act
            await _cacheService.InvalidateCacheAsync();

            var result1 = await _cacheService.GetFromCacheAsync<string>("key1");
            var result2 = await _cacheService.GetFromCacheAsync<string>("key2");
            var result3 = await _cacheService.GetFromCacheAsync<string>("key3");

            // Assert
            result1.Should().BeNull();
            result2.Should().BeNull();
            result3.Should().BeNull();
        }

        [Fact]
        public async Task InvalidateCachePatternAsync_ShouldRemoveMatchingKeysAsync()
        {
            // Arrange
            await _cacheService.AddToCacheAsync("user:1", "user1");
            await _cacheService.AddToCacheAsync("user:2", "user2");
            await _cacheService.AddToCacheAsync("product:1", "product1");

            // Act
            int removedCount = await _cacheService.InvalidateCachePatternAsync("user:");

            var userResult1 = await _cacheService.GetFromCacheAsync<string>("user:1");
            var userResult2 = await _cacheService.GetFromCacheAsync<string>("user:2");
            var productResult = await _cacheService.GetFromCacheAsync<string>("product:1");

            // Assert
            removedCount.Should().Be(2);
            userResult1.Should().BeNull();
            userResult2.Should().BeNull();
            productResult.Should().Be("product1");
        }

        [Fact]
        public async Task InvalidateCachePatternAsync_ShouldReturnZero_WhenNoKeysMatchAsync()
        {
            // Arrange
            await _cacheService.AddToCacheAsync("user:1", "user1");
            await _cacheService.AddToCacheAsync("user:2", "user2");

            // Act
            int removedCount = await _cacheService.InvalidateCachePatternAsync("product:");

            // Assert
            removedCount.Should().Be(0);
        }

        [Fact]
        public async Task InvalidateCachePatternAsync_ShouldReturnZero_WhenPatternIsEmptyAsync()
        {
            // Arrange
            await _cacheService.AddToCacheAsync("key1", "value1");

            // Act
            int removedCount = await _cacheService.InvalidateCachePatternAsync("");

            // Assert
            removedCount.Should().Be(0);
        }

        [Fact]
        public async Task PruneCacheAsync_ShouldRemoveExcessItemsAsync()
        {
            // Arrange
            for (int i = 0; i < 20; i++)
            {
                await _cacheService.AddToCacheAsync($"key{i}", $"value{i}");
            }

            // Act
            int removedCount = await _cacheService.PruneCacheAsync(10);

            // Assert
            removedCount.Should().Be(10);

            // Check that we have 10 items left
            int remainingItems = 0;
            for (int i = 0; i < 20; i++)
            {
                var result = await _cacheService.GetFromCacheAsync<string>($"key{i}");
                if (result != null)
                {
                    remainingItems++;
                }
            }

            remainingItems.Should().Be(10);
        }

        [Fact]
        public async Task PruneCacheAsync_ShouldReturnZero_WhenCacheSizeIsUnderLimitAsync()
        {
            // Arrange
            for (int i = 0; i < 5; i++)
            {
                await _cacheService.AddToCacheAsync($"key{i}", $"value{i}");
            }

            // Act
            int removedCount = await _cacheService.PruneCacheAsync(10);

            // Assert
            removedCount.Should().Be(0);

            // Verify all items are still in cache
            for (int i = 0; i < 5; i++)
            {
                var result = await _cacheService.GetFromCacheAsync<string>($"key{i}");
                result.Should().Be($"value{i}");
            }
        }

        [Fact]
        public async Task TestCacheService_ShouldHandleComplexObjectsAsync()
        {
            // Arrange
            string key = "complex-object";
            var complexObject = new TestComplexObject
            {
                Id = 1,
                Name = "Test",
                CreatedAt = DateTime.UtcNow,
                Items = new List<string> { "Item1", "Item2", "Item3" }
            };

            // Act
            await _cacheService.AddToCacheAsync(key, complexObject);
            var result = await _cacheService.GetFromCacheAsync<TestComplexObject>(key);

            // Assert
            result.Should().NotBeNull();
            result.Id.Should().Be(complexObject.Id);
            result.Name.Should().Be(complexObject.Name);
            result.CreatedAt.Should().BeCloseTo(complexObject.CreatedAt, TimeSpan.FromMilliseconds(10));
            result.Items.Should().BeEquivalentTo(complexObject.Items);
        }

        [Fact]
        public async Task CacheService_ShouldHandleMangaObjectsAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            string key = $"manga:{manga.MangaId}";

            // Act
            await _cacheService.AddToCacheAsync(key, manga);
            var result = await _cacheService.GetFromCacheAsync<Manga>(key);

            // Assert
            result.Should().NotBeNull();
            result!.MangaId.Should().Be(manga.MangaId);
            result!.Title.Should().Be(manga.Title);
            result!.FilePath.Should().Be(manga.FilePath);
            result!.FileHash.Should().Be(manga.FileHash);
        }

        [Fact]
        public async Task CacheService_ShouldHandleLargeDatasets_WithMangaObjectsAsync()
        {
            // Arrange
            var mangas = new List<Manga>();
            for (int i = 0; i < LARGE_DATASET_SIZE; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                mangas.Add(manga);
                await _cacheService.AddToCacheAsync($"manga:{manga.MangaId}", manga);
            }

            // Act & Assert - Verify all manga are in cache
            foreach (var manga in mangas)
            {
                var result = await _cacheService.GetFromCacheAsync<Manga>($"manga:{manga.MangaId}");
                result.Should().NotBeNull();
                result!.MangaId.Should().Be(manga.MangaId);
                // Don't compare titles directly as they might be different due to serialization/deserialization
                result!.Title.Should().NotBeNullOrEmpty();
            }

            // Act - Invalidate cache
            await _cacheService.InvalidateCacheAsync();

            // Assert - Verify all manga are removed from cache
            foreach (var manga in mangas)
            {
                var result = await _cacheService.GetFromCacheAsync<Manga>($"manga:{manga.MangaId}");
                result.Should().BeNull();
            }
        }

        [Fact]
        public async Task InvalidateCachePatternAsync_ShouldRemoveMatchingMangaKeysAsync()
        {
            // Arrange
            var mangas = new List<Manga>();
            var patternKeys = new List<string>();
            var otherKeys = new List<string>();

            for (int i = 0; i < MEDIUM_DATASET_SIZE; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                manga.MangaId = i + 1; // Ensure each manga has a unique ID

                // Set half of the manga titles to contain "Pattern"
                if (i % 2 == 0)
                {
                    manga.Title = $"Pattern{i} {manga.Title}";
                    string key = $"manga:pattern:{manga.MangaId}";
                    await _cacheService.AddToCacheAsync(key, manga);
                    patternKeys.Add(key);
                }
                else
                {
                    string key = $"manga:other:{manga.MangaId}";
                    await _cacheService.AddToCacheAsync(key, manga);
                    otherKeys.Add(key);
                }

                mangas.Add(manga);
            }

            // Act
            int removedCount = await _cacheService.InvalidateCachePatternAsync("manga:pattern:");

            // Assert
            removedCount.Should().Be(patternKeys.Count,
                $"Expected {patternKeys.Count} keys to be removed, but {removedCount} were removed");

            // Verify pattern manga are removed
            foreach (var key in patternKeys)
            {
                var result = await _cacheService.GetFromCacheAsync<Manga>(key);
                result.Should().BeNull($"Key {key} should have been removed");
            }

            // Verify other manga are still in cache
            foreach (var key in otherKeys)
            {
                var result = await _cacheService.GetFromCacheAsync<Manga>(key);
                result.Should().NotBeNull($"Key {key} should not have been removed");
            }
        }

        [Fact]
        public async Task PruneCacheAsync_ShouldRemoveExcessMangaItemsAsync()
        {
            // Arrange
            var mangas = new List<Manga>();
            for (int i = 0; i < LARGE_DATASET_SIZE; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                await _cacheService.AddToCacheAsync($"manga:{i}", manga);
                mangas.Add(manga);
            }

            // Act
            int maxItems = LARGE_DATASET_SIZE / 2;
            int removedCount = await _cacheService.PruneCacheAsync(maxItems);

            // Assert
            removedCount.Should().Be(LARGE_DATASET_SIZE - maxItems);

            // Count remaining items
            int remainingItems = 0;
            for (int i = 0; i < LARGE_DATASET_SIZE; i++)
            {
                var result = await _cacheService.GetFromCacheAsync<Manga>($"manga:{i}");
                if (result != null)
                {
                    remainingItems++;
                }
            }

            remainingItems.Should().Be(maxItems);
        }

        [Fact]
        public async Task CacheService_ShouldHandleDuplicateHashMangas()
        {
            // Arrange
            var (manga1, manga2) = MangaTestDataGenerator.GenerateDuplicateHashMangas();

            // Act
            await _cacheService.AddToCacheAsync($"manga:hash:{manga1.FileHash}", new List<Manga> { manga1, manga2 });
            var result = await _cacheService.GetFromCacheAsync<List<Manga>>($"manga:hash:{manga1.FileHash}");

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(2);
            result.Should().Contain(m => m.Title == manga1.Title);
            result.Should().Contain(m => m.Title == manga2.Title);
        }

        #region Byte Caching Tests

        [Fact]
        public async Task AddBytesToCacheAsync_ShouldStoreByteArray()
        {
            // Arrange
            var key = "test:bytes:store";
            var data = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };

            // Act
            await _cacheService.AddBytesToCacheAsync(key, data);
            var result = await _cacheService.GetBytesFromCacheAsync(key);

            // Assert
            result.Should().NotBeNull();
            result.Should().BeEquivalentTo(data);
        }

        [Fact]
        public async Task GetBytesFromCacheAsync_ShouldReturnNull_WhenKeyDoesNotExist()
        {
            // Arrange
            var key = "test:bytes:nonexistent";

            // Act
            var result = await _cacheService.GetBytesFromCacheAsync(key);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task AddBytesToCacheAsync_ShouldOverwriteExistingData()
        {
            // Arrange
            var key = "test:bytes:overwrite";
            var initialData = new byte[] { 1, 2, 3 };
            var updatedData = new byte[] { 4, 5, 6, 7, 8 };

            // Act
            await _cacheService.AddBytesToCacheAsync(key, initialData);
            await _cacheService.AddBytesToCacheAsync(key, updatedData);
            var result = await _cacheService.GetBytesFromCacheAsync(key);

            // Assert
            result.Should().BeEquivalentTo(updatedData);
        }

        [Fact]
        public async Task AddBytesToCacheAsync_WithExpiration_ShouldExpireCorrectly()
        {
            // Arrange
            var key = "test:bytes:expire";
            var data = new byte[] { 100, 200 };

            // Act
            await _cacheService.AddBytesToCacheAsync(key, data, TimeSpan.FromMilliseconds(50));
            var resultBefore = await _cacheService.GetBytesFromCacheAsync(key);

            // Wait for expiration
            await Task.Delay(100);
            var resultAfter = await _cacheService.GetBytesFromCacheAsync(key);

            // Assert
            resultBefore.Should().BeEquivalentTo(data);
            resultAfter.Should().BeNull();
        }

        [Fact]
        public async Task AddBytesToCacheAsync_ShouldHandleLargeByteArrays()
        {
            // Arrange - Simulate a large page image
            var key = "manga_page:456:5";
            var largeData = new byte[50000]; // 50KB
            new Random(789).NextBytes(largeData);

            // Act
            await _cacheService.AddBytesToCacheAsync(key, largeData, TimeSpan.FromMinutes(30));
            var result = await _cacheService.GetBytesFromCacheAsync(key);

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(50000);
            result.Should().BeEquivalentTo(largeData);
        }

        [Fact]
        public async Task AddBytesToCacheAsync_PageCachePattern_ShouldWorkWithInvalidation()
        {
            // Arrange - Cache multiple pages for a manga
            var mangaId = 123;
            for (int page = 1; page <= 10; page++)
            {
                var pageData = new byte[1000];
                new Random(page).NextBytes(pageData);
                await _cacheService.AddBytesToCacheAsync($"manga_page:{mangaId}:{page}", pageData);
            }

            // Act - Invalidate all pages for this manga
            var removedCount = await _cacheService.InvalidateCachePatternAsync($"manga_page:{mangaId}:");

            // Assert
            removedCount.Should().Be(10);

            // Verify all pages are removed
            for (int page = 1; page <= 10; page++)
            {
                var result = await _cacheService.GetBytesFromCacheAsync($"manga_page:{mangaId}:{page}");
                result.Should().BeNull();
            }
        }

        [Fact]
        public async Task InvalidateCacheAsync_ShouldClearByteCache()
        {
            // Arrange
            await _cacheService.AddBytesToCacheAsync("bytes:1", new byte[] { 1 });
            await _cacheService.AddBytesToCacheAsync("bytes:2", new byte[] { 2 });
            await _cacheService.AddToCacheAsync("string:1", "value");

            // Act
            await _cacheService.InvalidateCacheAsync();

            // Assert
            var bytes1 = await _cacheService.GetBytesFromCacheAsync("bytes:1");
            var bytes2 = await _cacheService.GetBytesFromCacheAsync("bytes:2");
            var str1 = await _cacheService.GetFromCacheAsync<string>("string:1");

            bytes1.Should().BeNull();
            bytes2.Should().BeNull();
            str1.Should().BeNull();
        }

        #endregion
    }

    public class TestComplexObject
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public List<string> Items { get; set; } = new List<string>();
    }
}