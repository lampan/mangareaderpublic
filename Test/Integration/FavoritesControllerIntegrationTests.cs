using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Integration")]
    public class FavoritesControllerIntegrationTests : AuthenticationIntegrationTestBase
    {
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public FavoritesControllerIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        protected override async Task SeedDatabase(AppDbContext dbContext)
        {
            await base.SeedDatabase(dbContext);

            // Seed a test user
            using var scope = Factory!.Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

            if (!await roleManager.RoleExistsAsync("User"))
                await roleManager.CreateAsync(new IdentityRole("User"));

            var user = new User { UserName = "favuser", Email = "fav@test.com", EmailConfirmed = true };
            await userManager.CreateAsync(user, "Password123!");
            await userManager.AddToRoleAsync(user, "User");
        }

        private async Task<string> LoginAndGetToken()
        {
            var loginModel = new Login { Email = "fav@test.com", Password = "Password123!" };
            var response = await Client!.PostAsJsonAsync("/api/Auth/login", loginModel);
            var tokenResponse = await response.Content.ReadFromJsonAsync<TokenResponse>(_jsonOptions);
            return tokenResponse!.AccessToken!;
        }

        [Fact]
        public async Task FavoriteFlow_ShouldSucceed()
        {
            // 1. Login
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            // 2. Create Category
            var categoryName = "My Top Reads";
            var createResponse = await Client.PostAsync($"/api/favorites/categories?name={categoryName}", null);
            createResponse.StatusCode.Should().Be(HttpStatusCode.OK);

            // 3. Get Categories
            var getCategoriesResponse = await Client.GetAsync("/api/favorites/categories");
            getCategoriesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var categories = await getCategoriesResponse.Content.ReadFromJsonAsync<List<FavoriteCategoryDto>>(_jsonOptions);
            categories.Should().Contain(c => c.Name == categoryName);
            var categoryId = categories!.First(c => c.Name == categoryName).FavoriteCategoryId;

            // 4. Add Favorite
            // Get a manga from seeded data
            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var manga = await dbContext.Mangas.FirstAsync();

                var addFavoriteDto = new FavoriteDto
                {
                    MangaId = manga.MangaId,
                    FavoriteCategoryName = categoryName
                };

                var addFavoriteResponse = await Client.PostAsJsonAsync("/api/favorites/add", addFavoriteDto);
                addFavoriteResponse.StatusCode.Should().Be(HttpStatusCode.OK);

                // 5. Get Favorites for Category
                var getFavoritesResponse = await Client.GetAsync($"/api/favorites/categories/{categoryId}/manga");
                getFavoritesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
                var favoriteMangas = await getFavoritesResponse.Content.ReadFromJsonAsync<List<MangaDTO>>(_jsonOptions);
                favoriteMangas.Should().Contain(m => m.MangaId == manga.MangaId);

                // 6. Remove Favorite
                var removeFavoriteResponse = await Client.DeleteAsync($"/api/favorites/remove?mangaId={manga.MangaId}&categoryName={categoryName}");
                removeFavoriteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

                // Verify removed
                var getFavoritesAfterRemove = await Client.GetAsync($"/api/favorites/categories/{categoryId}/manga");
                var favoriteMangasAfter = await getFavoritesAfterRemove.Content.ReadFromJsonAsync<List<MangaDTO>>(_jsonOptions);
                favoriteMangasAfter.Should().NotContain(m => m.MangaId == manga.MangaId);
            }

            // 7. Delete Category
            var deleteCategoryResponse = await Client.DeleteAsync($"/api/favorites/categories/{categoryId}");
            deleteCategoryResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

            // Verify category gone
            var getCategoriesFinal = await Client.GetAsync("/api/favorites/categories");
            var categoriesFinal = await getCategoriesFinal.Content.ReadFromJsonAsync<List<FavoriteCategoryDto>>(_jsonOptions);
            categoriesFinal.Should().NotContain(c => c.FavoriteCategoryId == categoryId);
        }
    }
}
