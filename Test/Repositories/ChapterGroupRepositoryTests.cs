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
    public class ChapterGroupRepositoryTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private AppDbContext _context = null!;
        private ChapterGroupRepository _repository = null!;
        private int _testMangaId1;
        private int _testMangaId2;
        private int _testMangaId3;

        public ChapterGroupRepositoryTests(PostgreSqlContainerFixture fixture, ITestOutputHelper testOutput)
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
            _repository = new ChapterGroupRepository(_context);

            await _fixture.EnsureBaseSeedAsync(db =>
            {
                new MangaTestDataGenerator().SeedBasicTestData(db);
                return Task.CompletedTask;
            });

            var mangas = await _context.Mangas.Take(3).ToListAsync();
            _testMangaId1 = mangas[0].MangaId;
            _testMangaId2 = mangas[1].MangaId;
            _testMangaId3 = mangas[2].MangaId;

            // Clean up any existing chapter groups and links
            var existingLinks = await _context.MangaChapterLinks.ToListAsync();
            _context.MangaChapterLinks.RemoveRange(existingLinks);

            var existingGroups = await _context.MangaChapterGroups.ToListAsync();
            _context.MangaChapterGroups.RemoveRange(existingGroups);

            await _context.SaveChangesAsync();
        }

        public async Task DisposeAsync()
        {
            await _context.DisposeAsync();
        }

        #region Chapter Group Tests

        [Fact]
        public async Task CreateGroupAsync_ShouldCreateNewGroup()
        {
            // Act
            var result = await _repository.CreateGroupAsync("Test Series", "A test series description");

            // Assert
            result.Should().NotBeNull();
            result.Title.Should().Be("Test Series");
            result.Description.Should().Be("A test series description");
            result.CreatedAt.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5));
        }

        [Fact]
        public async Task GetGroupAsync_ShouldReturnGroupWithChapters()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("Test Series");
            await _repository.LinkMangaAsync(group.Id, _testMangaId1, 1, "Chapter 1");
            await _repository.LinkMangaAsync(group.Id, _testMangaId2, 2, "Chapter 2");

            // Act
            var result = await _repository.GetGroupAsync(group.Id);

            // Assert
            result.Should().NotBeNull();
            result!.Title.Should().Be("Test Series");
            result.Chapters.Should().HaveCount(2);
            result.Chapters[0].ChapterNumber.Should().Be(1);
            result.Chapters[1].ChapterNumber.Should().Be(2);
        }

        [Fact]
        public async Task GetGroupAsync_ShouldReturnNull_WhenGroupNotExists()
        {
            // Act
            var result = await _repository.GetGroupAsync(99999);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetAllGroupsAsync_ShouldReturnAllGroups()
        {
            // Arrange
            await _repository.CreateGroupAsync("Series A");
            await _repository.CreateGroupAsync("Series B");

            // Act
            var results = await _repository.GetAllGroupsAsync();

            // Assert
            results.Should().HaveCount(2);
        }

        [Fact]
        public async Task UpdateGroupAsync_ShouldUpdateGroup()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("Old Title");

            // Act
            var result = await _repository.UpdateGroupAsync(group.Id, "New Title", "New description");

            // Assert
            result.Should().NotBeNull();
            result!.Title.Should().Be("New Title");
            result.Description.Should().Be("New description");
            result.UpdatedAt.Should().NotBeNull();
        }

        [Fact]
        public async Task DeleteGroupAsync_ShouldDeleteGroupAndLinks()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("Test Series");
            await _repository.LinkMangaAsync(group.Id, _testMangaId1, 1);

            // Act
            var result = await _repository.DeleteGroupAsync(group.Id);

            // Assert
            result.Should().BeTrue();

            var deletedGroup = await _repository.GetGroupAsync(group.Id);
            deletedGroup.Should().BeNull();

            // Verify links are also deleted
            var links = await _context.MangaChapterLinks
                .Where(l => l.ChapterGroupId == group.Id)
                .ToListAsync();
            links.Should().BeEmpty();
        }

        #endregion

        #region Chapter Link Tests

        [Fact]
        public async Task LinkMangaAsync_ShouldCreateLink()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("Test Series");

            // Act
            var result = await _repository.LinkMangaAsync(group.Id, _testMangaId1, 1, "Chapter 1");

            // Assert
            result.Should().NotBeNull();
            result.ChapterGroupId.Should().Be(group.Id);
            result.MangaId.Should().Be(_testMangaId1);
            result.ChapterNumber.Should().Be(1);
            result.ChapterTitle.Should().Be("Chapter 1");
        }

        [Fact]
        public async Task LinkMangaAsync_ShouldUpdateExistingLink()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("Test Series");
            await _repository.LinkMangaAsync(group.Id, _testMangaId1, 1, "Chapter 1");

            // Act
            var result = await _repository.LinkMangaAsync(group.Id, _testMangaId1, 5, "Updated Title");

            // Assert
            result.ChapterNumber.Should().Be(5);
            result.ChapterTitle.Should().Be("Updated Title");

            // Verify only one link exists
            var groupDto = await _repository.GetGroupAsync(group.Id);
            groupDto!.Chapters.Should().HaveCount(1);
        }

        [Fact]
        public async Task LinkMangaAsync_ShouldThrow_WhenChapterNumberTaken()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("Test Series");
            await _repository.LinkMangaAsync(group.Id, _testMangaId1, 1);

            // Act & Assert
            var act = async () => await _repository.LinkMangaAsync(group.Id, _testMangaId2, 1);
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*Chapter number 1 is already assigned*");
        }

        [Fact]
        public async Task UnlinkMangaAsync_ShouldRemoveLink()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("Test Series");
            await _repository.LinkMangaAsync(group.Id, _testMangaId1, 1);
            await _repository.LinkMangaAsync(group.Id, _testMangaId2, 2);

            // Act
            var result = await _repository.UnlinkMangaAsync(group.Id, _testMangaId1);

            // Assert
            result.Should().BeTrue();

            var groupDto = await _repository.GetGroupAsync(group.Id);
            groupDto!.Chapters.Should().HaveCount(1);
            groupDto.Chapters[0].MangaId.Should().Be(_testMangaId2);
        }

        [Fact]
        public async Task ReorderChaptersAsync_ShouldReorderChapters()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("Test Series");
            await _repository.LinkMangaAsync(group.Id, _testMangaId1, 1);
            await _repository.LinkMangaAsync(group.Id, _testMangaId2, 2);
            await _repository.LinkMangaAsync(group.Id, _testMangaId3, 3);

            var newOrder = new[]
            {
                (_testMangaId3, 1),
                (_testMangaId1, 2),
                (_testMangaId2, 3)
            };

            // Act
            var result = await _repository.ReorderChaptersAsync(group.Id, newOrder);

            // Assert
            result.Should().BeTrue();

            var groupDto = await _repository.GetGroupAsync(group.Id);
            groupDto!.Chapters[0].MangaId.Should().Be(_testMangaId3);
            groupDto.Chapters[0].ChapterNumber.Should().Be(1);
            groupDto.Chapters[1].MangaId.Should().Be(_testMangaId1);
            groupDto.Chapters[1].ChapterNumber.Should().Be(2);
            groupDto.Chapters[2].MangaId.Should().Be(_testMangaId2);
            groupDto.Chapters[2].ChapterNumber.Should().Be(3);
        }

        [Fact]
        public async Task ReorderChaptersAsync_ShouldThrow_WhenMangaIdsMismatch()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("Test Series");
            await _repository.LinkMangaAsync(group.Id, _testMangaId1, 1);
            await _repository.LinkMangaAsync(group.Id, _testMangaId2, 2);

            var newOrder = new[]
            {
                (_testMangaId1, 1),
                (99999, 2) // Invalid manga ID
            };

            // Act & Assert
            var act = async () => await _repository.ReorderChaptersAsync(group.Id, newOrder);
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*same manga IDs*");
        }

        [Fact]
        public async Task ReorderChaptersAsync_ShouldThrow_WhenDuplicateChapterNumbers()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("Test Series");
            await _repository.LinkMangaAsync(group.Id, _testMangaId1, 1);
            await _repository.LinkMangaAsync(group.Id, _testMangaId2, 2);

            var newOrder = new[]
            {
                (_testMangaId1, 1),
                (_testMangaId2, 1) // Duplicate chapter number
            };

            // Act & Assert
            var act = async () => await _repository.ReorderChaptersAsync(group.Id, newOrder);
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*must be unique*");
        }

        [Fact]
        public async Task GetGroupForMangaAsync_ShouldReturnGroupContainingManga()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("Test Series");
            await _repository.LinkMangaAsync(group.Id, _testMangaId1, 1);
            await _repository.LinkMangaAsync(group.Id, _testMangaId2, 2);

            // Act
            var result = await _repository.GetGroupForMangaAsync(_testMangaId2);

            // Assert
            result.Should().NotBeNull();
            result!.Id.Should().Be(group.Id);
            result.Chapters.Should().HaveCount(2);
        }

        [Fact]
        public async Task GetGroupForMangaAsync_ShouldReturnNull_WhenMangaNotInAnyGroup()
        {
            // Act
            var result = await _repository.GetGroupForMangaAsync(_testMangaId1);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task LinkMangaAsync_ShouldThrow_WhenGroupDoesNotExist()
        {
            // Act
            var act = () => _repository.LinkMangaAsync(999999, _testMangaId1, 1);

            // Assert
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*group*999999*does not exist*");
        }

        [Fact]
        public async Task LinkMangaAsync_ShouldThrow_WhenMangaDoesNotExist()
        {
            // Arrange
            var group = await _repository.CreateGroupAsync("FK Test Group");

            // Act
            var act = () => _repository.LinkMangaAsync(group.Id, 999999, 1);

            // Assert
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*Manga*999999*does not exist*");
        }

        #endregion
    }
}
