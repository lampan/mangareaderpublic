using System.Text.Json;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Hubs;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services;

[Trait("Category", "Services")]
public class BackupServiceTests : IClassFixture<PostgreSqlContainerFixture>, IAsyncLifetime
{
    private readonly PostgreSqlContainerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private AppDbContext? _context;
    private IDbContextFactory<AppDbContext>? _contextFactory;
    private BackupService? _backupService;
    private readonly Mock<IMangaRelationshipHandler> _relationshipHandlerMock;
    private readonly Mock<IConfiguration> _configurationMock;
    private readonly Mock<ILogger<BackupService>> _loggerMock;
    private readonly Mock<IHubContext<NotificationHub>> _hubContextMock;
    private string _tempBackupDir = null!;

    public BackupServiceTests(PostgreSqlContainerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
        _relationshipHandlerMock = new Mock<IMangaRelationshipHandler>();
        _configurationMock = new Mock<IConfiguration>();
        _loggerMock = new Mock<ILogger<BackupService>>();
        _hubContextMock = new Mock<IHubContext<NotificationHub>>();

        // Setup hub context to avoid null refs
        var clientsMock = new Mock<IHubClients>();
        var clientProxyMock = new Mock<IClientProxy>();
        clientsMock.Setup(x => x.All).Returns(clientProxyMock.Object);
        _hubContextMock.Setup(x => x.Clients).Returns(clientsMock.Object);

        // Setup relationship handler to process relationships
        _relationshipHandlerMock
            .Setup(x => x.ProcessAllRelationshipsAsync(It.IsAny<Manga>(), It.IsAny<MangaRelations>()))
            .Returns(Task.CompletedTask);

        _relationshipHandlerMock
            .Setup(x => x.ProcessBulkRelationshipsAsync(It.IsAny<IEnumerable<(Manga Manga, MangaRelations Relations)>>()))
            .Returns(Task.CompletedTask);
    }

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
            .Options;

        _contextFactory = new TestDbContextFactory(options);
        _context = await _contextFactory.CreateDbContextAsync();
        await _fixture.CleanDatabaseAsync(_context);

        // Create temp backup directory
        _tempBackupDir = Path.Combine(Path.GetTempPath(), $"backup_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempBackupDir);

        // Setup configuration mock
        var configSection = new Mock<IConfigurationSection>();
        configSection.Setup(s => s.Value).Returns(_tempBackupDir);
        _configurationMock.Setup(c => c.GetSection("BackupSettings:Directory")).Returns(configSection.Object);

        _backupService = new BackupService(
            _contextFactory,
            _relationshipHandlerMock.Object,
            _configurationMock.Object,
            _loggerMock.Object,
            _hubContextMock.Object);
    }

    public async Task DisposeAsync()
    {
        if (_context != null)
        {
            await _context.DisposeAsync();
        }

        // Clean up temp directory
        if (Directory.Exists(_tempBackupDir))
        {
            try { Directory.Delete(_tempBackupDir, true); } catch { }
        }
    }

    #region CreateBackup Tests

