using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderV3API.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration.Repositories;

[Collection("PostgreSqlContainer")]
[Trait("Category", "Integration")]
[Trait("Category", "Repository")]
public class MaintenanceRepositoryTests : IAsyncLifetime
{
    private readonly PostgreSqlContainerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private AppDbContext _context = null!;
    private MaintenanceRepository _repository = null!;

    public MaintenanceRepositoryTests(PostgreSqlContainerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
        _fixture.SetLogger(output);
    }

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
            .Options;

        _context = new AppDbContext(options);
        await _context.Database.EnsureCreatedAsync();

        // Clean all data using same approach as DatabaseHelper.ClearAllData
        await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await _context.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL DEFERRED;");
        await _context.Database.ExecuteSqlRawAsync(@"
            TRUNCATE TABLE
            ""MangaMagazines"", ""MangaEvents"", ""MangaGroups"", ""MangaSeries"", ""MangaArtists"", ""MangaAuthors"", ""MangaTags"",
            ""MangaCharacters"", ""MangaChapterLinks"", ""MangaChapterGroups"", ""MangaSources"",
            ""UserReadingSessions"", ""UserReadingProgress"", ""UserMangaRatings"",
            ""Favorites"", ""FavoriteCategories"", ""MangaPages"", ""PendingJobs"", ""JobHistory"",
            ""Mangas"", ""Tags"", ""Authors"", ""Artists"", ""Series"", ""Groups"", ""Events"", ""Magazines"", ""Characters"",
            ""Categories""
            RESTART IDENTITY CASCADE;");
        await _context.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE;");
        await transaction.CommitAsync();

        // Create the repository with mocked dependencies
        var dbQuery = CreateMockDbQuery(_context);
        var logger = new Mock<ILogger<MaintenanceRepository>>();
        var jobHistoryService = new Mock<IJobHistoryService>();
        var fileOptions = Options.Create(new FileProcessingOptions
        {
            ThumbnailDirectory = Path.Combine(Path.GetTempPath(), "maint_test_thumbs"),
            MangaFolderDirectory = Path.Combine(Path.GetTempPath(), "maint_test_manga")
        });

        _repository = new MaintenanceRepository(dbQuery.Object, logger.Object, jobHistoryService.Object, fileOptions);
    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
    }

    #region Summary Tests

    [Fact]
    public async Task GetMaintenanceSummaryAsync_EmptyDatabase_ReturnsZeroCounts()
    {
        // Act
        var summary = await _repository.GetMaintenanceSummaryAsync();

        // Assert
        summary.Should().NotBeNull();
        summary.TotalManga.Should().Be(0);
        summary.EmptyCategories.Should().Be(0);
        summary.CategoriesWithBrokenParent.Should().Be(0);
    }

    [Fact]
    public async Task GetMaintenanceSummaryAsync_WithData_ReturnsCorrectTotalManga()
    {
        // Arrange
        await SeedManga(3);

        // Act
        var summary = await _repository.GetMaintenanceSummaryAsync();

        // Assert
        summary.TotalManga.Should().Be(3);
    }

    [Fact]
    public async Task GetMaintenanceSummaryAsync_WithEmptyCategories_CountsCorrectly()
    {
        // Arrange
        _context.Categories.Add(new Category { CategoryName = "Empty1" });
        _context.Categories.Add(new Category { CategoryName = "Empty2" });
        await _context.SaveChangesAsync();

        // Act
        var summary = await _repository.GetMaintenanceSummaryAsync();

        // Assert
        summary.EmptyCategories.Should().Be(2);
    }

    [Fact]
    public async Task GetMaintenanceSummaryAsync_WithBrokenParent_CountsCorrectly()
    {
        // Arrange
        var cat = new Category { CategoryName = "BrokenParent" };
        _context.Categories.Add(cat);
        await _context.SaveChangesAsync();
        // Disable FK triggers to allow inserting a broken parent reference
        await _context.Database.ExecuteSqlRawAsync("ALTER TABLE \"Categories\" DISABLE TRIGGER ALL");
        await _context.Database.ExecuteSqlRawAsync(
            "UPDATE \"Categories\" SET \"ParentCategoryId\" = 99999 WHERE \"CategoryId\" = {0}", cat.CategoryId);
        await _context.Database.ExecuteSqlRawAsync("ALTER TABLE \"Categories\" ENABLE TRIGGER ALL");
        _context.ChangeTracker.Clear();

        // Act
        var summary = await _repository.GetMaintenanceSummaryAsync();

        // Assert
        summary.CategoriesWithBrokenParent.Should().Be(1);
    }

