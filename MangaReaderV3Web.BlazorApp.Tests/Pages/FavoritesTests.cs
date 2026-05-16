using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.BlazorApp.Client.Pages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;

namespace MangaReaderV3Web.BlazorApp.Tests.Pages
{
    public class FavoritesTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IFavoritesClient> _mockFavoritesClient;
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<IDialogService> _mockDialogService;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;

        public FavoritesTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockFavoritesClient = new Mock<IFavoritesClient>();
            _mockSnackbar = new Mock<ISnackbar>();
            _mockDialogService = new Mock<IDialogService>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();

            // Setup authenticated user
            var claims = new[] { new Claim(ClaimTypes.Name, "testuser") };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Setup default empty categories - both overloads
            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync())
                .ReturnsAsync(new List<FavoriteCategoryDto>());
            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<FavoriteCategoryDto>());

            // Services
            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockFavoritesClient.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockDialogService.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton<IAuthorizationPolicyProvider, DefaultAuthorizationPolicyProvider>();
            _ctx.Services.AddSingleton<IAuthorizationService, DefaultAuthorizationService>();
            _ctx.Services.AddAuthorizationCore();
        }

        [Fact]
        public void Favorites_ShouldShowLoadingIndicator_Initially()
        {
            // Arrange - delay response
            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync())
                .Returns(async () =>
                {
                    await Task.Delay(1000);
                    return (ICollection<FavoriteCategoryDto>)new List<FavoriteCategoryDto>();
                });
            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync(It.IsAny<CancellationToken>()))
                .Returns(async () =>
                {
                    await Task.Delay(1000);
                    return (ICollection<FavoriteCategoryDto>)new List<FavoriteCategoryDto>();
                });

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Favorites>();

            // Assert
            Assert.Contains("mud-progress-linear", cut.Markup);
        }

        [Fact]
        public void Favorites_ShouldShowEmptyMessage_WhenNoCategories()
        {
            // Arrange
            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync())
                .ReturnsAsync(new List<FavoriteCategoryDto>());
            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<FavoriteCategoryDto>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Favorites>();
            cut.WaitForState(() => !cut.Markup.Contains("mud-progress-linear"), TimeSpan.FromSeconds(5));

            // Assert
            Assert.Contains("don't have any favorite lists yet", cut.Markup);
        }

        [Fact]
        public void Favorites_ShouldRenderCategories_WhenDataExists()
        {
            // Arrange
            var categories = new List<FavoriteCategoryDto>
            {
                new() { FavoriteCategoryId = 1, Name = "My Favorites" },
                new() { FavoriteCategoryId = 2, Name = "To Read" }
            };

            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync())
                .ReturnsAsync(categories);
            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(categories);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Favorites>();
            cut.WaitForState(() => !cut.Markup.Contains("mud-progress-linear"), TimeSpan.FromSeconds(5));

            // Assert
            Assert.Contains("My Favorites", cut.Markup);
            Assert.Contains("To Read", cut.Markup);
            var panels = cut.FindAll("[data-testid='favorite-category']");
            Assert.Equal(2, panels.Count);
        }

        [Fact]
        public void Favorites_ShouldShowNewListButton()
        {
            // Arrange
            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync())
                .ReturnsAsync(new List<FavoriteCategoryDto>());
            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<FavoriteCategoryDto>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Favorites>();
            cut.WaitForState(() => !cut.Markup.Contains("mud-progress-linear"), TimeSpan.FromSeconds(5));

            // Assert
            var newListBtn = cut.Find("[data-testid='new-list-btn']");
            Assert.NotNull(newListBtn);
            Assert.Contains("New List", newListBtn.TextContent);
        }

        [Fact]
        public async Task Favorites_MangaCardClick_ShouldNavigateWithRelativePath()
        {
            // Arrange - setup category with manga
            var categories = new List<FavoriteCategoryDto>
            {
                new() { FavoriteCategoryId = 1, Name = "My List" }
            };

            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync())
                .ReturnsAsync(categories);
            _mockFavoritesClient.Setup(c => c.GetCategoriesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(categories);

            var mangaList = new List<MangaDTO>
            {
                new() { MangaId = 42, Title = "Fav Manga" }
            };
            _mockFavoritesClient.Setup(c => c.GetFavoritesByCategoryAsync(1))
                .ReturnsAsync(mangaList);
            _mockFavoritesClient.Setup(c => c.GetFavoritesByCategoryAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(mangaList);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Favorites>();
            cut.WaitForState(() => cut.FindAll("[data-testid='favorite-category']").Count > 0, TimeSpan.FromSeconds(5));

            // Click expansion panel to load manga
            var panel = cut.Find("[data-testid='favorite-category']");
            await cut.InvokeAsync(() => panel.Click());

            // Wait for manga cards to appear
            cut.WaitForState(() => cut.Markup.Contains("Fav Manga"), TimeSpan.FromSeconds(5));

            // Click the manga card
            var card = cut.Find(".cursor-pointer");
            await cut.InvokeAsync(() => card.Click());

            // Assert - verify NavigateTo used relative path (manga/42, not /manga/42)
            var navManager = _ctx.Services.GetRequiredService<NavigationManager>();
            var relativePath = navManager.Uri.Replace(navManager.BaseUri, "");
            Assert.False(relativePath.StartsWith('/'),
                $"Favorites manga click must use relative path for PathBase compatibility. Got: /{relativePath}");
            Assert.Equal("manga/42", relativePath);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