    [Fact]
    public async Task CreateBackupAsync_ShouldCreateValidJsonFile()
    {
        // Arrange - Add some test data
        await using var context = await _contextFactory!.CreateDbContextAsync();
        var manga = new Manga
        {
            Title = "Test Manga",
            FilePath = "/test/path/manga.zip",
            FileHash = "testhash123",
            Status = "completed",
            Language = "english",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        context.Mangas.Add(manga);
        await context.SaveChangesAsync();

        // Act
        var backupPath = await _backupService!.CreateBackupAsync();

        // Assert
        File.Exists(backupPath).Should().BeTrue();
        var json = await File.ReadAllTextAsync(backupPath);
        json.Should().Contain("Test Manga");
        json.Should().Contain("testhash123");
    }

    [Fact]
    public async Task CreateBackupAsync_ShouldIncludeAllRelationships()
    {
        // Arrange
        await using var context = await _contextFactory!.CreateDbContextAsync();

        var category = new Category { CategoryName = "TestCategory" };
        context.Categories.Add(category);

        var tag = new Tag { TagName = "TestTag", Prefix = "genre" };
        context.Tags.Add(tag);

        var artist = new Artist { Name = "TestArtist" };
        context.Artists.Add(artist);

        var character = new Character { Name = "TestCharacter" };
        context.Characters.Add(character);

        await context.SaveChangesAsync();

        var manga = new Manga
        {
            Title = "Manga With Relations",
            FilePath = "/test/relations.zip",
            Status = "pending",
            CategoryId = category.CategoryId,
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        context.Mangas.Add(manga);
        await context.SaveChangesAsync();

        context.MangaTags.Add(new MangaTag { MangaId = manga.MangaId, TagId = tag.TagId });
        context.MangaArtists.Add(new MangaArtist { MangaId = manga.MangaId, ArtistId = artist.ArtistId });
        context.MangaCharacters.Add(new MangaCharacter { MangaId = manga.MangaId, CharacterId = character.CharacterId });
        await context.SaveChangesAsync();

        // Act
        var backupPath = await _backupService!.CreateBackupAsync();

        // Assert
        var json = await File.ReadAllTextAsync(backupPath);
        json.Should().Contain("TestTag");
        json.Should().Contain("TestArtist");
        json.Should().Contain("TestCharacter");
        json.Should().Contain("TestCategory");
    }

    #endregion

    #region RestoreBackup Tests

    [Fact]
    public async Task RestoreBackupAsync_WithValidFile_ShouldRestoreManga()
    {
        // Arrange - Create a backup file
        var backupData = new BackupData
        {
            ExportedAt = DateTimeOffset.UtcNow,
            Version = "2.0",
            Mangas =
            [
                new MangaBackupDto
                {
                    Title = "Restored Manga",
                    FilePath = "/restored/manga.zip",
                    FileHash = "restoredhash",
                    Status = "pending"
                }
            ]
        };

        var backupPath = Path.Combine(_tempBackupDir, "restore_test.json");
        await File.WriteAllTextAsync(backupPath, JsonSerializer.Serialize(backupData));

        // Act
        var result = await _backupService!.RestoreBackupAsync(backupPath);

        // Assert
        result.Success.Should().BeTrue();
        result.ProcessedCount.Should().Be(1);

        await using var context = await _contextFactory!.CreateDbContextAsync();
        var manga = await context.Mangas.FirstOrDefaultAsync(m => m.FilePath == "/restored/manga.zip");
        manga.Should().NotBeNull();
        manga!.Title.Should().Be("Restored Manga");
    }

    [Fact]
    public async Task RestoreBackupAsync_WithExistingManga_ShouldSkip()
    {
        // Arrange - Add existing manga
        await using var context = await _contextFactory!.CreateDbContextAsync();
        context.Mangas.Add(new Manga
        {
            Title = "Existing Manga",
            FilePath = "/existing/manga.zip",
            Status = "completed",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await context.SaveChangesAsync();

        var backupData = new BackupData
        {
            ExportedAt = DateTimeOffset.UtcNow,
            Version = "2.0",
            Mangas =
            [
                new MangaBackupDto
                {
                    Title = "Existing Manga Updated",
                    FilePath = "/existing/manga.zip",
                    Status = "pending"
                }
            ]
        };

        var backupPath = Path.Combine(_tempBackupDir, "skip_test.json");
        await File.WriteAllTextAsync(backupPath, JsonSerializer.Serialize(backupData));

        // Act
        var result = await _backupService!.RestoreBackupAsync(backupPath);

        // Assert
        result.Success.Should().BeTrue();
        result.SkippedCount.Should().Be(1);
        result.ProcessedCount.Should().Be(0);
    }

    [Fact]
    public async Task RestoreBackupAsync_WithMissingFile_ShouldReturnFailure()
    {
        // Act
        var result = await _backupService!.RestoreBackupAsync("/nonexistent/path.json");

        // Assert
        result.Success.Should().BeFalse();
        result.Message.Should().Contain("not found");
    }

    #endregion

    #region ImportOldBackup Tests

    [Fact]
    public async Task ImportFromOldBackupAsync_WithValidFile_ShouldParseTagsCorrectly()
    {
        // Arrange - Create existing manga that matches filename (without extension)
        await using var context = await _contextFactory!.CreateDbContextAsync();
        context.Mangas.Add(new Manga
        {
            Title = "",
            FilePath = "/manga/(C93) [Tuzi Laoda (Shennai Misha)] Gochuumon wa Majo desu ka   (Fate Grand Order) [English].zip",
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await context.SaveChangesAsync();

        // Create test backup in old format with "archives" wrapper
        var testData = new OldBackupWrapper
        {
            Archives =
            [
                new OldBackupEntry
                {
                    ArcId = "abc123",
                    Filename = "(C93) [Tuzi Laoda (Shennai Misha)] Gochuumon wa Majo desu ka   (Fate Grand Order) [English]",
                    Tags = "date_added:1622323892,artist:shennai misha,character:abigail williams,series:fate grand order,language:english",
                    Title = "Test Manga Title 1"
                }
            ]
        };

        var testBackupPath = Path.Combine(_tempBackupDir, "oldbackup.json");
        await File.WriteAllTextAsync(testBackupPath, JsonSerializer.Serialize(testData));

        // Act
        var result = await _backupService!.ImportFromOldBackupAsync(testBackupPath);

        // Assert
        result.Success.Should().BeTrue();

        // Verify relationship handler was called
        _relationshipHandlerMock.Verify(
            x => x.ProcessBulkRelationshipsAsync(It.IsAny<IEnumerable<(Manga Manga, MangaRelations Relations)>>()),
            Times.AtLeastOnce);
    }

    [Fact]
    public async Task ImportFromOldBackupAsync_WithNoMatchingFilename_ShouldSkip()
    {
        // Arrange - Create manga with different filename
        await using var context = await _contextFactory!.CreateDbContextAsync();
        context.Mangas.Add(new Manga
        {
            Title = "Different Manga",
            FilePath = "/manga/DifferentManga.zip",
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await context.SaveChangesAsync();

        var testData = new OldBackupWrapper
        {
            Archives =
            [
                new OldBackupEntry
                {
                    ArcId = "xyz999",
                    Filename = "NonExistentManga",
                    Tags = "artist:unknown",
                    Title = "Non Existent Manga"
                }
            ]
        };
        var testBackupPath = Path.Combine(_tempBackupDir, "nomatch.json");
        await File.WriteAllTextAsync(testBackupPath, JsonSerializer.Serialize(testData));

        // Act
        var result = await _backupService!.ImportFromOldBackupAsync(testBackupPath);

        // Assert
        result.Success.Should().BeTrue();
        result.SkippedCount.Should().Be(1);
        result.ProcessedCount.Should().Be(0);
    }

    [Fact]
    public async Task ImportFromOldBackupAsync_WithMissingFile_ShouldReturnFailure()
    {
        // Act
        var result = await _backupService!.ImportFromOldBackupAsync("/nonexistent/old_backup.json");

        // Assert
        result.Success.Should().BeFalse();
        result.Message.Should().Contain("not found");
    }

    #endregion

    #region Tag Parsing Tests

    [Fact]
    public async Task ImportFromOldBackupAsync_ShouldExtractArtists()
    {
        // Arrange
        await using var context = await _contextFactory!.CreateDbContextAsync();
        context.Mangas.Add(new Manga
        {
            Title = "",
            FilePath = "/manga/ArtistTest.zip",
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await context.SaveChangesAsync();

        var testData = new OldBackupWrapper
        {
            Archives = [new OldBackupEntry { ArcId = "test", Filename = "ArtistTest", Tags = "artist:famous artist name", Title = "Test" }]
        };
        var path = Path.Combine(_tempBackupDir, "artist_test.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(testData));

        // Act
        var result = await _backupService!.ImportFromOldBackupAsync(path);

        // Assert
        result.Success.Should().BeTrue();
        _relationshipHandlerMock.Verify(
            x => x.ProcessBulkRelationshipsAsync(It.Is<IEnumerable<(Manga Manga, MangaRelations Relations)>>(b =>
                b.Any(i => i.Relations.MangaArtists != null && i.Relations.MangaArtists.Any(a => a.Artist!.Name == "famous artist name")))),
            Times.Once);
    }

    [Fact]
    public async Task ImportFromOldBackupAsync_ShouldExtractCharacters()
    {
        // Arrange
        await using var context = await _contextFactory!.CreateDbContextAsync();
        context.Mangas.Add(new Manga
        {
            Title = "",
            FilePath = "/manga/CharTest.cbz",
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await context.SaveChangesAsync();

        var testData = new OldBackupWrapper
        {
            Archives = [new OldBackupEntry { ArcId = "test", Filename = "CharTest", Tags = "character:sakura,character:naruto", Title = "Test" }]
        };
        var path = Path.Combine(_tempBackupDir, "char_test.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(testData));

        // Act
        var result = await _backupService!.ImportFromOldBackupAsync(path);

        // Assert
        result.Success.Should().BeTrue();
        _relationshipHandlerMock.Verify(
            x => x.ProcessBulkRelationshipsAsync(
                It.Is<IEnumerable<(Manga Manga, MangaRelations Relations)>>(b =>
                    b.Any(i => i.Relations.MangaCharacters != null && i.Relations.MangaCharacters.Count >= 2))),
            Times.Once);
    }

    [Fact]
    public async Task ImportFromOldBackupAsync_ShouldExtractLanguage()
    {
        // Arrange
        await using var context = await _contextFactory!.CreateDbContextAsync();
        var manga = new Manga
        {
            Title = "",
            FilePath = "/manga/LangTest.zip",
            Status = "pending",
            Language = null,
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        context.Mangas.Add(manga);
        await context.SaveChangesAsync();

        var testData = new OldBackupWrapper
        {
            Archives = [new OldBackupEntry { ArcId = "test", Filename = "LangTest", Tags = "language:japanese", Title = "Test" }]
        };
        var path = Path.Combine(_tempBackupDir, "lang_test.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(testData));

        // Act
        var result = await _backupService!.ImportFromOldBackupAsync(path);

        // Assert
        result.Success.Should().BeTrue();
        result.ProcessedCount.Should().Be(1);

        // Verify language was updated
        await using var verifyContext = await _contextFactory!.CreateDbContextAsync();
        var updatedManga = await verifyContext.Mangas.FirstOrDefaultAsync(m => m.FilePath == "/manga/LangTest.zip");
        updatedManga!.Language.Should().Be("japanese");
    }

    [Fact]
    public async Task ImportFromOldBackupAsync_ShouldExtractDateAdded()
    {
        // Arrange
        await using var context = await _contextFactory!.CreateDbContextAsync();
        var manga = new Manga
        {
            Title = "",
            FilePath = "/manga/DateTest.zip",
            Status = "pending",
            DateAdded = null,
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };
        context.Mangas.Add(manga);
        await context.SaveChangesAsync();

        // Unix timestamp 1622323892 = 2021-05-29T20:31:32Z
        var testData = new OldBackupWrapper
        {
            Archives = [new OldBackupEntry { ArcId = "test", Filename = "DateTest", Tags = "date_added:1622323892", Title = "Test" }]
        };
        var path = Path.Combine(_tempBackupDir, "date_test.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(testData));

        // Act
        var result = await _backupService!.ImportFromOldBackupAsync(path);

        // Assert
        result.Success.Should().BeTrue();

        await using var verifyContext = await _contextFactory!.CreateDbContextAsync();
        var updatedManga = await verifyContext.Mangas.FirstOrDefaultAsync(m => m.FilePath == "/manga/DateTest.zip");
        updatedManga!.DateAdded.Should().NotBeNull();
        updatedManga.DateAdded!.Value.Year.Should().Be(2021);
    }

    [Fact]
    public async Task ImportFromOldBackupAsync_ShouldHandleEscapedForwardSlashes()
    {
        // Arrange
        await using var context = await _contextFactory!.CreateDbContextAsync();
        context.Mangas.Add(new Manga
        {
            Title = "",
            FilePath = "/manga/SourceTest.zip",
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await context.SaveChangesAsync();

        // Tags with escaped forward slashes like in the real backup
        var testData = new OldBackupWrapper
        {
            Archives = [new OldBackupEntry
            {
                ArcId = "test",
                Filename = "SourceTest",
                Tags = @"source:https:\/\/example.com\/vault\/abc123,source:anilist.co\/manga\/280839",
                Title = "Test"
            }]
        };
        var path = Path.Combine(_tempBackupDir, "source_test.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(testData));

        // Act
        var result = await _backupService!.ImportFromOldBackupAsync(path);

        // Assert
        result.Success.Should().BeTrue();
    }

    [Fact]
    public async Task ImportFromOldBackupAsync_ShouldExtractUnprefixedTagsAsOther()
    {
        // Arrange
        await using var context = await _contextFactory!.CreateDbContextAsync();
        context.Mangas.Add(new Manga
        {
            Title = "",
            FilePath = "/manga/UnprefixedTagTest.zip",
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await context.SaveChangesAsync();

        var testData = new OldBackupWrapper
        {
            Archives = [new OldBackupEntry {
                ArcId = "test",
                Filename = "UnprefixedTagTest",
                Tags = "romance,fantasy,other:magic,female:protagonist",
                Title = "Test"
            }]
        };
        var path = Path.Combine(_tempBackupDir, "unprefixed_tag_test.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(testData));

        // Act
        var result = await _backupService!.ImportFromOldBackupAsync(path);

        // Assert
        result.Success.Should().BeTrue();

        // Verify:
        // 1. "romance" -> Prefix: "other", Name: "romance"
        // 2. "fantasy" -> Prefix: "other", Name: "fantasy"
        // 3. "other:magic" -> Prefix: "other", Name: "magic"
        // 4. "female:protagonist" -> Prefix: "female", Name: "protagonist"
        _relationshipHandlerMock.Verify(
            x => x.ProcessBulkRelationshipsAsync(It.Is<IEnumerable<(Manga Manga, MangaRelations Relations)>>(b =>
                b.Any(i => i.Relations.MangaTags != null &&
                           i.Relations.MangaTags.Any(t => t.Tag!.TagName == "romance" && t.Tag.Prefix == "other") &&
                           i.Relations.MangaTags.Any(t => t.Tag!.TagName == "fantasy" && t.Tag.Prefix == "other") &&
                           i.Relations.MangaTags.Any(t => t.Tag!.TagName == "magic" && t.Tag.Prefix == "other") &&
                           i.Relations.MangaTags.Any(t => t.Tag!.TagName == "protagonist" && t.Tag.Prefix == "female")
                ))),
            Times.Once);
    }

    #endregion

    private class TestDbContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