    #endregion

    #region Empty Categories Tests

    [Fact]
    public async Task GetEmptyCategoriesAsync_NoCategories_ReturnsEmptyList()
    {
        // Act
        var result = await _repository.GetEmptyCategoriesAsync();

        // Assert
        result.Should().NotBeNull();
        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetEmptyCategoriesAsync_WithEmptyCategory_ReturnsThem()
    {
        // Arrange
        _context.Categories.Add(new Category { CategoryName = "EmptyOne" });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.GetEmptyCategoriesAsync();

        // Assert
        result.Should().HaveCount(1);
        result[0].CategoryName.Should().Be("EmptyOne");
    }

    [Fact]
    public async Task GetEmptyCategoriesAsync_CategoryWithManga_ExcludesIt()
    {
        // Arrange
        var category = new Category { CategoryName = "HasManga" };
        _context.Categories.Add(category);
        await _context.SaveChangesAsync();

        _context.Mangas.Add(new Manga
        {
            Title = "Test",
            CategoryId = category.CategoryId,
            FilePath = "/test/path.zip",
            FileHash = "hash1",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.GetEmptyCategoriesAsync();

        // Assert
        result.Should().NotContain(c => c.CategoryName == "HasManga");
    }

    #endregion

    #region Broken Parent Categories Tests

    [Fact]
    public async Task GetCategoriesWithBrokenParentAsync_NoBrokenParents_ReturnsEmpty()
    {
        // Arrange
        _context.Categories.Add(new Category { CategoryName = "RootCategory" });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.GetCategoriesWithBrokenParentAsync();

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetCategoriesWithBrokenParentAsync_WithBrokenParent_ReturnsThem()
    {
        // Arrange
        var cat = new Category { CategoryName = "Broken" };
        _context.Categories.Add(cat);
        await _context.SaveChangesAsync();
        await _context.Database.ExecuteSqlRawAsync("ALTER TABLE \"Categories\" DISABLE TRIGGER ALL");
        await _context.Database.ExecuteSqlRawAsync(
            "UPDATE \"Categories\" SET \"ParentCategoryId\" = 88888 WHERE \"CategoryId\" = {0}", cat.CategoryId);
        await _context.Database.ExecuteSqlRawAsync("ALTER TABLE \"Categories\" ENABLE TRIGGER ALL");
        _context.ChangeTracker.Clear();

        // Act
        var result = await _repository.GetCategoriesWithBrokenParentAsync();

        // Assert
        result.Should().HaveCount(1);
        result[0].CategoryName.Should().Be("Broken");
    }

    [Fact]
    public async Task GetCategoriesWithBrokenParentAsync_ValidParent_ExcludesIt()
    {
        // Arrange
        var parent = new Category { CategoryName = "Parent" };
        _context.Categories.Add(parent);
        await _context.SaveChangesAsync();

        _context.Categories.Add(new Category { CategoryName = "Child", ParentCategoryId = parent.CategoryId });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.GetCategoriesWithBrokenParentAsync();

        // Assert
        result.Should().NotContain(c => c.CategoryName == "Child");
    }

    #endregion

    #region Fix Broken Parents Tests

    [Fact]
    public async Task FixBrokenCategoryParentsAsync_NoBrokenParents_ReturnsZero()
    {
        // Arrange
        _context.Categories.Add(new Category { CategoryName = "Good" });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.FixBrokenCategoryParentsAsync();

        // Assert
        result.Should().Be(0);
    }

    [Fact]
    public async Task FixBrokenCategoryParentsAsync_WithBrokenParents_FixesThem()
    {
        // Arrange
        var cat = new Category { CategoryName = "Broken" };
        _context.Categories.Add(cat);
        await _context.SaveChangesAsync();
        await _context.Database.ExecuteSqlRawAsync("ALTER TABLE \"Categories\" DISABLE TRIGGER ALL");
        await _context.Database.ExecuteSqlRawAsync(
            "UPDATE \"Categories\" SET \"ParentCategoryId\" = 77777 WHERE \"CategoryId\" = {0}", cat.CategoryId);
        await _context.Database.ExecuteSqlRawAsync("ALTER TABLE \"Categories\" ENABLE TRIGGER ALL");
        // Clear change tracker so EF re-reads from DB (raw SQL bypassed tracking)
        _context.ChangeTracker.Clear();

        // Act
        var result = await _repository.FixBrokenCategoryParentsAsync();

        // Assert
        result.Should().Be(1);

        // Clear tracker again before verifying
        _context.ChangeTracker.Clear();
        var broken = await _repository.GetCategoriesWithBrokenParentAsync();
        broken.Should().BeEmpty();
    }

    #endregion

    #region Delete Empty Categories Tests

    [Fact]
    public async Task DeleteEmptyCategoriesAsync_NoEmpty_ReturnsZero()
    {
        // Arrange
        var category = new Category { CategoryName = "HasManga" };
        _context.Categories.Add(category);
        await _context.SaveChangesAsync();

        _context.Mangas.Add(new Manga
        {
            Title = "Test",
            CategoryId = category.CategoryId,
            FilePath = "/test.zip",
            FileHash = "h1",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.DeleteEmptyCategoriesAsync();

        // Assert
        result.Should().Be(0);
    }

    [Fact]
    public async Task DeleteEmptyCategoriesAsync_WithEmpty_DeletesThem()
    {
        // Arrange
        _context.Categories.Add(new Category { CategoryName = "ToDelete" });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.DeleteEmptyCategoriesAsync();

        // Assert
        result.Should().BeGreaterThanOrEqualTo(1);
        var remaining = await _context.Categories.Where(c => c.CategoryName == "ToDelete").CountAsync();
        remaining.Should().Be(0);
    }

    [Fact]
    public async Task DeleteEmptyCategoriesAsync_EmptyWithSubcategories_PreservesThem()
    {
        // Arrange
        var parent = new Category { CategoryName = "ParentNoManga" };
        _context.Categories.Add(parent);
        await _context.SaveChangesAsync();

        _context.Categories.Add(new Category { CategoryName = "Child", ParentCategoryId = parent.CategoryId });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.DeleteEmptyCategoriesAsync();

        // Assert - parent should NOT be deleted because it has subcategories
        var parentStillExists = await _context.Categories.AnyAsync(c => c.CategoryName == "ParentNoManga");
        parentStillExists.Should().BeTrue();
    }

    #endregion

    #region Delete Manga Tests

    [Fact]
    public async Task DeleteMangaAsync_NonExistent_ReturnsZero()
    {
        // Act
        var result = await _repository.DeleteMangaAsync(99999);

        // Assert
        result.Should().Be(0);
    }

    [Fact]
    public async Task DeleteMangaAsync_ExistingManga_ReturnsOne()
    {
        // Arrange
        var manga = new Manga
        {
            Title = "ToDelete",
            FilePath = "/delete.zip",
            FileHash = "del_hash",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        _context.Mangas.Add(manga);
        await _context.SaveChangesAsync();
        var mangaId = manga.MangaId;

        // Act
        var result = await _repository.DeleteMangaAsync(mangaId);

        // Assert
        result.Should().Be(1);
        var exists = await _context.Mangas.AnyAsync(m => m.MangaId == mangaId);
        exists.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteMangaAsync_WithRelatedEntities_DeletesCascade()
    {
        // Arrange
        var tag = new Tag { TagName = "test-tag" };
        _context.Tags.Add(tag);
        await _context.SaveChangesAsync();

        var manga = new Manga
        {
            Title = "WithTag",
            FilePath = "/tag.zip",
            FileHash = "tag_hash",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        _context.Mangas.Add(manga);
        await _context.SaveChangesAsync();

        _context.MangaTags.Add(new MangaTag { MangaId = manga.MangaId, TagId = tag.TagId });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.DeleteMangaAsync(manga.MangaId);

        // Assert
        result.Should().Be(1);
        var mangaTagExists = await _context.MangaTags.AnyAsync(mt => mt.MangaId == manga.MangaId);
        mangaTagExists.Should().BeFalse();
    }

    #endregion

    #region Bulk Operations Tests

    [Fact]
    public async Task BulkDeleteMangaAsync_EmptyList_ReturnsZero()
    {
        // Act
        var result = await _repository.BulkDeleteMangaAsync([]);

        // Assert
        result.Should().Be(0);
    }

    [Fact]
    public async Task BulkDeleteMangaAsync_ValidIds_DeletesAll()
    {
        // Arrange
        var ids = new List<int>();
        for (int i = 0; i < 3; i++)
        {
            var manga = new Manga
            {
                Title = $"Bulk{i}",
                FilePath = $"/bulk{i}.zip",
                FileHash = $"bulk_hash_{i}",
                DateAdded = DateTimeOffset.UtcNow,
                LastModified = DateTimeOffset.UtcNow
            };
            _context.Mangas.Add(manga);
            await _context.SaveChangesAsync();
            ids.Add(manga.MangaId);
        }

        // Act
        var result = await _repository.BulkDeleteMangaAsync(ids);

        // Assert
        result.Should().Be(3);
    }

    [Fact]
    public async Task BulkDeleteCategoriesAsync_MoveMangaToRoot_NullifiesCategoryId()
    {
        // Arrange
        var category = new Category { CategoryName = "ToDelete" };
        _context.Categories.Add(category);
        await _context.SaveChangesAsync();

        var manga = new Manga
        {
            Title = "InCategory",
            CategoryId = category.CategoryId,
            FilePath = "/cat.zip",
            FileHash = "cat_hash",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        _context.Mangas.Add(manga);
        await _context.SaveChangesAsync();
        var mangaId = manga.MangaId;

        // Act
        var result = await _repository.BulkDeleteCategoriesAsync([category.CategoryId], moveMangaToRoot: true);

        // Assert
        result.Should().Be(1);

        // Reload from DB to check
        var updatedManga = await _context.Mangas.FindAsync(mangaId);
        updatedManga.Should().NotBeNull();
        updatedManga!.CategoryId.Should().BeNull();
    }

    #endregion

    #region Manga Lookup Tests

    [Fact]
    public async Task GetMangaByFilePathAsync_Exists_ReturnsManga()
    {
        // Arrange
        _context.Mangas.Add(new Manga
        {
            Title = "PathTest",
            FilePath = "/unique/path/test.zip",
            FileHash = "path_hash",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.GetMangaByFilePathAsync("/unique/path/test.zip");

        // Assert
        result.Should().NotBeNull();
        result!.Title.Should().Be("PathTest");
    }

    [Fact]
    public async Task GetMangaByFilePathAsync_NotExists_ReturnsNull()
    {
        // Act
        var result = await _repository.GetMangaByFilePathAsync("/nonexistent/path.zip");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetMangaByFileHashAsync_Exists_ReturnsManga()
    {
        // Arrange
        _context.Mangas.Add(new Manga
        {
            Title = "HashTest",
            FilePath = "/hash/test.zip",
            FileHash = "unique_hash_123",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.GetMangaByFileHashAsync("unique_hash_123");

        // Assert
        result.Should().NotBeNull();
        result!.Title.Should().Be("HashTest");
    }

    [Fact]
    public async Task FindMovedMangaAsync_DifferentPath_ReturnsManga()
    {
        // Arrange
        _context.Mangas.Add(new Manga
        {
            Title = "Moved",
            FilePath = "/new/location/manga.zip",
            FileHash = "moved_hash",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.FindMovedMangaAsync("moved_hash", "/old/location/manga.zip");

        // Assert
        result.Should().NotBeNull();
        result!.FilePath.Should().Be("/new/location/manga.zip");
    }

    [Fact]
    public async Task FindMovedMangaAsync_SamePath_ReturnsNull()
    {
        // Arrange
        _context.Mangas.Add(new Manga
        {
            Title = "NotMoved",
            FilePath = "/same/path.zip",
            FileHash = "same_hash",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.FindMovedMangaAsync("same_hash", "/same/path.zip");

        // Assert
        result.Should().BeNull();
    }

    #endregion

    #region Update File Path Tests

    [Fact]
    public async Task UpdateMangaFilePathAsync_ExistingManga_UpdatesPath()
    {
        // Arrange
        var manga = new Manga
        {
            Title = "UpdatePath",
            FilePath = "/old/path.zip",
            FileHash = "update_hash",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        _context.Mangas.Add(manga);
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.UpdateMangaFilePathAsync(manga.MangaId, "/new/path.zip");

        // Assert
        result.Should().BeTrue();

        var updated = await _context.Mangas.FindAsync(manga.MangaId);
        updated!.FilePath.Should().Be("/new/path.zip");
    }

    [Fact]
    public async Task UpdateMangaFilePathAsync_NonExistent_ReturnsFalse()
    {
        // Act
        var result = await _repository.UpdateMangaFilePathAsync(99999, "/new/path.zip");

        // Assert
        result.Should().BeFalse();
    }

    #endregion

    #region Health Check Tests

    [Fact]
    public async Task RunHealthCheckAsync_EmptyDatabase_ReturnsZeroIssues()
    {
        // Act
        var result = await _repository.RunHealthCheckAsync();

        // Assert
        result.Should().NotBeNull();
        result.TotalChecked.Should().Be(0);
        result.IssueCount.Should().Be(0);
    }

    [Fact]
    public async Task RunHealthCheckAsync_MangaWithMissingFile_DetectsIssue()
    {
        // Arrange
        _context.Mangas.Add(new Manga
        {
            Title = "MissingFile",
            FilePath = "/absolutely/nonexistent/file.zip",
            FileHash = "missing_hash",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.RunHealthCheckAsync();

        // Assert
        result.TotalChecked.Should().Be(1);
        result.Issues.Should().Contain(i => i.IssueType == "MissingFile");
    }

    [Fact]
    public async Task RunHealthCheckAsync_MangaWithNullThumbnail_DetectsIssue()
    {
        // Arrange - create a real temp file so the file check passes
        var tempFile = Path.GetTempFileName();
        try
        {
            _context.Mangas.Add(new Manga
            {
                Title = "NoThumb",
                FilePath = tempFile,
                FileHash = "nothumb_hash",
                ThumbnailPath = null,
                DateAdded = DateTimeOffset.UtcNow,
                LastModified = DateTimeOffset.UtcNow
            });
            await _context.SaveChangesAsync();

            // Act
            var result = await _repository.RunHealthCheckAsync();

            // Assert
            result.Issues.Should().Contain(i =>
                i.IssueType == "MissingThumbnail" && i.Title == "NoThumb");
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task RunHealthCheckAsync_EmptyCategoryWithoutSubcategories_DetectsIssue()
    {
        // Arrange
        _context.Categories.Add(new Category { CategoryName = "EmptyForCheck" });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.RunHealthCheckAsync();

        // Assert
        result.Issues.Should().Contain(i =>
            i.IssueType == "EmptyCategory" && i.Title == "EmptyForCheck");
    }

    [Fact]
    public async Task RunHealthCheckAsync_BrokenParentCategory_DetectsIssue()
    {
        // Arrange
        var cat = new Category { CategoryName = "BrokenRef" };
        _context.Categories.Add(cat);
        await _context.SaveChangesAsync();
        await _context.Database.ExecuteSqlRawAsync("ALTER TABLE \"Categories\" DISABLE TRIGGER ALL");
        await _context.Database.ExecuteSqlRawAsync(
            "UPDATE \"Categories\" SET \"ParentCategoryId\" = 55555 WHERE \"CategoryId\" = {0}", cat.CategoryId);
        await _context.Database.ExecuteSqlRawAsync("ALTER TABLE \"Categories\" ENABLE TRIGGER ALL");
        _context.ChangeTracker.Clear();

        // Act
        var result = await _repository.RunHealthCheckAsync();

        // Assert
        result.Issues.Should().Contain(i =>
            i.IssueType == "BrokenParent" && i.Title == "BrokenRef");
    }

    #endregion

    #region Category Timestamps Tests

    [Fact]
    public async Task UpdateCategoryTimestampsFromMangaAsync_NoCategories_ReturnsZero()
    {
        // Act
        var result = await _repository.UpdateCategoryTimestampsFromMangaAsync();

        // Assert
        result.Should().Be(0);
    }

    #endregion

    #region Purge Operations Tests

    [Fact]
    public async Task PurgeAllThumbnailsAsync_EmptyDatabase_ReturnsZero()
    {
        // Act
        var result = await _repository.PurgeAllThumbnailsAsync();

        // Assert
        result.Should().NotBeNull();
        result.RecordsAffected.Should().Be(0);
    }

    [Fact]
    public async Task PurgeAllThumbnailsAsync_WithThumbnails_ClearsDbPaths()
    {
        // Arrange
        var manga = new Manga
        {
            Title = "WithThumb",
            FilePath = "/thumb/test.zip",
            FileHash = "thumb_hash",
            ThumbnailPath = "some/thumbnail.jpg",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        _context.Mangas.Add(manga);
        await _context.SaveChangesAsync();
        var mangaId = manga.MangaId;

        // Act
        var result = await _repository.PurgeAllThumbnailsAsync();

        // Assert
        result.RecordsAffected.Should().BeGreaterThanOrEqualTo(1);

        // Detach tracked entity and reload from database
        _context.ChangeTracker.Clear();
        var reloadedManga = await _context.Mangas.FindAsync(mangaId);
        reloadedManga!.ThumbnailPath.Should().BeNull();
    }

    [Fact]
    public async Task PruneOrphanThumbnailFilesAsync_DeletesOnlyUnreferencedFiles()
    {
        // Arrange
        var thumbRoot = Path.Combine(Path.GetTempPath(), "maint_test_thumbs");
        Directory.CreateDirectory(thumbRoot);

        var referencedRelative = Path.Combine("aa", "bb", "keep.webp");
        var orphanRelative = Path.Combine("aa", "bb", "orphan.webp");
        var referencedFull = Path.Combine(thumbRoot, referencedRelative);
        var orphanFull = Path.Combine(thumbRoot, orphanRelative);

        Directory.CreateDirectory(Path.GetDirectoryName(referencedFull)!);
        await File.WriteAllBytesAsync(referencedFull, [1, 2, 3]);
        await File.WriteAllBytesAsync(orphanFull, [4, 5, 6]);

        _context.Mangas.Add(new Manga
        {
            Title = "ReferencedThumb",
            FilePath = "/thumb/ref.zip",
            FileHash = "ref_hash",
            ThumbnailPath = referencedRelative.Replace('\\', '/'),
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.PruneOrphanThumbnailFilesAsync();

        // Assert
        result.FilesDeleted.Should().Be(1);
        File.Exists(referencedFull).Should().BeTrue();
        File.Exists(orphanFull).Should().BeFalse();
    }

    [Fact]
    public async Task PurgeAllMangaAsync_EmptyDatabase_ReturnsZero()
    {
        // Act
        var result = await _repository.PurgeAllMangaAsync();

        // Assert
        result.Should().NotBeNull();
        result.RecordsAffected.Should().Be(0);
    }

    [Fact]
    public async Task PurgeAllMangaAsync_WithManga_DeletesAll()
    {
        // Arrange
        await SeedManga(5);
        var beforeCount = await _context.Mangas.CountAsync();
        beforeCount.Should().Be(5);

        // Act
        var result = await _repository.PurgeAllMangaAsync();

        // Assert
        result.RecordsAffected.Should().Be(5);

        var afterCount = await _context.Mangas.CountAsync();
        afterCount.Should().Be(0);
    }

    [Fact]
    public async Task PurgeAllMangaAsync_WithRelatedEntities_DeletesCascade()
    {
        // Arrange - create user first for FK constraint
        var user = new User
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "purge-test-user",
            Email = "purge@test.com"
        };
        _context.Users.Add(user);

        // Create a FavoriteCategory for the user (required FK)
        var favoriteCategory = new FavoriteCategory
        {
            UserId = user.Id,
            Name = "Default"
        };
        _context.FavoriteCategories.Add(favoriteCategory);

        var tag = new Tag { TagName = "purge-tag" };
        _context.Tags.Add(tag);
        await _context.SaveChangesAsync();

        var manga = new Manga
        {
            Title = "WithRelations",
            FilePath = "/rel/test.zip",
            FileHash = "rel_hash",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        _context.Mangas.Add(manga);
        await _context.SaveChangesAsync();

        _context.MangaTags.Add(new MangaTag { MangaId = manga.MangaId, TagId = tag.TagId });
        _context.Favorites.Add(new Favorite
        {
            MangaId = manga.MangaId,
            UserId = user.Id,
            FavoriteCategoryId = favoriteCategory.FavoriteCategoryId
        });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.PurgeAllMangaAsync();

        // Assert
        result.RecordsAffected.Should().Be(1);

        var mangaTagCount = await _context.MangaTags.CountAsync();
        mangaTagCount.Should().Be(0);

        var favoriteCount = await _context.Favorites.CountAsync();
        favoriteCount.Should().Be(0);
    }

    [Fact]
    public async Task PurgeAllCategoriesAsync_EmptyDatabase_ReturnsZero()
    {
        // Act
        var result = await _repository.PurgeAllCategoriesAsync();

        // Assert
        result.Should().NotBeNull();
        result.RecordsAffected.Should().Be(0);
    }

    [Fact]
    public async Task PurgeAllCategoriesAsync_WithCategories_DeletesAll()
    {
        // Arrange
        _context.Categories.Add(new Category { CategoryName = "Cat1" });
        _context.Categories.Add(new Category { CategoryName = "Cat2" });
        _context.Categories.Add(new Category { CategoryName = "Cat3" });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.PurgeAllCategoriesAsync();

        // Assert
        result.RecordsAffected.Should().Be(3);

        var afterCount = await _context.Categories.CountAsync();
        afterCount.Should().Be(0);
    }

    [Fact]
    public async Task PurgeAllCategoriesAsync_WithMangaInCategory_MovesMangaToRoot()
    {
        // Arrange
        var category = new Category { CategoryName = "ToDelete" };
        _context.Categories.Add(category);
        await _context.SaveChangesAsync();

        var manga = new Manga
        {
            Title = "InCategory",
            CategoryId = category.CategoryId,
            FilePath = "/cat/test.zip",
            FileHash = "cat_hash",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        _context.Mangas.Add(manga);
        await _context.SaveChangesAsync();
        var mangaId = manga.MangaId;

        // Act
        var result = await _repository.PurgeAllCategoriesAsync();

        // Assert
        result.RecordsAffected.Should().Be(1);

        // Detach tracked entities and reload from database
        _context.ChangeTracker.Clear();
        var updatedManga = await _context.Mangas.FindAsync(mangaId);
        updatedManga.Should().NotBeNull();
        updatedManga!.CategoryId.Should().BeNull();
    }

    [Fact]
    public async Task PurgeJobHistoryAsync_EmptyDatabase_ReturnsZero()
    {
        // Act
        var result = await _repository.PurgeJobHistoryAsync();

        // Assert
        result.Should().NotBeNull();
        result.RecordsAffected.Should().Be(0);
    }

    [Fact]
    public async Task PurgeJobHistoryAsync_WithHistory_DeletesAll()
    {
        // Arrange
        _context.JobHistory.Add(new JobHistory
        {
            JobName = "Test1",
            Status = "Completed",
            StartedAt = DateTime.UtcNow.AddDays(-1)
        });
        _context.JobHistory.Add(new JobHistory
        {
            JobName = "Test2",
            Status = "Completed",
            StartedAt = DateTime.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.PurgeJobHistoryAsync();

        // Assert
        result.RecordsAffected.Should().Be(2);

        var afterCount = await _context.JobHistory.CountAsync();
        afterCount.Should().Be(0);
    }

    [Fact]
    public async Task PurgeJobHistoryAsync_WithOlderThanDays_DeletesOnlyOlder()
    {
        // Arrange
        _context.JobHistory.Add(new JobHistory
        {
            JobName = "Old",
            Status = "Completed",
            StartedAt = DateTime.UtcNow.AddDays(-10)
        });
        _context.JobHistory.Add(new JobHistory
        {
            JobName = "Recent",
            Status = "Completed",
            StartedAt = DateTime.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.PurgeJobHistoryAsync(olderThanDays: 5);

        // Assert
        result.RecordsAffected.Should().Be(1);

        var remaining = await _context.JobHistory.CountAsync();
        remaining.Should().Be(1);

        var recentExists = await _context.JobHistory.AnyAsync(j => j.JobName == "Recent");
        recentExists.Should().BeTrue();
    }

    [Fact]
    public async Task FullDatabaseResetAsync_EmptyDatabase_ReturnsZeros()
    {
        // Act
        var result = await _repository.FullDatabaseResetAsync();

        // Assert
        result.Should().NotBeNull();
        result.MangaDeleted.Should().Be(0);
        result.CategoriesDeleted.Should().Be(0);
        result.Message.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task FullDatabaseResetAsync_WithData_DeletesEverything()
    {
        // Arrange
        var category = new Category { CategoryName = "TestCat" };
        _context.Categories.Add(category);
        await _context.SaveChangesAsync();

        var manga = new Manga
        {
            Title = "TestManga",
            CategoryId = category.CategoryId,
            FilePath = "/test.zip",
            FileHash = "test_hash",
            ThumbnailPath = "thumb.jpg",
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        _context.Mangas.Add(manga);
        await _context.SaveChangesAsync();

        // Create a user first (required for FK constraint)
        var user = new User { Id = "fullreset_user", UserName = "fullresetuser", Email = "fullreset@test.com" };
        _context.Users.Add(user);
        await _context.SaveChangesAsync();

        // Create a FavoriteCategory (required for FK constraint)
        var favCategory = new FavoriteCategory { UserId = user.Id, Name = "Default" };
        _context.FavoriteCategories.Add(favCategory);
        await _context.SaveChangesAsync();

        _context.Favorites.Add(new Favorite { MangaId = manga.MangaId, UserId = user.Id, FavoriteCategoryId = favCategory.FavoriteCategoryId });
        _context.JobHistory.Add(new JobHistory { JobName = "Test", Status = "Done", StartedAt = DateTime.UtcNow });
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.FullDatabaseResetAsync();

        // Assert
        result.MangaDeleted.Should().BeGreaterThanOrEqualTo(1);
        result.CategoriesDeleted.Should().BeGreaterThanOrEqualTo(1);

        // Verify everything is gone
        (await _context.Mangas.CountAsync()).Should().Be(0);
        (await _context.Categories.CountAsync()).Should().Be(0);
        (await _context.Favorites.CountAsync()).Should().Be(0);
        (await _context.JobHistory.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ClearStaleThumbnailPathAsync_ExistingManga_ClearsPath()
    {
        // Arrange
        var manga = new Manga
        {
            Title = "StalePath",
            FilePath = "/stale/test.zip",
            FileHash = "stale_hash",
            ThumbnailPath = "stale/thumb.jpg",
            ThumbnailLastModified = DateTimeOffset.UtcNow,
            DateAdded = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        _context.Mangas.Add(manga);
        await _context.SaveChangesAsync();
        var mangaId = manga.MangaId;

        // Act
        await _repository.ClearStaleThumbnailPathAsync(mangaId);

        // Assert
        _context.ChangeTracker.Clear();
        var updated = await _context.Mangas.FindAsync(mangaId);
        updated.Should().NotBeNull();
        updated!.ThumbnailPath.Should().BeNull();
        updated.ThumbnailLastModified.Should().BeNull();
    }

    [Fact]
    public async Task ClearStaleThumbnailPathAsync_NonExistent_DoesNotThrow()
    {
        // Act - should not throw
        await _repository.ClearStaleThumbnailPathAsync(99999);

        // Assert - no exception means success
    }

    #endregion

    #region Helpers

    private async Task SeedManga(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _context.Mangas.Add(new Manga
            {
                Title = $"Test Manga {i}",
                FilePath = $"/test/manga_{i}.zip",
                FileHash = $"hash_{Guid.NewGuid():N}",
                DateAdded = DateTimeOffset.UtcNow,
                LastModified = DateTimeOffset.UtcNow
            });
        }
        await _context.SaveChangesAsync();
    }

    #endregion

    private static Mock<IDatabaseQuery<Manga>> CreateMockDbQuery(AppDbContext context)
    {
        var mock = new Mock<IDatabaseQuery<Manga>>();
        mock.Setup(q => q.CreateContextAsync()).ReturnsAsync(context);
        mock.Setup(q => q.QueryAsync()).ReturnsAsync(context.Mangas.AsQueryable());
        mock.Setup(q => q.CountAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Manga, bool>>?>()))
            .Returns<System.Linq.Expressions.Expression<Func<Manga, bool>>?>(predicate =>
                predicate == null ? context.Mangas.CountAsync() : context.Mangas.CountAsync(predicate));
        return mock;
    }
}
