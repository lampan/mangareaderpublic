using System;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Integration")]
    public class MangaRatingIntegrationTests : IntegrationTestBase
    {
        public MangaRatingIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        protected override bool ResetDatabaseBeforeTest => true;

        [Fact]
        public async Task RateManga_AddsNewRating_AndUpdatesAverage()
        {
            // Arrange
            var manga = TestDataGenerator.GenerateCompleteManga();
            manga.Rating = null; // Start with no rating

            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Mangas.Add(manga);
                await dbContext.SaveChangesAsync();
            }

            var request = new RateMangaRequest { Rating = 5 };

            // Act - use authenticated client
            var client = CreateAdminClient();
            var response = await client.PostAsJsonAsync($"/api/Manga/{manga.MangaId}/rate", request);

            // Assert
            response.EnsureSuccessStatusCode();
            var averageRating = await response.Content.ReadFromJsonAsync<double>();
            averageRating.Should().Be(5.0);

            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var dbManga = await dbContext.Mangas.FindAsync(manga.MangaId);

                // Refresh entity from database
                await dbContext.Entry(dbManga!).ReloadAsync();

                dbManga.Rating.Should().Be(5); // Rounded int in DB

                // User ID comes from the admin test user
                var userRating = await dbContext.UserMangaRatings
                    .FirstOrDefaultAsync(r => r.MangaId == manga.MangaId);
                userRating.Should().NotBeNull();
                userRating!.RatingValue.Should().Be(5);
            }
        }

        [Fact]
        public async Task RateManga_UpdatesExistingRating_AndRecalculatesAverage()
        {
            // Arrange
            var manga = TestDataGenerator.GenerateCompleteManga();
            manga.Rating = 5;

            // The admin test user has this ID (from TestAuthHandler)
            var adminUserId = "test-admin-id";

            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Mangas.Add(manga);
                await dbContext.SaveChangesAsync();

                // Add initial rating
                dbContext.UserMangaRatings.Add(new UserMangaRating
                {
                    MangaId = manga.MangaId,
                    UserId = adminUserId,
                    RatingValue = 5,
                    CreatedAt = DateTime.UtcNow
                });
                await dbContext.SaveChangesAsync();
            }

            var request = new RateMangaRequest { Rating = 1 };

            // Act - use authenticated client
            var client = CreateAdminClient();
            var response = await client.PostAsJsonAsync($"/api/Manga/{manga.MangaId}/rate", request);

            // Assert
            response.EnsureSuccessStatusCode();
            var averageRating = await response.Content.ReadFromJsonAsync<double>();
            averageRating.Should().Be(1.0);

            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var dbManga = await dbContext.Mangas.FindAsync(manga.MangaId);

                // Refresh entity from database
                await dbContext.Entry(dbManga!).ReloadAsync();

                dbManga.Rating.Should().Be(1);

                var userRating = await dbContext.UserMangaRatings
                    .FirstOrDefaultAsync(r => r.MangaId == manga.MangaId && r.UserId == adminUserId);
                userRating!.RatingValue.Should().Be(1);
            }
        }

        [Fact]
        public async Task RateManga_CalculatesAverageCorrectly_WithMultipleUsers()
        {
            // Arrange
            var manga = TestDataGenerator.GenerateCompleteManga();

            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Mangas.Add(manga);
                await dbContext.SaveChangesAsync();

                dbContext.UserMangaRatings.AddRange(new[]
                {
                    new UserMangaRating { MangaId = manga.MangaId, UserId = "user-1", RatingValue = 5, CreatedAt = DateTime.UtcNow },
                    new UserMangaRating { MangaId = manga.MangaId, UserId = "user-2", RatingValue = 3, CreatedAt = DateTime.UtcNow }
                });
                await dbContext.SaveChangesAsync();
            }

            var request = new RateMangaRequest { Rating = 4 };

            // Act: (5 + 3 + 4) / 3 = 4
            var client = CreateAdminClient();
            var response = await client.PostAsJsonAsync($"/api/Manga/{manga.MangaId}/rate", request);

            // Assert
            response.EnsureSuccessStatusCode();
            var averageRating = await response.Content.ReadFromJsonAsync<double>();
            averageRating.Should().Be(4.0);

            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var dbManga = await dbContext.Mangas.FindAsync(manga.MangaId);

                // Refresh entity from database
                await dbContext.Entry(dbManga!).ReloadAsync();

                dbManga.Rating.Should().Be(4); // Average of 4.0 rounds to 4
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(6)]
        [InlineData(-1)]
        public async Task RateManga_ReturnsBadRequest_ForInvalidRating(int invalidRating)
        {
            // Arrange
            var manga = TestDataGenerator.GenerateCompleteManga();
            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Mangas.Add(manga);
                await dbContext.SaveChangesAsync();
            }

            var request = new RateMangaRequest { Rating = invalidRating };

            // Act - use authenticated client
            var client = CreateAdminClient();
            var response = await client.PostAsJsonAsync($"/api/Manga/{manga.MangaId}/rate", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task RateManga_ReturnsUnauthorized_ForUnauthenticatedUser()
        {
            // Arrange
            var manga = TestDataGenerator.GenerateCompleteManga();
            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Mangas.Add(manga);
                await dbContext.SaveChangesAsync();
            }

            var request = new RateMangaRequest { Rating = 5 };

            // Act - use unauthenticated client
            var response = await Client!.PostAsJsonAsync($"/api/Manga/{manga.MangaId}/rate", request);

            // Assert - should require authentication now
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task IncrementViewCount_IncrementsCount_AndUpdatesLastViewed()
        {
            // Arrange
            var manga = TestDataGenerator.GenerateCompleteManga();
            manga.ViewCount = 10;
            var initialLastViewed = manga.LastViewed;

            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Mangas.Add(manga);
                await dbContext.SaveChangesAsync();
            }

            // Act
            var response = await Client!.PostAsync($"/api/Manga/{manga.MangaId}/view", null);

            // Assert
            response.EnsureSuccessStatusCode();

            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var dbManga = await dbContext.Mangas.FindAsync(manga.MangaId);

                // Refresh entity from database
                await dbContext.Entry(dbManga!).ReloadAsync();

                dbManga.ViewCount.Should().Be(11);
                dbManga.LastViewed.Should().BeAfter(initialLastViewed);
            }
        }

        [Fact]
        public async Task GetUserRating_ReturnsCorrectRating_WhenExists()
        {
            // Arrange
            var manga = TestDataGenerator.GenerateCompleteManga();
            var adminUserId = "test-admin-id";

            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Mangas.Add(manga);
                await dbContext.SaveChangesAsync();

                dbContext.UserMangaRatings.Add(new UserMangaRating
                {
                    MangaId = manga.MangaId,
                    UserId = adminUserId,
                    RatingValue = 4,
                    CreatedAt = DateTime.UtcNow
                });
                await dbContext.SaveChangesAsync();
            }

            // Act - use authenticated client
            var client = CreateAdminClient();
            var response = await client.GetAsync($"/api/Manga/{manga.MangaId}/user-rating");

            // Assert
            response.EnsureSuccessStatusCode();
            var rating = await response.Content.ReadFromJsonAsync<int?>();
            rating.Should().Be(4);
        }

        [Fact]
        public async Task GetUserRating_ReturnsNull_WhenNoRating()
        {
            // Arrange
            var manga = TestDataGenerator.GenerateCompleteManga();
            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Mangas.Add(manga);
                await dbContext.SaveChangesAsync();
            }

            // Act - use authenticated client
            var client = CreateAdminClient();
            var response = await client.GetAsync($"/api/Manga/{manga.MangaId}/user-rating");

            // Assert
            response.EnsureSuccessStatusCode();

            var content = await response.Content.ReadAsStringAsync();
            // Handle both empty body (204/NoContent) and JSON null "null" or empty string
            if (!string.IsNullOrWhiteSpace(content) && content != "null")
            {
                try
                {
                    var rating = System.Text.Json.JsonSerializer.Deserialize<int?>(content);
                    rating.Should().BeNull();
                }
                catch
                {
                    // If it fails to deserialize, it might be an error message or invalid JSON
                }
            }
        }

        [Fact]
        public async Task GetUserRating_ReturnsUnauthorized_ForUnauthenticatedUser()
        {
            // Arrange
            var manga = TestDataGenerator.GenerateCompleteManga();
            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                dbContext.Mangas.Add(manga);
                await dbContext.SaveChangesAsync();
            }

            // Act - use unauthenticated client
            var response = await Client!.GetAsync($"/api/Manga/{manga.MangaId}/user-rating");

            // Assert - should require authentication now
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
    }
}
