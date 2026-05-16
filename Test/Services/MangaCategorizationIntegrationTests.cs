using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderV3API.Data.Repositories;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Models; // Added for MangaDirectoryWatcherOptions
using Hangfire;
using MassTransit;

namespace Test.Services
{
    [Trait("Category", "Integration")]
    public class MangaCategorizationIntegrationTests : IClassFixture<PostgreSqlContainerFixture>, IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private readonly ITestOutputHelper _output;
        private AppDbContext? _context;
        private IDbContextFactory<AppDbContext>? _contextFactory;
        private MangaRepository? _repository;
        private MangaFileScanner? _scanner;

        // Mocks for dependencies we don't need real versions of
        private readonly Mock<ICacheService> _mockCacheService;
        private readonly Mock<IMangaRelationshipHandler> _mockRelationshipHandler;
        private readonly Mock<IBackgroundJobClient> _mockBackgroundJobClient;
        private readonly Mock<ILogger<MangaFileScanner>> _mockScannerLogger;
        private readonly Mock<ILogger<MangaRepository>> _mockRepoLogger;
        private readonly Mock<ILogger<DatabaseQuery<Manga>>> _mockDbLogger;
        private readonly Mock<IFileProcessingService> _mockFileProcessingService;
        private readonly Mock<IFileProcessingHelper> _mockFileProcessingHelper;
        private readonly Mock<IMangaMetadataReader> _mockMetadataReader;
        private readonly Mock<IArchiveService> _mockArchiveService;
        private readonly Mock<IPublishEndpoint> _mockPublishEndpoint;
        private readonly Mock<IPendingJobService> _mockPendingJobService;

        private string _testDirectory;

        public MangaCategorizationIntegrationTests(PostgreSqlContainerFixture fixture, ITestOutputHelper output)
        {
            _fixture = fixture;
            _fixture.SetLogger(output);
            _output = output;

            _mockCacheService = new Mock<ICacheService>();
            _mockRelationshipHandler = new Mock<IMangaRelationshipHandler>();
            _mockBackgroundJobClient = new Mock<IBackgroundJobClient>();
            _mockScannerLogger = new Mock<ILogger<MangaFileScanner>>();
            _mockRepoLogger = new Mock<ILogger<MangaRepository>>();
            _mockDbLogger = new Mock<ILogger<DatabaseQuery<Manga>>>();
            _mockPublishEndpoint = new Mock<IPublishEndpoint>();

            _mockFileProcessingService = new Mock<IFileProcessingService>();
            _mockFileProcessingHelper = new Mock<IFileProcessingHelper>();
            _mockMetadataReader = new Mock<IMangaMetadataReader>();
            _mockArchiveService = new Mock<IArchiveService>();
            _mockPendingJobService = new Mock<IPendingJobService>();

            _testDirectory = Path.Combine(Path.GetTempPath(), "MangaIntegrationTests", Guid.NewGuid().ToString());
        }

