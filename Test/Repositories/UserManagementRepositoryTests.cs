using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Test.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Test.Repositories
{
    [Trait("Category", "Repository")]
    [Collection("PostgreSqlContainer")]
    public class UserManagementRepositoryTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private readonly ITestOutputHelper _output;
        private AppDbContext _context = null!;
        private UserManager<User> _userManager = null!;
        private UserManagementRepository _repository = null!;
        private IServiceProvider _serviceProvider = null!;
        private IServiceScope _scope = null!;

        private string _testUser1Id = null!;
        private string _testUser2Id = null!;
        private string _deletedUserId = null!;
        private int _testMangaId;

        public UserManagementRepositoryTests(PostgreSqlContainerFixture fixture, ITestOutputHelper testOutput)
        {
            _fixture = fixture;
            _output = testOutput;
            _fixture.SetLogger(testOutput);
        }

        public async Task InitializeAsync()
        {
            // Ensure schema is initialized using the fixture's method
            await _fixture.EnsureBaseSeedAsync(db =>
            {
                new MangaTestDataGenerator().SeedBasicTestData(db);
                return Task.CompletedTask;
            });

            var services = new ServiceCollection();

            // Configure DbContext
            services.AddDbContext<AppDbContext>(options =>
                options.UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString()));

            // Configure Identity
            services.AddIdentity<User, IdentityRole>()
                .AddEntityFrameworkStores<AppDbContext>()
                .AddDefaultTokenProviders();

            // Configure logging
            services.AddLogging();

            _serviceProvider = services.BuildServiceProvider();
            _scope = _serviceProvider.CreateScope();

            _context = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
            _userManager = _scope.ServiceProvider.GetRequiredService<UserManager<User>>();

            _repository = new UserManagementRepository(_userManager, _context);

            // Seed test data
            await SeedTestData();
        }

        private async Task SeedTestData()
        {
            var roleManager = _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

            // Create roles
            foreach (var role in new[] { "Admin", "Mod", "Editor", "User" })
            {
                if (!await roleManager.RoleExistsAsync(role))
                {
                    await roleManager.CreateAsync(new IdentityRole(role));
                }
            }

            // Create test user 1 (regular user with activity)
            var existingUser1 = await _userManager.FindByEmailAsync("repotest1@test.com");
            if (existingUser1 == null)
            {
                var user1 = new User
                {
                    UserName = "repotest1",
                    Email = "repotest1@test.com",
                    EmailConfirmed = true
                };
                await _userManager.CreateAsync(user1, "Password123!");
                await _userManager.AddToRoleAsync(user1, "User");
                _testUser1Id = user1.Id;
            }
            else
            {
                _testUser1Id = existingUser1.Id;
            }

            // Create test user 2 (editor, locked)
            var existingUser2 = await _userManager.FindByEmailAsync("repotest2@test.com");
            if (existingUser2 == null)
            {
                var user2 = new User
                {
                    UserName = "repotest2",
                    Email = "repotest2@test.com",
                    EmailConfirmed = true
                };
                await _userManager.CreateAsync(user2, "Password123!");
                await _userManager.AddToRoleAsync(user2, "Editor");
                await _userManager.SetLockoutEndDateAsync(user2, DateTimeOffset.MaxValue);
                _testUser2Id = user2.Id;
            }
            else
            {
                _testUser2Id = existingUser2.Id;
            }

            // Create soft-deleted user
            var existingDeletedUser = await _userManager.FindByEmailAsync("repotestdeleted@test.com");
            if (existingDeletedUser == null)
            {
                var deletedUser = new User
                {
                    UserName = "repotestdeleted",
                    Email = "repotestdeleted@test.com",
                    EmailConfirmed = true,
                    IsDeleted = true,
                    DeletedAt = DateTimeOffset.UtcNow.AddDays(-1)
                };
                await _userManager.CreateAsync(deletedUser, "Password123!");
                await _userManager.AddToRoleAsync(deletedUser, "User");
                _deletedUserId = deletedUser.Id;
            }
            else
            {
                _deletedUserId = existingDeletedUser.Id;
            }

            // Seed manga if not exists
            var manga = await _context.Mangas.FirstOrDefaultAsync();
            if (manga == null)
            {
                manga = new Manga
                {
                    Title = "Test Manga for UserManagement",
                    Status = "Processed",
                    TotalPages = 100,
                    FilePath = "/test/manga/usermanagement.zip"
                };
                _context.Mangas.Add(manga);
                await _context.SaveChangesAsync();
            }
            _testMangaId = manga.MangaId;

            // Add activity for test user 1
            var existingFavorite = await _context.Favorites.FirstOrDefaultAsync(f => f.UserId == _testUser1Id);
            if (existingFavorite == null)
            {
                // Create category first
                var category = new FavoriteCategory { UserId = _testUser1Id, Name = "RepoTestCategory" };
                _context.FavoriteCategories.Add(category);
                await _context.SaveChangesAsync();

                _context.Favorites.Add(new Favorite
                {
                    UserId = _testUser1Id,
                    MangaId = _testMangaId,
                    FavoriteCategoryId = category.FavoriteCategoryId,
                    DateAdded = DateTimeOffset.UtcNow
                });
            }

            var existingProgress = await _context.UserReadingProgress.FirstOrDefaultAsync(p => p.UserId == _testUser1Id);
            if (existingProgress == null)
            {
                _context.UserReadingProgress.Add(new UserReadingProgress
                {
                    UserId = _testUser1Id,
                    MangaId = _testMangaId,
                    CurrentPage = 25,
                    TotalPagesRead = 25,
                    StartedAt = DateTimeOffset.UtcNow.AddDays(-5),
                    LastReadAt = DateTimeOffset.UtcNow,
                    TotalReadingTimeSeconds = 1800,
                    IsCompleted = false
                });
            }

            var existingRating = await _context.UserMangaRatings.FirstOrDefaultAsync(r => r.UserId == _testUser1Id);
            if (existingRating == null)
            {
                _context.UserMangaRatings.Add(new UserMangaRating
                {
                    UserId = _testUser1Id,
                    MangaId = _testMangaId,
                    RatingValue = 4
                });
            }

            await _context.SaveChangesAsync();
        }

        public async Task DisposeAsync()
        {
            _scope?.Dispose();
            if (_serviceProvider is IDisposable disposable)
            {
                disposable.Dispose();
            }
            await Task.CompletedTask;
        }

        #region GetUsersAsync Tests

        [Fact]
        public async Task GetUsersAsync_ShouldReturnUsers_WhenNoFilters()
        {
            // Act
            var (users, totalCount) = await _repository.GetUsersAsync(null, null, null, false, 1, 20);

            // Assert
            users.Should().NotBeEmpty();
            totalCount.Should().BeGreaterThan(0);
        }

        [Fact]
        public async Task GetUsersAsync_ShouldFilterBySearchTerm_Username()
        {
            // Act
            var (users, _) = await _repository.GetUsersAsync("repotest1", null, null, false, 1, 20);

            // Assert
            users.Should().Contain(u => u.Username == "repotest1");
        }

        [Fact]
        public async Task GetUsersAsync_ShouldFilterBySearchTerm_Email()
        {
            // Act
            var (users, _) = await _repository.GetUsersAsync("repotest1@test.com", null, null, false, 1, 20);

            // Assert
            users.Should().Contain(u => u.Email == "repotest1@test.com");
        }

        [Fact]
        public async Task GetUsersAsync_ShouldFilterByRole()
        {
            // Act
            var (users, _) = await _repository.GetUsersAsync(null, "Editor", null, false, 1, 20);

            // Assert
            users.Should().OnlyContain(u => u.Roles.Contains("Editor"));
        }

        [Fact]
        public async Task GetUsersAsync_ShouldFilterByLockedStatus_LockedOnly()
        {
            // Act
            var (users, _) = await _repository.GetUsersAsync(null, null, true, false, 1, 20);

            // Assert
            users.Should().OnlyContain(u => u.IsLockedOut);
        }

        [Fact]
        public async Task GetUsersAsync_ShouldFilterByLockedStatus_ActiveOnly()
        {
            // Act
            var (users, _) = await _repository.GetUsersAsync(null, null, false, false, 1, 20);

            // Assert
            users.Should().OnlyContain(u => !u.IsLockedOut);
        }

        [Fact]
        public async Task GetUsersAsync_ShouldExcludeDeletedUsers_ByDefault()
        {
            // Act
            var (users, _) = await _repository.GetUsersAsync(null, null, null, false, 1, 100);

            // Assert
            users.Should().NotContain(u => u.IsDeleted);
        }

        [Fact]
        public async Task GetUsersAsync_ShouldIncludeDeletedUsers_WhenRequested()
        {
            // Act
            var (users, _) = await _repository.GetUsersAsync(null, null, null, true, 1, 100);

            // Assert
            users.Should().Contain(u => u.IsDeleted);
        }

        [Fact]
        public async Task GetUsersAsync_ShouldRespectPagination()
        {
            // Act
            var (users, totalCount) = await _repository.GetUsersAsync(null, null, null, true, 1, 1);

            // Assert
            users.Should().HaveCount(1);
            totalCount.Should().BeGreaterThan(1);
        }

        [Fact]
        public async Task GetUsersAsync_ShouldIncludeActivityStats()
        {
            // Act
            var (users, _) = await _repository.GetUsersAsync("repotest1", null, null, false, 1, 20);

            // Assert
            var user = users.First(u => u.Username == "repotest1");
            user.FavoritesCount.Should().BeGreaterThanOrEqualTo(1);
            user.ReadingProgressCount.Should().BeGreaterThanOrEqualTo(1);
            user.RatingsCount.Should().BeGreaterThanOrEqualTo(1);
            user.TotalReadingTimeSeconds.Should().BeGreaterThan(0);
        }

        #endregion

        #region GetUserDetailAsync Tests

        [Fact]
        public async Task GetUserDetailAsync_ShouldReturnUser_WhenExists()
        {
            // Act
            var user = await _repository.GetUserDetailAsync(_testUser1Id);

            // Assert
            user.Should().NotBeNull();
            user!.Username.Should().Be("repotest1");
            user.Email.Should().Be("repotest1@test.com");
        }

        [Fact]
        public async Task GetUserDetailAsync_ShouldReturnNull_WhenNotExists()
        {
            // Act
            var user = await _repository.GetUserDetailAsync("nonexistent-id");

            // Assert
            user.Should().BeNull();
        }

        [Fact]
        public async Task GetUserDetailAsync_ShouldIncludeRoles()
        {
            // Act
            var user = await _repository.GetUserDetailAsync(_testUser1Id);

            // Assert
            user.Should().NotBeNull();
            user!.Roles.Should().Contain("User");
        }

        [Fact]
        public async Task GetUserDetailAsync_ShouldIncludeLockoutStatus()
        {
            // Act
            var user = await _repository.GetUserDetailAsync(_testUser2Id);

            // Assert
            user.Should().NotBeNull();
            user!.IsLockedOut.Should().BeTrue();
        }

        [Fact]
        public async Task GetUserDetailAsync_ShouldIncludeRecentFavorites()
        {
            // Act
            var user = await _repository.GetUserDetailAsync(_testUser1Id);

            // Assert
            user.Should().NotBeNull();
            user!.RecentFavorites.Should().NotBeEmpty();
            user.RecentFavorites.First().MangaId.Should().Be(_testMangaId);
        }

        [Fact]
        public async Task GetUserDetailAsync_ShouldIncludeRecentReadingProgress()
        {
            // Act
            var user = await _repository.GetUserDetailAsync(_testUser1Id);

            // Assert
            user.Should().NotBeNull();
            user!.RecentReadingProgress.Should().NotBeEmpty();
            user.RecentReadingProgress.First().MangaId.Should().Be(_testMangaId);
            user.RecentReadingProgress.First().CurrentPage.Should().Be(25);
        }

        [Fact]
        public async Task GetUserDetailAsync_ShouldIncludeRecentRatings()
        {
            // Act
            var user = await _repository.GetUserDetailAsync(_testUser1Id);

            // Assert
            user.Should().NotBeNull();
            user!.RecentRatings.Should().NotBeEmpty();
            user.RecentRatings.First().MangaId.Should().Be(_testMangaId);
            user.RecentRatings.First().RatingValue.Should().Be(4);
        }

        [Fact]
        public async Task GetUserDetailAsync_ShouldShowDeletedStatus()
        {
            // Act
            var user = await _repository.GetUserDetailAsync(_deletedUserId);

            // Assert
            user.Should().NotBeNull();
            user!.IsDeleted.Should().BeTrue();
            user.DeletedAt.Should().NotBeNull();
        }

        #endregion

        #region GetUserStatsAsync Tests

        [Fact]
        public async Task GetUserStatsAsync_ShouldReturnCorrectFavoritesCount()
        {
            // Act
            var stats = await _repository.GetUserStatsAsync(_testUser1Id);

            // Assert
            stats.FavoritesCount.Should().BeGreaterThanOrEqualTo(1);
        }

        [Fact]
        public async Task GetUserStatsAsync_ShouldReturnCorrectReadingProgressCount()
        {
            // Act
            var stats = await _repository.GetUserStatsAsync(_testUser1Id);

            // Assert
            stats.ReadingProgressCount.Should().BeGreaterThanOrEqualTo(1);
        }

        [Fact]
        public async Task GetUserStatsAsync_ShouldReturnCorrectRatingsCount()
        {
            // Act
            var stats = await _repository.GetUserStatsAsync(_testUser1Id);

            // Assert
            stats.RatingsCount.Should().BeGreaterThanOrEqualTo(1);
        }

        [Fact]
        public async Task GetUserStatsAsync_ShouldReturnCorrectTotalReadingTime()
        {
            // Act
            var stats = await _repository.GetUserStatsAsync(_testUser1Id);

            // Assert
            stats.TotalReadingTime.Should().BeGreaterThanOrEqualTo(1800);
        }

        [Fact]
        public async Task GetUserStatsAsync_ShouldReturnZeros_ForUserWithNoActivity()
        {
            // Act
            var stats = await _repository.GetUserStatsAsync(_testUser2Id);

            // Assert
            stats.FavoritesCount.Should().Be(0);
            stats.ReadingProgressCount.Should().Be(0);
            stats.RatingsCount.Should().Be(0);
        }

        [Fact]
        public async Task GetUsersAsync_ShouldFilterByRole_WithCorrectTotalCount()
        {
            // Act - filter to "Editor" role (only testUser2)
            var (users, totalCount) = await _repository.GetUsersAsync(null, "Editor", null, false, 1, 50);

            // Assert
            totalCount.Should().BeGreaterThan(0);
            users.Should().AllSatisfy(u => u.Roles.Should().Contain("Editor"));
            users.Count.Should().Be(totalCount);
        }

        [Fact]
        public async Task GetUsersAsync_ShouldReturnEmpty_WhenRoleDoesNotExist()
        {
            // Act
            var (users, totalCount) = await _repository.GetUsersAsync(null, "NonExistentRole", null, false, 1, 50);

            // Assert
            users.Should().BeEmpty();
            totalCount.Should().Be(0);
        }

        [Fact]
        public async Task GetUsersAsync_RoleFilter_ShouldPaginateCorrectly()
        {
            // Act - page size of 1 with role filter
            var (usersPage1, totalCount) = await _repository.GetUsersAsync(null, "User", null, false, 1, 1);

            // Assert
            usersPage1.Count.Should().BeLessThanOrEqualTo(1);
            totalCount.Should().BeGreaterThanOrEqualTo(1);
        }

        #endregion
    }
}
