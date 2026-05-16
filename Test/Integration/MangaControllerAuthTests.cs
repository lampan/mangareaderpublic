using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Integration")]
    public class MangaControllerAuthTests : AuthenticationIntegrationTestBase
    {
        private AuthTestHelper? _authHelper;
        private int _testMangaId;

        public MangaControllerAuthTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            _authHelper = new AuthTestHelper(Client!);
        }

        protected override async Task SeedDatabase(AppDbContext dbContext)
        {
            await base.SeedDatabase(dbContext);

            // Add test manga data with a random ID to avoid conflicts
            var random = new Random();
            var testManga = new Manga
            {
                MangaId = random.Next(1000, 10000), // Use a random ID to avoid conflicts
                Title = "Test Manga",
                FilePath = "/path/to/manga.cbz",
                FileHash = "testhash123",
                TotalPages = 20,
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };

            try
            {
                dbContext.Mangas.Add(testManga);
                await dbContext.SaveChangesAsync();
                _testMangaId = testManga.MangaId;
                Output.WriteLine($"Added test manga with ID: {_testMangaId}");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error adding test manga: {ex.Message}");
                if (ex.InnerException != null)
                {
                    Output.WriteLine($"Inner exception: {ex.InnerException.Message}");
                }
            }
        }

        [Fact]
        public async Task GetManga_WithoutToken_ShouldSucceed()
        {
            // Arrange - Ensure no authorization header is set
            Client!.DefaultRequestHeaders.Authorization = null;

            // Act - Call the manga endpoint
            var response = await Client.GetAsync("/api/Manga");

            // Assert - Should return success since we've added [AllowAnonymous]
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var mangas = await response.Content.ReadFromJsonAsync<List<MangaDTO>>();
            mangas.Should().NotBeNull();
            mangas!.Should().HaveCountGreaterThanOrEqualTo(1);
            mangas.Should().Contain(m => m.Title == "Test Manga");
        }

        [Fact]
        public async Task GetMangaById_WithoutToken_ShouldSucceed()
        {
            // Arrange - Ensure no authorization header is set
            Client!.DefaultRequestHeaders.Authorization = null;

            // Act - Call the manga by ID endpoint
            var response = await Client.GetAsync($"/api/Manga/{_testMangaId}");

            // Assert - Should return success since we've added [AllowAnonymous]
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var manga = await response.Content.ReadFromJsonAsync<MangaDTO>();
            manga.Should().NotBeNull();
            manga!.MangaId.Should().Be(_testMangaId);
            manga.Title.Should().Be("Test Manga");
        }

        [Fact]
        public async Task EnsureCategory_WithoutToken_ShouldReturnUnauthorized()
        {
            // Arrange
            Client!.DefaultRequestHeaders.Authorization = null;

            // Act
            var response = await Client.PostAsJsonAsync("/api/Manga/categories/ensure", new List<string> { "AuthTestRoot", "Child" });

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task EnsureCategory_WithUserToken_ShouldReturnForbidden()
        {
            // Arrange
            _authHelper!.ClearAuthToken();
            var (user, tokens) = await _authHelper.RegisterAndLoginAsync();
            _authHelper.SetAuthToken(tokens.AccessToken!);

            // Act
            var response = await Client!.PostAsJsonAsync("/api/Manga/categories/ensure", new List<string> { "AuthTestRoot", "Child" });

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task EnsureCategory_WithAdminToken_ShouldSucceed()
        {
            // Arrange
            _authHelper!.ClearAuthToken();
            var adminTokens = await _authHelper.LoginAsync("admin@test.com", "AdminUser123!");
            _authHelper.SetAuthToken(adminTokens.AccessToken!);

            // Act
            var response = await Client!.PostAsJsonAsync("/api/Manga/categories/ensure", new List<string> { "AuthTestRoot", "Child" });

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var category = await response.Content.ReadFromJsonAsync<CategoryDTO>();
            category.Should().NotBeNull();
            category!.CategoryName.Should().Be("Child");
        }
    }
}

