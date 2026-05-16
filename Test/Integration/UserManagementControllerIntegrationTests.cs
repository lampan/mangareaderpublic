using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Controller")]
    public class UserManagementControllerIntegrationTests : AuthenticationIntegrationTestBase
    {
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private string _testUserId = null!;
        private string _testUser2Id = null!;
        private int _testMangaId;

        public UserManagementControllerIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        protected override async Task SeedDatabase(AppDbContext dbContext)
        {
            await base.SeedDatabase(dbContext);

            using var scope = Factory!.Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var scopedDbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Create additional roles (Admin and User already exist from base)
            foreach (var role in new[] { "Mod", "Editor" })
            {
                if (!await roleManager.RoleExistsAsync(role))
                {
                    var result = await roleManager.CreateAsync(new IdentityRole(role));
                    if (!result.Succeeded)
                        throw new Exception($"Failed to create role {role}: {string.Join(", ", result.Errors.Select(e => e.Description))}");
                }
            }

            // Create or get test user 1 (regular user)
            var user1 = await userManager.FindByEmailAsync("testuser1@test.com");
            if (user1 == null)
            {
                user1 = new User { UserName = "testuser1", Email = "testuser1@test.com", EmailConfirmed = true };
                var createResult1 = await userManager.CreateAsync(user1, "Password123!");
                if (!createResult1.Succeeded)
                    throw new Exception($"Failed to create user1: {string.Join(", ", createResult1.Errors.Select(e => e.Description))}");

                var roleResult1 = await userManager.AddToRoleAsync(user1, "User");
                if (!roleResult1.Succeeded)
                    throw new Exception($"Failed to add user1 to role: {string.Join(", ", roleResult1.Errors.Select(e => e.Description))}");
            }
            _testUserId = user1.Id;

            // Create or get test user 2 (editor)
            var user2 = await userManager.FindByEmailAsync("testuser2@test.com");
            if (user2 == null)
            {
                user2 = new User { UserName = "testuser2", Email = "testuser2@test.com", EmailConfirmed = true };
                var createResult2 = await userManager.CreateAsync(user2, "Password123!");
                if (!createResult2.Succeeded)
                    throw new Exception($"Failed to create user2: {string.Join(", ", createResult2.Errors.Select(e => e.Description))}");

                var roleResult2 = await userManager.AddToRoleAsync(user2, "Editor");
                if (!roleResult2.Succeeded)
                    throw new Exception($"Failed to add user2 to role: {string.Join(", ", roleResult2.Errors.Select(e => e.Description))}");
            }
            _testUser2Id = user2.Id;

            // Get test manga for activity testing
            _testMangaId = (await scopedDbContext.Mangas.FirstAsync()).MangaId;

            // Get or create category for test user 1
            var category = await scopedDbContext.FavoriteCategories
                .FirstOrDefaultAsync(c => c.UserId == _testUserId && c.Name == "TestCategory");

            if (category == null)
            {
                category = new FavoriteCategory { UserId = _testUserId, Name = "TestCategory" };
                scopedDbContext.FavoriteCategories.Add(category);
                await scopedDbContext.SaveChangesAsync();
            }

            // Add favorite if not exists
            var existingFavorite = await scopedDbContext.Favorites
                .FirstOrDefaultAsync(f => f.UserId == _testUserId && f.MangaId == _testMangaId);

            if (existingFavorite == null)
            {
                scopedDbContext.Favorites.Add(new Favorite
                {
                    UserId = _testUserId,
                    MangaId = _testMangaId,
                    FavoriteCategoryId = category.FavoriteCategoryId,
                    DateAdded = DateTimeOffset.UtcNow
                });
            }

            // Add reading progress if not exists
            var existingProgress = await scopedDbContext.UserReadingProgress
                .FirstOrDefaultAsync(p => p.UserId == _testUserId && p.MangaId == _testMangaId);

            if (existingProgress == null)
            {
                scopedDbContext.UserReadingProgress.Add(new UserReadingProgress
                {
                    UserId = _testUserId,
                    MangaId = _testMangaId,
                    CurrentPage = 5,
                    TotalPagesRead = 5,
                    StartedAt = DateTimeOffset.UtcNow,
                    LastReadAt = DateTimeOffset.UtcNow,
                    TotalReadingTimeSeconds = 300
                });
            }

            // Add rating if not exists
            var existingRating = await scopedDbContext.UserMangaRatings
                .FirstOrDefaultAsync(r => r.UserId == _testUserId && r.MangaId == _testMangaId);

            if (existingRating == null)
            {
                scopedDbContext.UserMangaRatings.Add(new UserMangaRating
                {
                    UserId = _testUserId,
                    MangaId = _testMangaId,
                    RatingValue = 4
                });
            }

            await scopedDbContext.SaveChangesAsync();
        }

        #region GetUsers Tests

        [Fact]
        public async Task GetUsers_ShouldReturnUserList_WhenCalledByAdmin()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.GetAsync("/api/admin/users");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = await response.Content.ReadFromJsonAsync<PagedUserResponse>(_jsonOptions);
            result.Should().NotBeNull();
            result!.Users.Should().NotBeEmpty();
            result.TotalCount.Should().BeGreaterThan(0);
        }

        [Fact]
        public async Task GetUsers_ShouldReturn401_WhenNotAuthenticated()
        {
            // Act
            var response = await Client!.GetAsync("/api/admin/users");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task GetUsers_ShouldFilterBySearchTerm()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.GetAsync("/api/admin/users?search=testuser1");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = await response.Content.ReadFromJsonAsync<PagedUserResponse>(_jsonOptions);
            result.Should().NotBeNull();
            result!.Users.Should().Contain(u => u.Username == "testuser1");
        }

        [Fact]
        public async Task GetUsers_ShouldFilterByRole()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.GetAsync("/api/admin/users?role=Editor");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = await response.Content.ReadFromJsonAsync<PagedUserResponse>(_jsonOptions);
            result.Should().NotBeNull();
            result!.Users.Should().OnlyContain(u => u.Roles.Contains("Editor"));
        }

        [Fact]
        public async Task GetUsers_ShouldIncludeActivityStats()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.GetAsync("/api/admin/users?search=testuser1");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = await response.Content.ReadFromJsonAsync<PagedUserResponse>(_jsonOptions);
            var user = result!.Users.First(u => u.Username == "testuser1");
            user.FavoritesCount.Should().Be(1);
            user.ReadingProgressCount.Should().Be(1);
            user.RatingsCount.Should().Be(1);
            user.TotalReadingTimeSeconds.Should().Be(300);
        }

        #endregion

        #region GetUserDetail Tests

        [Fact]
        public async Task GetUserDetail_ShouldReturnUserWithActivity()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.GetAsync($"/api/admin/users/{_testUserId}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = await response.Content.ReadFromJsonAsync<AdminUserDetailDTO>(_jsonOptions);
            result.Should().NotBeNull();
            result!.Username.Should().Be("testuser1");
            result.RecentFavorites.Should().NotBeEmpty();
            result.RecentReadingProgress.Should().NotBeEmpty();
            result.RecentRatings.Should().NotBeEmpty();
        }

        [Fact]
        public async Task GetUserDetail_ShouldReturn404_WhenUserNotFound()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.GetAsync("/api/admin/users/nonexistent-id");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        #endregion

        #region UpdateUserRoles Tests

        [Fact]
        public async Task UpdateUserRoles_ShouldUpdateRoles()
        {
            // Arrange
            var client = CreateAdminClient();
            var request = new UpdateUserRolesRequest { Roles = new List<string> { "User", "Mod" } };

            // Act
            var response = await client.PutAsJsonAsync($"/api/admin/users/{_testUserId}/roles", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = await response.Content.ReadFromJsonAsync<AdminUserDTO>(_jsonOptions);
            result.Should().NotBeNull();
            result!.Roles.Should().Contain("User");
            result.Roles.Should().Contain("Mod");
        }

        [Fact]
        public async Task UpdateUserRoles_ShouldReturn400_WhenNoValidRoles()
        {
            // Arrange
            var client = CreateAdminClient();
            var request = new UpdateUserRolesRequest { Roles = new List<string> { "InvalidRole" } };

            // Act
            var response = await client.PutAsJsonAsync($"/api/admin/users/{_testUserId}/roles", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        #endregion

        #region Lock/Unlock Tests

        [Fact]
        public async Task LockUser_ShouldLockAccount()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.PostAsync($"/api/admin/users/{_testUserId}/lock", null);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify user is locked
            var getResponse = await client.GetAsync($"/api/admin/users/{_testUserId}");
            var user = await getResponse.Content.ReadFromJsonAsync<AdminUserDetailDTO>(_jsonOptions);
            user!.IsLockedOut.Should().BeTrue();
        }

        [Fact]
        public async Task UnlockUser_ShouldUnlockAccount()
        {
            // Arrange
            var client = CreateAdminClient();

            // Lock first
            await client.PostAsync($"/api/admin/users/{_testUserId}/lock", null);

            // Act
            var response = await client.PostAsync($"/api/admin/users/{_testUserId}/unlock", null);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify user is unlocked
            var getResponse = await client.GetAsync($"/api/admin/users/{_testUserId}");
            var user = await getResponse.Content.ReadFromJsonAsync<AdminUserDetailDTO>(_jsonOptions);
            user!.IsLockedOut.Should().BeFalse();
        }

        #endregion

        #region Delete Tests

        [Fact]
        public async Task DeleteUser_SoftDelete_ShouldMarkAsDeleted()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.DeleteAsync($"/api/admin/users/{_testUser2Id}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify user is soft deleted
            var getResponse = await client.GetAsync($"/api/admin/users/{_testUser2Id}");
            var user = await getResponse.Content.ReadFromJsonAsync<AdminUserDetailDTO>(_jsonOptions);
            user!.IsDeleted.Should().BeTrue();
            user.DeletedAt.Should().NotBeNull();
        }

        [Fact]
        public async Task DeleteUser_HardDelete_ShouldPermanentlyRemove()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.DeleteAsync($"/api/admin/users/{_testUser2Id}?permanent=true");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify user is gone
            var getResponse = await client.GetAsync($"/api/admin/users/{_testUser2Id}");
            getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        #endregion

        #region Restore Tests

        [Fact]
        public async Task RestoreUser_ShouldRestoreSoftDeletedUser()
        {
            // Arrange
            var client = CreateAdminClient();

            // Soft delete first
            await client.DeleteAsync($"/api/admin/users/{_testUser2Id}");

            // Act
            var response = await client.PostAsync($"/api/admin/users/{_testUser2Id}/restore", null);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify user is restored
            var getResponse = await client.GetAsync($"/api/admin/users/{_testUser2Id}");
            var user = await getResponse.Content.ReadFromJsonAsync<AdminUserDetailDTO>(_jsonOptions);
            user!.IsDeleted.Should().BeFalse();
        }

        [Fact]
        public async Task RestoreUser_ShouldReturn400_WhenUserNotDeleted()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.PostAsync($"/api/admin/users/{_testUserId}/restore", null);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        #endregion

        #region CreateUser Tests

        [Fact]
        public async Task CreateUser_ShouldReturnOk_WhenCalledByAdmin()
        {
            // Arrange
            var client = CreateAdminClient();
            var unique = Guid.NewGuid().ToString("N")[..8];
            var request = new
            {
                username = $"newuser_{unique}",
                email = $"newuser_{unique}@test.com",
                password = "NewUserPass123!",
                role = "User"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/admin/users", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await response.Content.ReadFromJsonAsync<AdminUserDTO>(_jsonOptions);
            body.Should().NotBeNull();
            body!.Username.Should().Be($"newuser_{unique}");
            body.Email.Should().Be($"newuser_{unique}@test.com");
            body.Roles.Should().Contain("User");
        }

        [Fact]
        public async Task CreateUser_ShouldDefaultToUserRole_WhenRoleNotSpecified()
        {
            // Arrange
            var client = CreateAdminClient();
            var unique = Guid.NewGuid().ToString("N")[..8];
            var request = new
            {
                username = $"defaultrole_{unique}",
                email = $"defaultrole_{unique}@test.com",
                password = "NewUserPass123!"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/admin/users", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await response.Content.ReadFromJsonAsync<AdminUserDTO>(_jsonOptions);
            body!.Roles.Should().Contain("User");
        }

        [Fact]
        public async Task CreateUser_ShouldReturn401_WhenNotAuthenticated()
        {
            // Act
            var response = await Client!.PostAsJsonAsync("/api/admin/users", new
            {
                username = "anon",
                email = "anon@test.com",
                password = "Password123!"
            });

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task CreateUser_ShouldReturn400_WhenUsernameAlreadyExists()
        {
            // Arrange
            var client = CreateAdminClient();
            var request = new
            {
                username = "testuser1", // seeded in SeedDatabase
                email = "different@test.com",
                password = "Password123!",
                role = "User"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/admin/users", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task CreateUser_ShouldReturn400_WhenRoleDoesNotExist()
        {
            // Arrange
            var client = CreateAdminClient();
            var unique = Guid.NewGuid().ToString("N")[..8];
            var request = new
            {
                username = $"badrole_{unique}",
                email = $"badrole_{unique}@test.com",
                password = "Password123!",
                role = "NonExistentRole"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/admin/users", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task CreateUser_ShouldReturn400_WhenPasswordTooWeak()
        {
            // Arrange
            var client = CreateAdminClient();
            var unique = Guid.NewGuid().ToString("N")[..8];
            var request = new
            {
                username = $"weakpw_{unique}",
                email = $"weakpw_{unique}@test.com",
                password = "weak",
                role = "User"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/admin/users", request);

            // Assert - Identity password rules should reject
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        #endregion

        #region GetAvailableRoles Tests

        [Fact]
        public async Task GetAvailableRoles_ShouldReturnAllRoles()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.GetAsync("/api/admin/users/roles");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var roles = await response.Content.ReadFromJsonAsync<List<string>>(_jsonOptions);
            roles.Should().NotBeNull();
            roles.Should().Contain("Admin");
            roles.Should().Contain("User");
        }

        #endregion

        #region Security Tests - Self-Protection

        [Fact]
        public async Task LockUser_ShouldReturn400_WhenLockingSelf()
        {
            // Arrange - use test-admin-id which is set in TestAuthHandler
            var client = CreateAdminClient();

            // Act
            var response = await client.PostAsync("/api/admin/users/test-admin-id/lock", null);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task DeleteUser_ShouldReturn400_WhenDeletingSelf()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.DeleteAsync("/api/admin/users/test-admin-id");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task UpdateRoles_ShouldReturn400_WhenRemovingOwnAdminRole()
        {
            // Arrange
            var client = CreateAdminClient();
            var request = new UpdateUserRolesRequest { Roles = new List<string> { "User" } }; // Remove Admin

            // Act
            var response = await client.PutAsJsonAsync("/api/admin/users/test-admin-id/roles", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        #endregion

        #region Authorization Tests

        [Fact]
        public async Task AllEndpoints_ShouldReturn401_WhenNotAuthenticated()
        {
            // Test multiple endpoints
            var endpoints = new[]
            {
                ("/api/admin/users", HttpMethod.Get),
                ("/api/admin/users/some-id", HttpMethod.Get),
                ("/api/admin/users/roles", HttpMethod.Get),
            };

            foreach (var (endpoint, method) in endpoints)
            {
                var request = new HttpRequestMessage(method, endpoint);
                var response = await Client!.SendAsync(request);
                response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"Endpoint {endpoint} should require authentication");
            }
        }

        #endregion

        #region Pagination Tests

        [Fact]
        public async Task GetUsers_ShouldReturnCorrectPageInfo()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.GetAsync("/api/admin/users?page=1&pageSize=1");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = await response.Content.ReadFromJsonAsync<PagedUserResponse>(_jsonOptions);
            result.Should().NotBeNull();
            result!.Page.Should().Be(1);
            result.PageSize.Should().Be(1);
            result.Users.Should().HaveCount(1);
        }

        [Fact]
        public async Task GetUsers_ShouldLimitPageSizeTo100()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.GetAsync("/api/admin/users?pageSize=200");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = await response.Content.ReadFromJsonAsync<PagedUserResponse>(_jsonOptions);
            result!.PageSize.Should().BeLessThanOrEqualTo(100);
        }

        #endregion

        #region Edge Cases

        [Fact]
        public async Task LockUser_ShouldReturn404_WhenUserNotFound()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.PostAsync("/api/admin/users/nonexistent-id/lock", null);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task UnlockUser_ShouldReturn404_WhenUserNotFound()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.PostAsync("/api/admin/users/nonexistent-id/unlock", null);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task DeleteUser_ShouldReturn404_WhenUserNotFound()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.DeleteAsync("/api/admin/users/nonexistent-id");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task UpdateRoles_ShouldReturn404_WhenUserNotFound()
        {
            // Arrange
            var client = CreateAdminClient();
            var request = new UpdateUserRolesRequest { Roles = new List<string> { "User" } };

            // Act
            var response = await client.PutAsJsonAsync("/api/admin/users/nonexistent-id/roles", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task GetUsers_ShouldHandleEmptySearchResults()
        {
            // Arrange
            var client = CreateAdminClient();

            // Act
            var response = await client.GetAsync("/api/admin/users?search=nonexistent_user_xyz_12345");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = await response.Content.ReadFromJsonAsync<PagedUserResponse>(_jsonOptions);
            result!.Users.Should().BeEmpty();
            result.TotalCount.Should().Be(0);
        }

        #endregion

        // Helper classes for deserialization
        private class PagedUserResponse
        {
            public List<AdminUserDTO> Users { get; set; } = new();
            public int TotalCount { get; set; }
            public int Page { get; set; }
            public int PageSize { get; set; }
            public int TotalPages { get; set; }
        }

        private class AdminUserDTO
        {
            public string Id { get; set; } = "";
            public string Username { get; set; } = "";
            public string Email { get; set; } = "";
            public List<string> Roles { get; set; } = new();
            public bool IsLockedOut { get; set; }
            public DateTimeOffset? LockoutEnd { get; set; }
            public bool IsDeleted { get; set; }
            public DateTimeOffset? DeletedAt { get; set; }
            public int FavoritesCount { get; set; }
            public int ReadingProgressCount { get; set; }
            public int CompletedMangaCount { get; set; }
            public int RatingsCount { get; set; }
            public int TotalReadingTimeSeconds { get; set; }
        }

        private class AdminUserDetailDTO : AdminUserDTO
        {
            public List<FavoriteSummaryDTO> RecentFavorites { get; set; } = new();
            public List<ReadingProgressSummaryDTO> RecentReadingProgress { get; set; } = new();
            public List<UserRatingSummaryDTO> RecentRatings { get; set; } = new();
        }

        private class FavoriteSummaryDTO
        {
            public int MangaId { get; set; }
            public string MangaTitle { get; set; } = "";
            public string? CategoryName { get; set; }
            public DateTimeOffset DateAdded { get; set; }
        }

        private class ReadingProgressSummaryDTO
        {
            public int MangaId { get; set; }
            public string MangaTitle { get; set; } = "";
            public int CurrentPage { get; set; }
            public int TotalPages { get; set; }
            public bool IsCompleted { get; set; }
            public DateTimeOffset? LastReadAt { get; set; }
        }

        private class UserRatingSummaryDTO
        {
            public int MangaId { get; set; }
            public string MangaTitle { get; set; } = "";
            public int RatingValue { get; set; }
            public DateTimeOffset CreatedAt { get; set; }
        }
    }
}
