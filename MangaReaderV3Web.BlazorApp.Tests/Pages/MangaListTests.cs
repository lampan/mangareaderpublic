using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.BlazorApp.Client.Pages;
using MangaReaderV3Web.BlazorApp.Client.Services;
using MangaReaderV3Web.BlazorApp.Client.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;

namespace MangaReaderV3Web.BlazorApp.Tests.Pages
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

            // Setup default configuration
            _mockConfiguration.Setup(c => c["ApiBaseUrl"]).Returns("http://localhost:5000");

            // Setup display settings
            _mockDisplaySettingsService.Setup(s => s.GetSettingsAsync())
                .ReturnsAsync(new UserDisplaySettings { ItemsPerPage = 24, CategorySortBy = "name_asc" });

            // Setup search state (not initialized by default)
            _mockSearchState.Setup(s => s.IsInitialized).Returns(false);

            // Setup auth state (unauthenticated by default)
            var authState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Setup Favorites (default empty) - both overloads
            _mockFavoritesClient.Setup(c => c.GetMyFavoritesAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new PagedResultOfFavoriteDto { Items = [] });
            _mockFavoritesClient.Setup(c => c.GetMyFavoritesAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResultOfFavoriteDto { Items = [] });

            // Setup Reading Progress (default empty) - both overloads
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());

            // Register services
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

        private void SetupMangaSearchResult(params MangaDTO[] mangas)
        {
            var pagedResult = new PagedResultOfMangaDTO
            {
                Items = mangas.ToList(),
                TotalCount = mangas.Length,
                PageNumber = 1,
                PageSize = 24,
                TotalPages = 1
            };

            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .ReturnsAsync(pagedResult);
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(pagedResult);
        }

        [Fact]
        public void MangaList_ShowsSkeletonCards_DuringLoading()
        {
            // Arrange - use TaskCompletionSource so AdvancedSearchAsync never completes
            var tcs = new TaskCompletionSource<PagedResultOfMangaDTO>();
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .Returns(tcs.Task);
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>(), It.IsAny<CancellationToken>()))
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
        public void MangaList_RendersMangaCards_WhenDataLoaded()
        {
            // Arrange
            SetupMangaSearchResult(
                new MangaDTO { MangaId = 1, Title = "Test Manga 1", TotalPages = 10, MangaAuthors = new List<MangaAuthorDTO>() },
                new MangaDTO { MangaId = 2, Title = "Test Manga 2", TotalPages = 20, MangaAuthors = new List<MangaAuthorDTO>() }
            );

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll("[data-testid='manga-card-1'], [data-testid='manga-card-2']").Count > 0, TimeSpan.FromSeconds(3));

            // Assert
            var mangaCards = cut.FindAll("[data-testid='manga-card-1'], [data-testid='manga-card-2']");
            Assert.Equal(2, mangaCards.Count);
        }

        [Fact]
        public void MangaList_ShowsPageCounter()
        {
            // Arrange
            var pagedResult = new PagedResultOfMangaDTO
            {
                Items = new List<MangaDTO>
                {
                    new MangaDTO { MangaId = 1, Title = "Test Manga", TotalPages = 10, MangaAuthors = new List<MangaAuthorDTO>() }
                },
                TotalCount = 50,
                PageNumber = 1,
                PageSize = 24,
                TotalPages = 3
            };

            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .ReturnsAsync(pagedResult);
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(pagedResult);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => !cut.Markup.Contains("skeleton-card"), TimeSpan.FromSeconds(3));

            // Assert - verify the manga count text is rendered
            var countText = cut.Find(".manga-count");
            Assert.Contains("50", countText.TextContent);
        }

        [Fact]
        public void MangaList_NavigatesToReader_OnCardClick()
        {
            // Arrange
            SetupMangaSearchResult(
                new MangaDTO { MangaId = 42, Title = "Clickable Manga", TotalPages = 15, MangaAuthors = new List<MangaAuthorDTO>() }
            );

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll("[data-testid^='manga-card-']").Count > 0, TimeSpan.FromSeconds(3));

            // Assert - the overlay link should point to the reader
            var overlayLink = cut.Find(".manga-card-overlay-link");
            Assert.NotNull(overlayLink);
            Assert.Contains("read/42/", overlayLink.GetAttribute("href"));
        }

        [Fact]
        public void MangaList_DetailsButton_ShouldPointToDetails()
        {
            // Arrange
            SetupMangaSearchResult(
                new MangaDTO { MangaId = 456, Title = "Details Test Manga", MangaAuthors = new List<MangaAuthorDTO>() }
            );

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll("[data-testid^='manga-card-']").Count > 0, TimeSpan.FromSeconds(3));

            // Assert
            var detailsBtn = cut.Find("[data-testid='details-button']");
            Assert.NotNull(detailsBtn);
            Assert.Equal("A", detailsBtn.TagName);
            Assert.Contains("manga/456", detailsBtn.GetAttribute("href"));
            Assert.Contains("Details", detailsBtn.TextContent);
        }

        [Fact]
        public void MangaList_Title_ShouldLinkToReader()
        {
            // Arrange
            SetupMangaSearchResult(
                new MangaDTO { MangaId = 789, Title = "Title Link Test", MangaAuthors = new List<MangaAuthorDTO>() }
            );

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll("[data-testid^='manga-card-']").Count > 0, TimeSpan.FromSeconds(3));

            // Assert - title should be wrapped in an anchor linking to reader
            var titleLink = cut.Find(".manga-card-title-link");
            Assert.NotNull(titleLink);
            Assert.Equal("A", titleLink.TagName);
            Assert.Contains("read/789/", titleLink.GetAttribute("href"));
        }

        [Fact]
        public void MangaList_AllCardLinks_ShouldUseRelativePaths()
        {
            // Arrange
            SetupMangaSearchResult(
                new MangaDTO { MangaId = 100, Title = "Relative Path Test", TotalPages = 10, MangaAuthors = new List<MangaAuthorDTO>() }
            );

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll("[data-testid^='manga-card-']").Count > 0, TimeSpan.FromSeconds(3));

            // Assert - overlay link should be relative
            var overlayLink = cut.Find(".manga-card-overlay-link");
            var overlayHref = overlayLink.GetAttribute("href");
            Assert.NotNull(overlayHref);
            Assert.False(overlayHref.StartsWith('/'),
                $"Overlay link href must be relative for PathBase compatibility. Got: {overlayHref}");

            // Assert - title link should be relative
            var titleLink = cut.Find(".manga-card-title-link");
            var titleHref = titleLink.GetAttribute("href");
            Assert.NotNull(titleHref);
            Assert.False(titleHref.StartsWith('/'),
                $"Title link href must be relative for PathBase compatibility. Got: {titleHref}");
        }

        [Fact]
        public void MangaList_DetailsButton_ShouldUseRelativeHref()
        {
            // Arrange
            SetupMangaSearchResult(
                new MangaDTO { MangaId = 200, Title = "Details Relative Test", MangaAuthors = new List<MangaAuthorDTO>() }
            );

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll("[data-testid^='manga-card-']").Count > 0, TimeSpan.FromSeconds(3));

            // Assert - details button href should be relative
            var detailsBtn = cut.Find("[data-testid='details-button']");
            var href = detailsBtn.GetAttribute("href");
            Assert.NotNull(href);
            Assert.False(href.StartsWith('/'),
                $"Details button href must be relative for PathBase compatibility. Got: {href}");
            Assert.StartsWith("manga/", href, StringComparison.Ordinal);
        }

        [Fact]
        public void MangaList_AllInternalAnchors_ShouldUseRelativePaths()
        {
            // Arrange
            SetupMangaSearchResult(
                new MangaDTO
                {
                    MangaId = 300,
                    Title = "All Anchors Test",
                    TotalPages = 5,
                    MangaAuthors = new List<MangaAuthorDTO>(),
                    MangaTags = new List<MangaTagDto> { new() { TagName = "test", Prefix = "female" } }
                }
            );

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll("[data-testid^='manga-card-']").Count > 0, TimeSpan.FromSeconds(3));

            // Assert - check all anchor hrefs in the rendered card
            var anchors = cut.FindAll("a[href]");
            foreach (var anchor in anchors)
            {
                var href = anchor.GetAttribute("href");
                if (string.IsNullOrEmpty(href)) continue;

                // Allow Target="_blank" links (they intentionally use absolute paths for cross-app nav)
                var target = anchor.GetAttribute("target");
                if (target == "_blank") continue;

                // Skip API paths
                if (href.StartsWith("/api/", StringComparison.Ordinal)) continue;

                // All internal navigation hrefs must be relative
                Assert.False(href.StartsWith('/'),
                    $"Internal anchor href must be relative for PathBase compatibility. Got: {href}");
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