        public async Task InitializeAsync()
        {
            // 1. Setup Database
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            _contextFactory = new TestDbContextFactory(options);
            _context = await _contextFactory.CreateDbContextAsync();
            await _fixture.CleanDatabaseAsync(_context);

            // 2. Setup Real Repository
            var dbQuery = new DatabaseQuery<Manga>(_contextFactory, _mockDbLogger.Object);
            _repository = new MangaRepository(
                dbQuery,
                _mockRepoLogger.Object,
                _mockCacheService.Object,
                _mockRelationshipHandler.Object,
                _mockBackgroundJobClient.Object);

            // 3. Setup File Scanner with Real Repo and Mocks
            var optionsWrapper = Options.Create(new MangaDirectoryWatcherOptions
            {
                SupportedExtensions = [".cbz", ".zip"]
            });

            // Mock FileProcessingHelper to just return paths as-is
            _mockFileProcessingHelper.Setup(h => h.NormalizePath(It.IsAny<string>())).Returns<string>(s => s);

            // Mock FileHashing to avoid reading real files
            _mockFileProcessingService.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync((string path) => "hash_" + Path.GetFileName(path)); // Deterministic hash based on name

            // Mock Thumbnail creation to return dummy
            _mockFileProcessingService.Setup(s => s.CreateThumbnailAsync(It.IsAny<string>()))
                .ReturnsAsync(new MangaReaderAPI.Data.Models.MangaPage
                {
                    ThumbnailImagePath = "dummy_thumb.jpg",
                    PageImagePath = "dummy_page.jpg",
                    PageNumber = 1
                });

            _mockFileProcessingService.Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<ArchiveContext>()))
               .ReturnsAsync(new MangaReaderAPI.Data.Models.MangaPage
               {
                   ThumbnailImagePath = "dummy_context_thumb.jpg",
                   PageImagePath = "dummy_context_page.jpg",
                   PageNumber = 1
               });

            _scanner = new MangaFileScanner(
                _repository,
                _mockScannerLogger.Object,
                optionsWrapper,
                _mockFileProcessingService.Object,
                _mockFileProcessingHelper.Object,
                _mockMetadataReader.Object,
                _mockArchiveService.Object,
                _mockPublishEndpoint.Object,
                _mockPendingJobService.Object,
                CreateDefaultConfigMock().Object
            );

            Directory.CreateDirectory(_testDirectory);
        }

        public async Task DisposeAsync()
        {
            if (_context != null) await _context.DisposeAsync();
            if (Directory.Exists(_testDirectory))
            {
                try { Directory.Delete(_testDirectory, true); } catch { }
            }
        }

        private static Mock<ISystemConfigService> CreateDefaultConfigMock()
        {
            var mock = new Mock<ISystemConfigService>();
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<int>())).Returns((string _, int def) => def);
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<bool>())).Returns((string _, bool def) => def);
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<string>())).Returns((string _, string def) => def);
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<double>())).Returns((string _, double def) => def);
            return mock;
        }

        private string CreateTestFile(string relativePath)
        {
            var fullPath = Path.Combine(_testDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            File.WriteAllText(fullPath, "dummy content");
            return fullPath;
        }

        [Fact]
        public async Task ScanDirectory_ShouldCreateCategoriesInDatabase_WhenScanningNestedFolders()
        {
            // Arrange
            // Structure: _testDirectory/Category1/SubCategory/manga.cbz
            var folderName1 = "Category1";
            var folderName2 = "SubCategory";
            var fileName = "manga.cbz";

            var filePath = CreateTestFile(Path.Combine(folderName1, folderName2, fileName));

            // Act
            // Pass _testDirectory as the scan root. 
            // The scanner calculates relative path from root: "Category1/SubCategory"
            await _scanner!.ScanDirectoryAsync(_testDirectory);

            // Assert
            // 1. Verify Category1 exists
            using var assertionsContext = await _contextFactory!.CreateDbContextAsync();

            var cat1 = await assertionsContext.Categories.FirstOrDefaultAsync(c => c.CategoryName == folderName1);
            cat1.Should().NotBeNull();
            cat1!.ParentCategoryId.Should().BeNull();

            // 2. Verify SubCategory exists and has parent Category1
            var cat2 = await assertionsContext.Categories.FirstOrDefaultAsync(c => c.CategoryName == folderName2);
            cat2.Should().NotBeNull();
            cat2!.ParentCategoryId.Should().Be(cat1.CategoryId);

            // 3. Verify Manga exists and is linked to SubCategory
            var manga = await assertionsContext.Mangas.FirstOrDefaultAsync(m => m.Title == "manga");
            manga.Should().NotBeNull();
            manga!.CategoryId.Should().Be(cat2.CategoryId);

            // 4. Verify Retrieval via Repository (End-to-End Verification)
            // Verify GetAllCategoriesAsync returns the correct structure
            var allCategories = await _repository.GetAllCategoriesAsync();
            var catDto1 = allCategories.FirstOrDefault(c => c.CategoryName == folderName1);
            catDto1.Should().NotBeNull();
            catDto1!.SubCategories.Should().Contain(sc => sc.CategoryName == folderName2);

            // 5. Verify Search by Category
            // Search for the manga using the subcategory ID
            var searchRequest = new MangaReaderAPI.Data.Models.DTO.AdvancedSearchRequest
            {
                CategoryIds = new List<int> { cat2.CategoryId }
            };

            var searchResult = await _repository.AdvancedSearchAsync(searchRequest);
            searchResult.Items.Should().Contain(m => m.MangaId == manga.MangaId);
            searchResult.TotalCount.Should().Be(1);
        }

        [Fact]
        public async Task ScanDirectory_ShouldHandleDuplicateCategoryNames_InDifferentBranches()
        {
            // Arrange
            // Create: Root/Romance/Fantasy/manga1.cbz
            // Create: Root/Action/Fantasy/manga2.cbz
            var file1 = CreateTestFile(Path.Combine("Romance", "Fantasy", "manga1.cbz"));
            var file2 = CreateTestFile(Path.Combine("Action", "Fantasy", "manga2.cbz"));

            // Act
            await _scanner!.ScanDirectoryAsync(_testDirectory);

            // Assert
            using var context = await _contextFactory!.CreateDbContextAsync();
            var categories = await context.Categories.ToListAsync();

            // Should have 4 categories: Romance, Action, Fantasy (child of Romance), Fantasy (child of Action)
            categories.Should().HaveCount(4);

            var romance = categories.FirstOrDefault(c => c.CategoryName == "Romance");
            var action = categories.FirstOrDefault(c => c.CategoryName == "Action");

            romance.Should().NotBeNull();
            action.Should().NotBeNull();

            var fantasyRomance = categories.FirstOrDefault(c => c.CategoryName == "Fantasy" && c.ParentCategoryId == romance!.CategoryId);
            var fantasyAction = categories.FirstOrDefault(c => c.CategoryName == "Fantasy" && c.ParentCategoryId == action!.CategoryId);

            fantasyRomance.Should().NotBeNull();
            fantasyAction.Should().NotBeNull();
            fantasyRomance!.CategoryId.Should().NotBe(fantasyAction!.CategoryId);

            // Verify Mangas attached correctly
            var manga1 = await context.Mangas.FirstOrDefaultAsync(m => m.Title == "manga1");
            manga1!.CategoryId.Should().Be(fantasyRomance.CategoryId);

            var manga2 = await context.Mangas.FirstOrDefaultAsync(m => m.Title == "manga2");
            manga2!.CategoryId.Should().Be(fantasyAction.CategoryId);
        }

        [Fact]
        public async Task ScanDirectory_ShouldHandleFiles_InRoot_WithNoCategory()
        {
            // Arrange
            // Create: Root/root_manga.cbz
            var file = CreateTestFile("root_manga.cbz");

            // Act
            await _scanner!.ScanDirectoryAsync(_testDirectory);

            // Assert
            using var context = await _contextFactory!.CreateDbContextAsync();

            var manga = await context.Mangas.FirstOrDefaultAsync(m => m.Title == "root_manga");
            manga.Should().NotBeNull();
            manga!.CategoryId.Should().BeNull();
        }
    }
}
