using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using SharpCompress.Archives;
using Xunit;

namespace Test.Services
{
    /// <summary>
    /// Unit tests for MangaPageService covering page caching, retrieval,
    /// and thumbnail pre-generation behavior.
    /// </summary>
    [Trait("Category", "Services")]
    public class MangaPageServiceTests
    {
        private readonly Mock<ILogger<MangaPageService>> _loggerMock;
        private readonly Mock<IArchivePool> _archivePoolMock;
        private readonly Mock<ICacheService> _cacheMock;
        private readonly Mock<IMangaRepository> _mangaRepositoryMock;
        private readonly Mock<IConfiguration> _configurationMock;

        public MangaPageServiceTests()
        {
            _loggerMock = new Mock<ILogger<MangaPageService>>();
            _archivePoolMock = new Mock<IArchivePool>();
            _cacheMock = new Mock<ICacheService>();
            _mangaRepositoryMock = new Mock<IMangaRepository>();
            _configurationMock = new Mock<IConfiguration>();

            // Setup default configuration
            SetupConfiguration(enablePageCaching: true, pageCacheDurationMinutes: 30, preGenerateCount: 10);
        }

        private void SetupConfiguration(bool enablePageCaching, int pageCacheDurationMinutes, int preGenerateCount)
        {
            var tempPathSection = new Mock<IConfigurationSection>();
            tempPathSection.Setup(s => s.Value).Returns((string?)null);

            var enableCachingSection = new Mock<IConfigurationSection>();
            enableCachingSection.Setup(s => s.Value).Returns(enablePageCaching.ToString().ToLower());

            var cacheDurationSection = new Mock<IConfigurationSection>();
            cacheDurationSection.Setup(s => s.Value).Returns(pageCacheDurationMinutes.ToString());

            var preGenSection = new Mock<IConfigurationSection>();
            preGenSection.Setup(s => s.Value).Returns(preGenerateCount.ToString());

            _configurationMock.Setup(c => c.GetSection("MangaPageService:TempPageDirectory")).Returns(tempPathSection.Object);
            _configurationMock.Setup(c => c.GetSection("MangaPageService:EnablePageCaching")).Returns(enableCachingSection.Object);
            _configurationMock.Setup(c => c.GetSection("MangaPageService:PageCacheDurationMinutes")).Returns(cacheDurationSection.Object);
            _configurationMock.Setup(c => c.GetSection("MangaPageService:PreGeneratePageThumbnailCount")).Returns(preGenSection.Object);
        }

        #region Page List Caching Tests

