using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.Pages;
using MangaReaderV3Web.Services;
using MangaReaderV3Web.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;
using Xunit;

namespace MangaReaderV3Web.UnitTests.Pages
{
    public class MangaListBadgeTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IMangaClient> _mockMangaClient;
        private readonly Mock<IFavoritesClient> _mockFavoritesClient;
        private readonly Mock<IReadingProgressClient> _mockReadingProgressClient;
        private readonly Mock<ISearchStateService> _mockSearchState;
        private readonly Mock<IConfiguration> _mockConfiguration;
        private readonly MangaTransferService _transferService;
        private readonly Mock<IDisplaySettingsService> _mockDisplaySettingsService;
        private readonly Mock<IDialogService> _mockDialogService;
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;
        private readonly Mock<IHttpClientFactory> _mockHttpClientFactory;
        private readonly Mock<ILocalStorageCacheService> _mockLocalStorageCache;

        public MangaListBadgeTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockMangaClient = new Mock<IMangaClient>();
            _mockFavoritesClient = new Mock<IFavoritesClient>();
            _mockReadingProgressClient = new Mock<IReadingProgressClient>();
            _mockSearchState = new Mock<ISearchStateService>();
            _mockConfiguration = new Mock<IConfiguration>();
            _transferService = new MangaTransferService();
            _mockDisplaySettingsService = new Mock<IDisplaySettingsService>();
            _mockDialogService = new Mock<IDialogService>();
            _mockSnackbar = new Mock<ISnackbar>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();
            _mockHttpClientFactory = new Mock<IHttpClientFactory>();
            _mockLocalStorageCache = new Mock<ILocalStorageCacheService>();

            // Setup defaults
            _mockConfiguration.Setup(c => c["ApiBaseUrl"]).Returns("http://localhost:5000");

            // Setup Settings
            _mockDisplaySettingsService.Setup(s => s.GetSettingsAsync())
                .ReturnsAsync(new UserDisplaySettings { ItemsPerPage = 24, CategorySortBy = "name_asc" });

            // Setup Search State (not initialized by default)
            _mockSearchState.Setup(s => s.IsInitialized).Returns(false);

            // Setup Favorites (default empty)
            _mockFavoritesClient.Setup(c => c.GetMyFavoritesAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new PagedResultOfFavoriteDto { Items = [] });
            _mockFavoritesClient.Setup(c => c.GetMyFavoritesAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResultOfFavoriteDto { Items = [] });

            // Setup Categories
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync())
                .ReturnsAsync(new List<CategoryDTO>());

            // Services
            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockMangaClient.Object);
            _ctx.Services.AddSingleton(_mockFavoritesClient.Object);
            _ctx.Services.AddSingleton(_mockReadingProgressClient.Object);
            _ctx.Services.AddSingleton(_mockSearchState.Object);
            _ctx.Services.AddSingleton(_mockConfiguration.Object);
            _ctx.Services.AddSingleton(_transferService);
            _ctx.Services.AddSingleton(_mockDisplaySettingsService.Object);
            _ctx.Services.AddSingleton(_mockDialogService.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton(_mockHttpClientFactory.Object);
            _ctx.Services.AddSingleton(_mockLocalStorageCache.Object);
        }

        private void SetupAuthenticatedUser()
        {
            var claims = new[] { new Claim(ClaimTypes.NameIdentifier, "user123"), new Claim(ClaimTypes.Name, "testuser") };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);
        }

        private void SetupUnauthenticatedUser()
        {
            var authState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);
        }

        [Fact]
        public void MangaList_ShouldShowCompletedBadge_ForCompletedManga()
        {
            // Arrange
            SetupAuthenticatedUser();

            var manga = new MangaDTO
            {
                MangaId = 1,
                Title = "Completed Manga",
                TotalPages = 100,
                MangaAuthors = new List<MangaAuthorDTO>()
            };

            var pagedResult = new PagedResultOfMangaDTO
            {
                Items = new List<MangaDTO> { manga },
                TotalCount = 1,
                PageNumber = 1,
                TotalPages = 1
            };

            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .ReturnsAsync(pagedResult);

            // Setup reading progress - manga is completed
            var progress = new List<UserReadingProgressDTO>
            {
                new()
                {
                    MangaId = 1,
                    CurrentPage = 100,
                    TotalPages = 100,
                    IsCompleted = true
                }
            };
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(progress);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll(".manga-card").Count > 0, TimeSpan.FromSeconds(3));

            // Assert
            var completedBadge = cut.FindAll("[data-testid='completed-badge']");
            Assert.Single(completedBadge);
        }

        [Fact]
        public void MangaList_ShouldShowUnreadBadge_ForUnstartedManga_WhenAuthenticated()
        {
            // Arrange
            SetupAuthenticatedUser();

            var manga = new MangaDTO
            {
                MangaId = 1,
                Title = "Unread Manga",
                TotalPages = 100,
                MangaAuthors = new List<MangaAuthorDTO>()
            };

            var pagedResult = new PagedResultOfMangaDTO
            {
                Items = new List<MangaDTO> { manga },
                TotalCount = 1,
                PageNumber = 1,
                TotalPages = 1
            };

            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .ReturnsAsync(pagedResult);

            // No reading progress - manga is unread
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll(".manga-card").Count > 0, TimeSpan.FromSeconds(3));

            // Assert
            var unreadBadge = cut.FindAll("[data-testid='unread-badge']");
            Assert.Single(unreadBadge);
        }

        [Fact]
        public void MangaList_ShouldNotShowUnreadBadge_WhenNotAuthenticated()
        {
            // Arrange
            SetupUnauthenticatedUser();

            var manga = new MangaDTO
            {
                MangaId = 1,
                Title = "Some Manga",
                TotalPages = 100,
                MangaAuthors = new List<MangaAuthorDTO>()
            };

            var pagedResult = new PagedResultOfMangaDTO
            {
                Items = new List<MangaDTO> { manga },
                TotalCount = 1,
                PageNumber = 1,
                TotalPages = 1
            };

            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .ReturnsAsync(pagedResult);

            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll(".manga-card").Count > 0, TimeSpan.FromSeconds(3));

            // Assert - unread badge should NOT appear for unauthenticated users
            var unreadBadge = cut.FindAll("[data-testid='unread-badge']");
            Assert.Empty(unreadBadge);
        }

        [Fact]
        public void MangaList_ShouldShowProgressBar_ForPartiallyReadManga()
        {
            // Arrange
            SetupAuthenticatedUser();

            var manga = new MangaDTO
            {
                MangaId = 1,
                Title = "Partially Read Manga",
                TotalPages = 100,
                MangaAuthors = new List<MangaAuthorDTO>()
            };

            var pagedResult = new PagedResultOfMangaDTO
            {
                Items = new List<MangaDTO> { manga },
                TotalCount = 1,
                PageNumber = 1,
                TotalPages = 1
            };

            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .ReturnsAsync(pagedResult);

            // Reading progress - manga is partially read
            var progress = new List<UserReadingProgressDTO>
            {
                new()
                {
                    MangaId = 1,
                    CurrentPage = 50,
                    TotalPages = 100,
                    IsCompleted = false
                }
            };
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(progress);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll(".manga-card").Count > 0, TimeSpan.FromSeconds(3));

            // Assert - should have progress bar, no completed badge, no unread badge
            Assert.Contains("manga-card-progress", cut.Markup);
            Assert.Empty(cut.FindAll("[data-testid='completed-badge']"));
            Assert.Empty(cut.FindAll("[data-testid='unread-badge']"));
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
