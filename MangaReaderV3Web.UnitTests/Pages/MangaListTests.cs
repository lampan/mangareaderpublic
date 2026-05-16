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
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace MangaReaderV3Web.UnitTests.Pages
{
    public class MangaListTests : IAsyncDisposable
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


        public MangaListTests()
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

            // Setup Auth State
            var authState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Setup Favorites (default empty)
            _mockFavoritesClient.Setup(c => c.GetMyFavoritesAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new PagedResultOfFavoriteDto { Items = [] });
            _mockFavoritesClient.Setup(c => c.GetMyFavoritesAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResultOfFavoriteDto { Items = [] });

            // Setup Reading Progress (default empty)
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());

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

        [Fact]
        public void MangaList_ShowsSkeletonCards_DuringLoading()
        {
            // Arrange - don't set up any API response, so loading state persists
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync())
                .ReturnsAsync(new List<CategoryDTO>());

            // Set up a delayed response to keep loading state
            var tcs = new TaskCompletionSource<PagedResultOfMangaDTO>();
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .Returns(tcs.Task);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert - should show skeleton cards while loading
            var skeletonCards = cut.FindAll(".skeleton-card");
            Assert.True(skeletonCards.Count > 0, "Should show skeleton cards during loading");

            // Verify no actual manga cards are shown
            var mangaCards = cut.FindAll("[data-testid^='manga-card-']");
            Assert.Empty(mangaCards);
        }

        [Fact]
        public void MangaList_Card_ShouldHaveGenericLinkToReader()
        {
            // Arrange
            var manga = new MangaDTO
            {
                MangaId = 123,
                Title = "Link Test Manga",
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
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync())
                .ReturnsAsync(new List<CategoryDTO>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll(".manga-card").Count > 0, TimeSpan.FromSeconds(3));

            // Assert
            // Find the generic overlay link
            // It should be an anchor tag with class manga-card-overlay-link
            var overlayLink = cut.Find(".manga-card-overlay-link");

            Assert.NotNull(overlayLink);
            Assert.Equal("A", overlayLink.TagName); // Ensure it's an anchor tag
            Assert.Contains("/read/123/1", overlayLink.GetAttribute("href"));
        }

        [Fact]
        public void MangaList_DetailsButton_ShouldPointToDetails()
        {
            // Arrange
            var manga = new MangaDTO
            {
                MangaId = 456,
                Title = "Details Test Manga",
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
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync())
                .ReturnsAsync(new List<CategoryDTO>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll(".manga-card").Count > 0, TimeSpan.FromSeconds(3));

            // Assert
            // Find the details button (which is now an anchor tag)
            var detailsBtn = cut.Find("[data-testid='details-button']");

            Assert.NotNull(detailsBtn);
            Assert.Equal("A", detailsBtn.TagName);
            Assert.Contains("/manga/456", detailsBtn.GetAttribute("href"));
            Assert.Contains("Details", detailsBtn.TextContent);
        }

        [Fact]
        public void MangaList_Title_ShouldLinkToReader()
        {
            // Arrange
            var manga = new MangaDTO
            {
                MangaId = 789,
                Title = "Title Link Test",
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
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync())
                .ReturnsAsync(new List<CategoryDTO>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll(".manga-card").Count > 0, TimeSpan.FromSeconds(3));

            // Assert - title should be wrapped in an anchor linking to reader
            var titleLink = cut.Find(".manga-card-title-link");
            Assert.NotNull(titleLink);
            Assert.Equal("A", titleLink.TagName);
            Assert.Contains("/read/789/1", titleLink.GetAttribute("href"));
        }

        [Fact]
        public void MangaList_Title_FontSizeApplied()
        {
            // Arrange
            var manga = new MangaDTO
            {
                MangaId = 101,
                Title = "Font Size Test",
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
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync())
                .ReturnsAsync(new List<CategoryDTO>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll(".manga-card").Count > 0, TimeSpan.FromSeconds(3));

            // Assert - h4 should have inline font-size matching default 0.90rem
            var titleElement = cut.Find(".manga-card-title");
            Assert.NotNull(titleElement);
            var style = titleElement.GetAttribute("style");
            Assert.Contains("font-size: 0.90rem", style);
        }

        [Fact]
        public void MangaList_CategorySortDropdown_ShouldRender()
        {
            // Arrange
            var pagedResult = new PagedResultOfMangaDTO
            {
                Items = new List<MangaDTO>(),
                TotalCount = 0,
                PageNumber = 1,
                TotalPages = 1
            };

            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .ReturnsAsync(pagedResult);
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync())
                .ReturnsAsync(new List<CategoryDTO>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert - find the category sort dropdown by its label
            var markup = cut.Markup;
            Assert.Contains("Cat. Sort", markup);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