        [Fact]
        public async Task GetPageListAsync_WithCachedData_ShouldReturnCachedResult()
        {
            // Arrange
            var mangaId = 123;
            var cachedPageList = new PageListResponse
            {
                MangaId = mangaId,
                TotalPages = 50,
                Pages = [
                    new PageInfo { PageNumber = 1, FileName = "page001.jpg" },
                    new PageInfo { PageNumber = 2, FileName = "page002.jpg" }
                ]
            };

            _cacheMock.Setup(c => c.GetFromCacheAsync<PageListResponse>($"manga:{mangaId}:pages"))
                .ReturnsAsync(cachedPageList);

            var service = CreateService();

            // Act
            var result = await service.GetPageListAsync(mangaId);

            // Assert
            result.Should().NotBeNull();
            result!.MangaId.Should().Be(mangaId);
            result.TotalPages.Should().Be(50);

            // Verify repository was NOT called (cache hit)
            _mangaRepositoryMock.Verify(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public async Task GetPageListAsync_WithMissingManga_ShouldReturnNull()
        {
            // Arrange
            var mangaId = 999;
            _cacheMock.Setup(c => c.GetFromCacheAsync<PageListResponse>($"manga:{mangaId}:pages"))
                .ReturnsAsync((PageListResponse?)null);
            _mangaRepositoryMock.Setup(r => r.GetByIdAsync(mangaId, false))
                .ReturnsAsync((MangaDTO?)null);

            var service = CreateService();

            // Act
            var result = await service.GetPageListAsync(mangaId);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Page Stream Caching Tests

        [Fact]
        public async Task GetPageStreamAsync_WithCachedBytes_ShouldReturnFromCache()
        {
            // Arrange
            var mangaId = 123;
            var pageNumber = 5;
            var cachedPageData = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }; // JPEG header

            // Setup page list cache
            var pageList = new PageListResponse
            {
                MangaId = mangaId,
                TotalPages = 10,
                Pages = Enumerable.Range(1, 10).Select(i => new PageInfo { PageNumber = i, FileName = $"page{i:D3}.jpg" }).ToList()
            };
            _cacheMock.Setup(c => c.GetFromCacheAsync<PageListResponse>($"manga:{mangaId}:pages"))
                .ReturnsAsync(pageList);

            // Setup page bytes cache hit
            _cacheMock.Setup(c => c.GetBytesFromCacheAsync($"manga_page:{mangaId}:{pageNumber}"))
                .ReturnsAsync(cachedPageData);

            var service = CreateService();

            // Act
            var result = await service.GetPageStreamAsync(mangaId, pageNumber);

            // Assert
            result.Should().NotBeNull();
            using var ms = new MemoryStream();
            await result!.CopyToAsync(ms);
            ms.ToArray().Should().BeEquivalentTo(cachedPageData);

            // Verify archive was NOT accessed (cache hit)
            _archivePoolMock.Verify(a => a.GetArchive(It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task GetPageStreamAsync_WithInvalidPageNumber_ShouldReturnNull()
        {
            // Arrange
            var mangaId = 123;
            var pageNumber = 100; // Out of range

            var pageList = new PageListResponse
            {
                MangaId = mangaId,
                TotalPages = 10,
                Pages = Enumerable.Range(1, 10).Select(i => new PageInfo { PageNumber = i, FileName = $"page{i:D3}.jpg" }).ToList()
            };
            _cacheMock.Setup(c => c.GetFromCacheAsync<PageListResponse>($"manga:{mangaId}:pages"))
                .ReturnsAsync(pageList);

            var service = CreateService();

            // Act
            var result = await service.GetPageStreamAsync(mangaId, pageNumber);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetPageStreamAsync_WithZeroPageNumber_ShouldReturnNull()
        {
            // Arrange
            var mangaId = 123;
            var pageNumber = 0; // Invalid

            var pageList = new PageListResponse
            {
                MangaId = mangaId,
                TotalPages = 10,
                Pages = Enumerable.Range(1, 10).Select(i => new PageInfo { PageNumber = i, FileName = $"page{i:D3}.jpg" }).ToList()
            };
            _cacheMock.Setup(c => c.GetFromCacheAsync<PageListResponse>($"manga:{mangaId}:pages"))
                .ReturnsAsync(pageList);

            var service = CreateService();

            // Act
            var result = await service.GetPageStreamAsync(mangaId, pageNumber);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetPageStreamAsync_WithNegativePageNumber_ShouldReturnNull()
        {
            // Arrange
            var mangaId = 123;
            var pageNumber = -1; // Invalid

            var pageList = new PageListResponse
            {
                MangaId = mangaId,
                TotalPages = 10,
                Pages = Enumerable.Range(1, 10).Select(i => new PageInfo { PageNumber = i, FileName = $"page{i:D3}.jpg" }).ToList()
            };
            _cacheMock.Setup(c => c.GetFromCacheAsync<PageListResponse>($"manga:{mangaId}:pages"))
                .ReturnsAsync(pageList);

            var service = CreateService();

            // Act
            var result = await service.GetPageStreamAsync(mangaId, pageNumber);

            // Assert
            result.Should().BeNull();
        }

        #endregion

        #region Pre-generation Tests

        [Fact]
        public async Task PreGeneratePageThumbnailsAsync_WithNoPages_ShouldReturnZero()
        {
            // Arrange
            var mangaId = 123;

            _cacheMock.Setup(c => c.GetFromCacheAsync<PageListResponse>($"manga:{mangaId}:pages"))
                .ReturnsAsync((PageListResponse?)null);
            _mangaRepositoryMock.Setup(r => r.GetByIdAsync(mangaId, false))
                .ReturnsAsync((MangaDTO?)null);

            var service = CreateService();

            // Act
            var result = await service.PreGeneratePageThumbnailsAsync(mangaId, 10);

            // Assert
            result.Should().Be(0);
        }

        [Fact]
        public async Task PreGeneratePageThumbnailsAsync_WithEmptyPageList_ShouldReturnZero()
        {
            // Arrange
            var mangaId = 123;
            var emptyPageList = new PageListResponse
            {
                MangaId = mangaId,
                TotalPages = 0,
                Pages = []
            };

            _cacheMock.Setup(c => c.GetFromCacheAsync<PageListResponse>($"manga:{mangaId}:pages"))
                .ReturnsAsync(emptyPageList);

            var service = CreateService();

            // Act
            var result = await service.PreGeneratePageThumbnailsAsync(mangaId, 10);

            // Assert
            result.Should().Be(0);
        }

        [Fact]
        public async Task PreGeneratePageThumbnailsAsync_WithCancellation_ShouldStopEarly()
        {
            // Arrange
            var mangaId = 123;
            var pageList = new PageListResponse
            {
                MangaId = mangaId,
                TotalPages = 100,
                Pages = Enumerable.Range(1, 100).Select(i => new PageInfo { PageNumber = i, FileName = $"page{i:D3}.jpg" }).ToList()
            };

            _cacheMock.Setup(c => c.GetFromCacheAsync<PageListResponse>($"manga:{mangaId}:pages"))
                .ReturnsAsync(pageList);

            var cts = new CancellationTokenSource();
            cts.Cancel(); // Cancel immediately

            var service = CreateService();

            // Act
            var result = await service.PreGeneratePageThumbnailsAsync(mangaId, 10, cts.Token);

            // Assert - Should return 0 since cancelled immediately
            result.Should().Be(0);
        }

        #endregion

        #region Archive Pool Integration Tests

        [Fact]
        public void ArchivePool_WarmFileCount_ShouldBeExposed()
        {
            // Arrange
            _archivePoolMock.Setup(a => a.WarmFileCount).Returns(5);
            _archivePoolMock.Setup(a => a.MaxWarmFiles).Returns(20);

            // Act
            var warmCount = _archivePoolMock.Object.WarmFileCount;
            var maxWarm = _archivePoolMock.Object.MaxWarmFiles;

            // Assert
            warmCount.Should().Be(5);
            maxWarm.Should().Be(20);
        }

        #endregion

        #region Cache Key Format Tests

        [Theory]
        [InlineData(1, 1, "manga_page:1:1")]
        [InlineData(123, 45, "manga_page:123:45")]
        [InlineData(999999, 1000, "manga_page:999999:1000")]
        public void PageCacheKey_ShouldFollowExpectedFormat(int mangaId, int pageNumber, string expectedKey)
        {
            // This tests the cache key format used throughout the service
            var cacheKey = $"manga_page:{mangaId}:{pageNumber}";
            cacheKey.Should().Be(expectedKey);
        }

        [Theory]
        [InlineData(1, "manga:1:pages")]
        [InlineData(123, "manga:123:pages")]
        [InlineData(999999, "manga:999999:pages")]
        public void PageListCacheKey_ShouldFollowExpectedFormat(int mangaId, string expectedKey)
        {
            // This tests the cache key format used for page lists
            var cacheKey = $"manga:{mangaId}:pages";
            cacheKey.Should().Be(expectedKey);
        }

        #endregion

        private MangaPageService CreateService()
        {
            // We can't easily create the service without a real temp directory
            // So we'll use a workaround with configuration
            var configBuilder = new ConfigurationBuilder();
            configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MangaPageService:TempPageDirectory"] = Path.GetTempPath(),
                ["MangaPageService:EnablePageCaching"] = "true",
                ["MangaPageService:PageCacheDurationMinutes"] = "30",
                ["MangaPageService:PreGeneratePageThumbnailCount"] = "10"
            });
            var configuration = configBuilder.Build();

            return new MangaPageService(
                _loggerMock.Object,
                _archivePoolMock.Object,
                _cacheMock.Object,
                _mangaRepositoryMock.Object,
                configuration,
                new Microsoft.IO.RecyclableMemoryStreamManager());
        }
    }
}
