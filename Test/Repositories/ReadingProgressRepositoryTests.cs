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
    public class ReadingProgressRepositoryTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private AppDbContext _context = null!;
        private ReadingProgressRepository _repository = null!;
        private string _testUserId = null!;
        private int _testMangaId;

        public ReadingProgressRepositoryTests(PostgreSqlContainerFixture fixture, ITestOutputHelper testOutput)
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
            _repository = new ReadingProgressRepository(_context);

            await _fixture.EnsureBaseSeedAsync(db =>
            {
                new MangaTestDataGenerator().SeedBasicTestData(db);
                return Task.CompletedTask;
            });

            // Use a fixed test user ID - create user if it doesn't exist
            _testUserId = "test-reading-progress-user";
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == _testUserId);
            if (user == null)
            {
                user = new User
                {
                    Id = _testUserId,
                    UserName = "readingprogresstest",
                    NormalizedUserName = "READINGPROGRESSTEST",
                    Email = "readingprogress@test.com",
                    NormalizedEmail = "READINGPROGRESS@TEST.COM",
                    EmailConfirmed = true
                };
                _context.Users.Add(user);
                await _context.SaveChangesAsync();
            }

            var manga = await _context.Mangas.FirstAsync();
            _testMangaId = manga.MangaId;

            // Clean up any existing progress for this user/manga
            var existingProgress = await _context.UserReadingProgress
                .Where(p => p.UserId == _testUserId)
                .ToListAsync();
            _context.UserReadingProgress.RemoveRange(existingProgress);

            var existingSessions = await _context.UserReadingSessions
                .Where(s => s.UserId == _testUserId)
                .ToListAsync();
            _context.UserReadingSessions.RemoveRange(existingSessions);

            await _context.SaveChangesAsync();
        }

        public async Task DisposeAsync()
        {
            await _context.DisposeAsync();
        }

        #region Reading Progress Tests

        [Fact]
        public async Task GetProgressAsync_ShouldReturnNull_WhenNoProgressExists()
        {
            // Act
            var result = await _repository.GetProgressAsync(_testUserId, _testMangaId);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task CreateOrUpdateProgressAsync_ShouldCreateNewProgress()
        {
            // Arrange
            var currentPage = 5;

            // Act
            var result = await _repository.CreateOrUpdateProgressAsync(_testUserId, _testMangaId, currentPage);

            // Assert
            result.Should().NotBeNull();
            result.UserId.Should().Be(_testUserId);
            result.MangaId.Should().Be(_testMangaId);
            result.CurrentPage.Should().Be(currentPage);
            result.TotalPagesRead.Should().Be(currentPage);
            result.StartedAt.Should().NotBeNull();
            result.LastReadAt.Should().NotBeNull();
            result.IsCompleted.Should().BeFalse();
        }

        [Fact]
        public async Task CreateOrUpdateProgressAsync_ShouldUpdateExistingProgress()
        {
            // Arrange
            await _repository.CreateOrUpdateProgressAsync(_testUserId, _testMangaId, 5);

            // Act
            var result = await _repository.CreateOrUpdateProgressAsync(_testUserId, _testMangaId, 10);

            // Assert
            result.CurrentPage.Should().Be(10);
            result.TotalPagesRead.Should().Be(10); // 5 + (10-5)
        }

        [Fact]
        public async Task CreateOrUpdateProgressAsync_ShouldTrackReadingTime()
        {
            // Arrange
            await _repository.CreateOrUpdateProgressAsync(_testUserId, _testMangaId, 5, sessionDurationSeconds: 60);

            // Act
            var result = await _repository.CreateOrUpdateProgressAsync(_testUserId, _testMangaId, 10, sessionDurationSeconds: 120);

            // Assert
            result.TotalReadingTimeSeconds.Should().Be(180); // 60 + 120
        }

        [Fact]
        public async Task MarkCompletedAsync_ShouldSetCompletedFlag()
        {
            // Arrange
            await _repository.CreateOrUpdateProgressAsync(_testUserId, _testMangaId, 100);

            // Act
            var result = await _repository.MarkCompletedAsync(_testUserId, _testMangaId);

            // Assert
            result.Should().NotBeNull();
            result!.IsCompleted.Should().BeTrue();
            result.CompletedAt.Should().NotBeNull();
        }

        [Fact]
        public async Task MarkCompletedAsync_ShouldReturnNull_WhenNoProgressExists()
        {
            // Act
            var result = await _repository.MarkCompletedAsync(_testUserId, 99999);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task DeleteProgressAsync_ShouldRemoveProgress()
        {
            // Arrange
            await _repository.CreateOrUpdateProgressAsync(_testUserId, _testMangaId, 5);

            // Act
            var result = await _repository.DeleteProgressAsync(_testUserId, _testMangaId);

            // Assert
            result.Should().BeTrue();

            var progress = await _repository.GetProgressAsync(_testUserId, _testMangaId);
            progress.Should().BeNull();
        }

        [Fact]
        public async Task GetAllProgressAsync_ShouldReturnUserProgress()
        {
            // Arrange
            var manga2 = await _context.Mangas.Skip(1).FirstAsync();
            await _repository.CreateOrUpdateProgressAsync(_testUserId, _testMangaId, 5);
            await _repository.CreateOrUpdateProgressAsync(_testUserId, manga2.MangaId, 10);

            // Act
            var results = await _repository.GetAllProgressAsync(_testUserId);

            // Assert
            results.Should().HaveCount(2);
        }

        #endregion

        #region Reading Session Tests

        [Fact]
        public async Task StartSessionAsync_ShouldCreateNewSession()
        {
            // Arrange
            var startPage = 1;

            // Act
            var result = await _repository.StartSessionAsync(_testUserId, _testMangaId, startPage);

            // Assert
            result.Should().NotBeNull();
            result.UserId.Should().Be(_testUserId);
            result.MangaId.Should().Be(_testMangaId);
            result.StartPage.Should().Be(startPage);
            result.EndedAt.Should().BeNull();
        }

        [Fact]
        public async Task EndSessionAsync_ShouldCompleteSession()
        {
            // Arrange
            var session = await _repository.StartSessionAsync(_testUserId, _testMangaId, 1);
            await Task.Delay(100); // Small delay to ensure duration > 0

            // Act
            var result = await _repository.EndSessionAsync(_testUserId, session.Id, 10);

            // Assert
            result.Should().NotBeNull();
            result!.EndPage.Should().Be(10);
            result.EndedAt.Should().NotBeNull();
            result.PagesRead.Should().Be(9); // |10 - 1|
            result.DurationSeconds.Should().BeGreaterThanOrEqualTo(0);
        }

        [Fact]
        public async Task EndSessionAsync_ShouldReturnNull_WhenSessionBelongsToAnotherUser()
        {
            // Arrange
            var otherUserId = "other-reading-progress-user";
            if (!await _context.Users.AnyAsync(u => u.Id == otherUserId))
            {
                _context.Users.Add(new User
                {
                    Id = otherUserId,
                    UserName = "otherreadingprogress",
                    NormalizedUserName = "OTHERREADINGPROGRESS",
                    Email = "otherreadingprogress@test.com",
                    NormalizedEmail = "OTHERREADINGPROGRESS@TEST.COM",
                    EmailConfirmed = true
                });
                await _context.SaveChangesAsync();
            }

            var session = await _repository.StartSessionAsync(otherUserId, _testMangaId, 1);

            // Act
            var result = await _repository.EndSessionAsync(_testUserId, session.Id, 10);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetActiveSessionAsync_ShouldReturnActiveSession()
        {
            // Arrange
            await _repository.StartSessionAsync(_testUserId, _testMangaId, 1);

            // Act
            var result = await _repository.GetActiveSessionAsync(_testUserId, _testMangaId);

            // Assert
            result.Should().NotBeNull();
            result!.EndedAt.Should().BeNull();
        }

        [Fact]
        public async Task GetActiveSessionAsync_ShouldReturnNull_WhenNoActiveSession()
        {
            // Arrange
            var session = await _repository.StartSessionAsync(_testUserId, _testMangaId, 1);
            await _repository.EndSessionAsync(_testUserId, session.Id, 10);

            // Act
            var result = await _repository.GetActiveSessionAsync(_testUserId, _testMangaId);

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetSessionHistoryAsync_ShouldReturnSessions()
        {
            // Arrange
            var session1 = await _repository.StartSessionAsync(_testUserId, _testMangaId, 1);
            await _repository.EndSessionAsync(_testUserId, session1.Id, 5);

            var session2 = await _repository.StartSessionAsync(_testUserId, _testMangaId, 5);
            await _repository.EndSessionAsync(_testUserId, session2.Id, 10);

            // Act
            var results = await _repository.GetSessionHistoryAsync(_testUserId);

            // Assert
            results.Should().HaveCount(2);
            results.First().StartedAt.Should().BeAfter(results.Last().StartedAt); // Ordered by desc
        }

        [Fact]
        public async Task GetSessionHistoryAsync_ShouldFilterByManga()
        {
            // Arrange
            var manga2 = await _context.Mangas.Skip(1).FirstAsync();

            var session1 = await _repository.StartSessionAsync(_testUserId, _testMangaId, 1);
            await _repository.EndSessionAsync(_testUserId, session1.Id, 5);

            var session2 = await _repository.StartSessionAsync(_testUserId, manga2.MangaId, 1);
            await _repository.EndSessionAsync(_testUserId, session2.Id, 10);

            // Act
            var results = await _repository.GetSessionHistoryAsync(_testUserId, _testMangaId);

            // Assert
            results.Should().HaveCount(1);
            results.First().MangaId.Should().Be(_testMangaId);
        }

        #endregion
    }
}
