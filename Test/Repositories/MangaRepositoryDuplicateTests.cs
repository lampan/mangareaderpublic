using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using Microsoft.EntityFrameworkCore;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Repositories;

/// <summary>
/// Tests for duplicate FilePath handling.
/// Verifies the unique constraint and graceful duplicate handling at the database level.
/// </summary>
[Trait("Category", "Repository")]
public class MangaRepositoryDuplicateTests : IClassFixture<PostgreSqlContainerFixture>, IAsyncLifetime
{
    private readonly PostgreSqlContainerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private AppDbContext? _context;
    private IDbContextFactory<AppDbContext>? _contextFactory;

    public MangaRepositoryDuplicateTests(PostgreSqlContainerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
            .Options;

        _contextFactory = new TestDbContextFactory(options);
        _context = await _contextFactory.CreateDbContextAsync();
        await _fixture.CleanDatabaseAsync(_context);
    }

    public async Task DisposeAsync()
    {
        if (_context != null)
        {
            await _context.DisposeAsync();
        }
    }

    [Fact]
    public async Task UniqueConstraint_ShouldPreventDuplicateFilePath()
    {
        // Arrange - Create an initial manga
        var filePath = $"/test/manga/duplicate_test_{Guid.NewGuid()}.zip";
        var originalManga = new Manga
        {
            Title = "Original Manga",
            FilePath = filePath,
            FileHash = "originalhash123",
            Status = "completed",
            Language = "english",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };

        await using var context1 = await _contextFactory!.CreateDbContextAsync();
        context1.Mangas.Add(originalManga);
        await context1.SaveChangesAsync();
        _output.WriteLine($"Created original manga with ID: {originalManga.MangaId}");

        // Act - Try to create another manga with the same FilePath
        var duplicateManga = new Manga
        {
            Title = "Duplicate Manga",
            FilePath = filePath, // Same FilePath
            FileHash = "differenthash456",
            Status = "pending",
            Language = "japanese",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };

        await using var context2 = await _contextFactory.CreateDbContextAsync();
        context2.Mangas.Add(duplicateManga);

        // Assert - Should throw DbUpdateException due to unique constraint
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context2.SaveChangesAsync());
        _output.WriteLine($"Exception caught: {exception.InnerException?.Message}");

        // Verify the inner exception is a PostgreSQL unique constraint violation
        exception.InnerException.Should().BeOfType<Npgsql.PostgresException>();
        var pgException = (Npgsql.PostgresException)exception.InnerException!;
        pgException.SqlState.Should().Be("23505", "PostgreSQL unique constraint violation code");
    }

    [Fact]
    public async Task UniqueConstraint_ShouldAllowDifferentFilePaths()
    {
        // Arrange
        var manga1 = new Manga
        {
            Title = "Unique Manga 1",
            FilePath = $"/test/manga/unique1_{Guid.NewGuid()}.zip",
            FileHash = "hash1",
            Status = "completed",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };

        var manga2 = new Manga
        {
            Title = "Unique Manga 2",
            FilePath = $"/test/manga/unique2_{Guid.NewGuid()}.zip", // Different FilePath
            FileHash = "hash2",
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };

        // Act
        await using var context = await _contextFactory!.CreateDbContextAsync();
        context.Mangas.Add(manga1);
        context.Mangas.Add(manga2);
        await context.SaveChangesAsync();

        // Assert - Both should be created with different IDs
        manga1.MangaId.Should().NotBe(manga2.MangaId);
        _output.WriteLine($"Created manga1 ID: {manga1.MangaId}, manga2 ID: {manga2.MangaId}");
    }

    [Fact]
    public async Task UniqueConstraint_ShouldAllowMultipleNullFilePaths()
    {
        // Arrange - Null FilePaths should not trigger unique constraint
        // (unique index has filter: "FilePath" IS NOT NULL)
        var manga1 = new Manga
        {
            Title = "Null Path Manga 1",
            FilePath = null,
            FileHash = "nullhash1",
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };

        var manga2 = new Manga
        {
            Title = "Null Path Manga 2",
            FilePath = null, // Also null
            FileHash = "nullhash2",
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };

        // Act
        await using var context = await _contextFactory!.CreateDbContextAsync();
        context.Mangas.Add(manga1);
        context.Mangas.Add(manga2);

        // Should not throw - multiple NULLs are allowed
        await context.SaveChangesAsync();

        // Assert - Both should be created
        manga1.MangaId.Should().NotBe(manga2.MangaId);
        _output.WriteLine($"Created null path manga1 ID: {manga1.MangaId}, manga2 ID: {manga2.MangaId}");
    }

    [Fact]
    public async Task IsUniqueConstraintViolation_ShouldDetectPostgreSQLError23505()
    {
        // This test verifies that we can detect unique constraint violations correctly
        // by checking the SqlState code

        // Arrange
        var filePath = $"/test/manga/violation_test_{Guid.NewGuid()}.zip";

        await using var context1 = await _contextFactory!.CreateDbContextAsync();
        context1.Mangas.Add(new Manga
        {
            Title = "First",
            FilePath = filePath,
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });
        await context1.SaveChangesAsync();

        // Act
        await using var context2 = await _contextFactory.CreateDbContextAsync();
        context2.Mangas.Add(new Manga
        {
            Title = "Second",
            FilePath = filePath,
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        });

        DbUpdateException? caughtException = null;
        try
        {
            await context2.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            caughtException = ex;
        }

        // Assert
        caughtException.Should().NotBeNull("duplicate FilePath should cause DbUpdateException");
        var isUniqueViolation = caughtException!.InnerException is Npgsql.PostgresException pgEx
                                && pgEx.SqlState == "23505";
        isUniqueViolation.Should().BeTrue("should be detected as unique constraint violation");
    }

    private class TestDbContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
