using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Repositories
{
    [Trait("Category", "Repository")]
    [Collection("PostgreSqlContainer")]
    public class MangaSourceRepositoryTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private AppDbContext _context = null!;
        private MangaSourceRepository _repository = null!;
        private int _testMangaId;

        public MangaSourceRepositoryTests(PostgreSqlContainerFixture fixture, ITestOutputHelper testOutput)
        {
            _fixture = fixture;
            _fixture.SetLogger(testOutput);
        }

        public async Task InitializeAsync()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            _context = new AppDbContext(options);
            _repository = new MangaSourceRepository(_context);

            await _fixture.EnsureBaseSeedAsync(db =>
            {
                new MangaTestDataGenerator().SeedBasicTestData(db);
                return Task.CompletedTask;
            });

            var manga = await _context.Mangas.FirstAsync();
            _testMangaId = manga.MangaId;

            // Clean up any existing sources for this manga
            var existingSources = await _context.MangaSources
                .Where(s => s.MangaId == _testMangaId)
                .ToListAsync();
            _context.MangaSources.RemoveRange(existingSources);
            await _context.SaveChangesAsync();
        }

        public async Task DisposeAsync()
        {
            await _context.DisposeAsync();
        }

        [Fact]
        public async Task GetSourceAsync_ShouldReturnNull_WhenNoSourceExists()
        {
            // Act
            var result = await _repository.GetSourceAsync(_testMangaId, "AniList");

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task AddSourceAsync_ShouldCreateNewSource()
        {
            // Act
            var result = await _repository.AddSourceAsync(_testMangaId, "AniList", "12345", "https://example.com/12345");

            // Assert
            result.Should().NotBeNull();
            result.MangaId.Should().Be(_testMangaId);
            result.SourceName.Should().Be("AniList");
            result.SourceId.Should().Be("12345");
            result.SourceUrl.Should().Be("https://example.com/12345");
            result.SyncStatus.Should().Be(SourceSyncStatus.NotAttempted);
        }

        [Fact]
        public async Task AddSourceAsync_ShouldUpdateExistingSource()
        {
            // Arrange
            await _repository.AddSourceAsync(_testMangaId, "AniList", "12345", "https://example.com/12345");

            // Act
            var result = await _repository.AddSourceAsync(_testMangaId, "AniList", "67890", "https://example.com/67890");

            // Assert
            result.SourceId.Should().Be("67890");
            result.SourceUrl.Should().Be("https://example.com/67890");

            // Verify only one source exists
            var sources = await _repository.GetSourcesForMangaAsync(_testMangaId);
            sources.Should().HaveCount(1);
        }

        [Fact]
        public async Task GetSourcesForMangaAsync_ShouldReturnAllSources()
        {
            // Arrange
            await _repository.AddSourceAsync(_testMangaId, "AniList", "12345");
            await _repository.AddSourceAsync(_testMangaId, "MangaDex", "67890");

            // Act
            var results = await _repository.GetSourcesForMangaAsync(_testMangaId);

            // Assert
            results.Should().HaveCount(2);
            results.Select(s => s.SourceName).Should().Contain(new[] { "AniList", "MangaDex" });
        }

        [Fact]
        public async Task UpdateSyncStatusAsync_ShouldUpdateStatus()
        {
            // Arrange
            var source = await _repository.AddSourceAsync(_testMangaId, "AniList");

            // Act
            var result = await _repository.UpdateSyncStatusAsync(source.Id, SourceSyncStatus.Success, metadataApplied: true);

            // Assert
            result.Should().NotBeNull();
            result!.SyncStatus.Should().Be(SourceSyncStatus.Success);
            result.MetadataApplied.Should().BeTrue();
            result.LastSyncAttempt.Should().NotBeNull();
        }

        [Fact]
        public async Task UpdateSyncStatusAsync_ShouldStoreError()
        {
            // Arrange
            var source = await _repository.AddSourceAsync(_testMangaId, "AniList");

            // Act
            var result = await _repository.UpdateSyncStatusAsync(source.Id, SourceSyncStatus.Failed, error: "API timeout");

            // Assert
            result.Should().NotBeNull();
            result!.SyncStatus.Should().Be(SourceSyncStatus.Failed);
            result.SyncError.Should().Be("API timeout");
        }

        [Fact]
        public async Task DeleteSourceAsync_ShouldRemoveSource()
        {
            // Arrange
            var source = await _repository.AddSourceAsync(_testMangaId, "AniList");

            // Act
            var result = await _repository.DeleteSourceAsync(source.Id);

            // Assert
            result.Should().BeTrue();

            var deletedSource = await _repository.GetSourceAsync(_testMangaId, "AniList");
            deletedSource.Should().BeNull();
        }

        [Fact]
        public async Task GetMangaIdsWithoutSourceAsync_ShouldReturnMangasWithoutSource()
        {
            // Arrange
            var manga2 = await _context.Mangas.Skip(1).FirstAsync();

            // Add source only for first manga
            await _repository.AddSourceAsync(_testMangaId, "AniList");

            // Act
            var results = await _repository.GetMangaIdsWithoutSourceAsync("AniList");

            // Assert
            results.Should().NotContain(_testMangaId);
            results.Should().Contain(manga2.MangaId);
        }

        [Fact]
        public async Task GetMangaIdsWithFailedSyncAsync_ShouldReturnFailedMangaIds()
        {
            // Arrange
            var source = await _repository.AddSourceAsync(_testMangaId, "AniList");
            await _repository.UpdateSyncStatusAsync(source.Id, SourceSyncStatus.Failed, error: "Error");

            // Act
            var results = await _repository.GetMangaIdsWithFailedSyncAsync("AniList");

            // Assert
            results.Should().Contain(_testMangaId);
        }

        [Fact]
        public async Task GetMangaIdsWithFailedSyncAsync_ShouldNotReturnSuccessfulSyncs()
        {
            // Arrange
            var source = await _repository.AddSourceAsync(_testMangaId, "AniList");
            await _repository.UpdateSyncStatusAsync(source.Id, SourceSyncStatus.Success);

            // Act
            var results = await _repository.GetMangaIdsWithFailedSyncAsync("AniList");

            // Assert
            results.Should().NotContain(_testMangaId);
        }

        [Fact]
        public async Task AddSourceAsync_ShouldThrow_WhenMangaDoesNotExist()
        {
            // Act
            var act = () => _repository.AddSourceAsync(999999, "AniList");

            // Assert
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*Manga*999999*does not exist*");
        }
    }
}
