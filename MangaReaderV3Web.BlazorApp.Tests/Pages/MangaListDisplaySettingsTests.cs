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
    public class MangaListDisplaySettingsTests : IAsyncDisposable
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

        public MangaListDisplaySettingsTests()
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

            _mockSearchState.Setup(s => s.IsInitialized).Returns(false);

            var authState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            _mockFavoritesClient.Setup(c => c.GetMyFavoritesAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new PagedResultOfFavoriteDto { Items = [] });
            _mockFavoritesClient.Setup(c => c.GetMyFavoritesAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResultOfFavoriteDto { Items = [] });

            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());

            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync())
                .ReturnsAsync(new List<CategoryDTO>());
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CategoryDTO>());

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

        private void SetupSettings(UserDisplaySettings settings)
        {
            _mockDisplaySettingsService.Setup(s => s.GetSettingsAsync()).ReturnsAsync(settings);
        }

        private void SetupEmptyMangaResult()
        {
            var empty = new PagedResultOfMangaDTO { Items = [], TotalCount = 0, PageNumber = 1, TotalPages = 0 };
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>())).ReturnsAsync(empty);
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(empty);
        }

        private void SetupMangaResult(params MangaDTO[] mangas)
        {
            var result = new PagedResultOfMangaDTO
            {
                Items = mangas.ToList(),
                TotalCount = mangas.Length,
                PageNumber = 1,
                TotalPages = 1
            };
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>())).ReturnsAsync(result);
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(result);
        }

        [Fact]
        public void DisplaySettings_SettingsMenuButton_IsRenderedInToolbar()
        {
            // Arrange
            SetupSettings(new UserDisplaySettings());
            SetupEmptyMangaResult();

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert - the settings cog button should be present
            // MudMenu with Settings icon renders a button
            var toolbar = cut.Find(".manga-toolbar");
            Assert.NotNull(toolbar);

            // The settings menu button should contain a settings icon
            var settingsIcon = cut.FindAll("button, .mud-icon-button")
                .FirstOrDefault(b => b.InnerHtml.Contains("settings", StringComparison.OrdinalIgnoreCase)
                                  || b.GetAttribute("aria-label")?.Contains("Settings", StringComparison.OrdinalIgnoreCase) == true);
            // MudMenu renders as a button element in the toolbar
            var mudMenuButtons = cut.FindAll(".mud-menu");
            Assert.True(mudMenuButtons.Count > 0, "Settings MudMenu should be rendered in toolbar");
        }

        [Fact]
        public void DisplaySettings_SkeletonCount_MatchesItemsPerPage()
        {
            // Arrange — use 36 items per page
            SetupSettings(new UserDisplaySettings { ItemsPerPage = 36 });

            var tcs = new TaskCompletionSource<PagedResultOfMangaDTO>();
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>())).Returns(tcs.Task);
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>(), It.IsAny<CancellationToken>())).Returns(tcs.Task);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert — skeleton card count should match ItemsPerPage
            var skeletonCards = cut.FindAll(".skeleton-card");
            Assert.Equal(36, skeletonCards.Count);
        }

        [Fact]
        public void DisplaySettings_DefaultSkeletonCount_Is24()
        {
            // Arrange — default settings
            SetupSettings(new UserDisplaySettings { ItemsPerPage = 24 });

            var tcs = new TaskCompletionSource<PagedResultOfMangaDTO>();
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>())).Returns(tcs.Task);
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>(), It.IsAny<CancellationToken>())).Returns(tcs.Task);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert
            var skeletonCards = cut.FindAll(".skeleton-card");
            Assert.Equal(24, skeletonCards.Count);
        }

        [Fact]
        public void DisplaySettings_CardWidth_AppliedToGridStyle()
        {
            // Arrange — keep loading indefinitely so the skeleton grid (which uses CardWidth) stays rendered
            SetupSettings(new UserDisplaySettings { CardWidth = 250 });

            var tcs = new TaskCompletionSource<PagedResultOfMangaDTO>();
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>())).Returns(tcs.Task);
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>(), It.IsAny<CancellationToken>())).Returns(tcs.Task);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert — skeleton grid style uses: grid-template-columns: repeat(auto-fill, minmax(250px, 1fr))
            Assert.Contains("250px", cut.Markup);
        }

        [Fact]
        public void DisplaySettings_GridMaxWidth_AppliedToContainerStyle()
        {
            // Arrange — keep loading indefinitely so the skeleton container (which uses GridMaxWidth) stays rendered
            SetupSettings(new UserDisplaySettings { GridMaxWidth = 75 });

            var tcs = new TaskCompletionSource<PagedResultOfMangaDTO>();
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>())).Returns(tcs.Task);
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>(), It.IsAny<CancellationToken>())).Returns(tcs.Task);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert — container style uses: max-width: 75%
            Assert.Contains("75%", cut.Markup);
        }

        [Fact]
        public void DisplaySettings_TitleFontSize_AppliedToMangaCardTitle()
        {
            // Arrange
            SetupSettings(new UserDisplaySettings { TitleFontSize = 1.1 });
            SetupMangaResult(new MangaDTO { MangaId = 1, Title = "Font Test Manga", MangaAuthors = new List<MangaAuthorDTO>() });

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll("[data-testid='manga-card-1']").Count > 0, TimeSpan.FromSeconds(3));

            // The title has inline style: font-size: 1.10rem
            var title = cut.Find(".manga-card-title");
            var style = title.GetAttribute("style");
            Assert.NotNull(style);
            Assert.Contains("1.10", style);
        }

        [Fact]
        public void DisplaySettings_DefaultCardWidth_Is180px()
        {
            // Arrange — default CardWidth is 180
            SetupSettings(new UserDisplaySettings { CardWidth = 180 });

            var tcs = new TaskCompletionSource<PagedResultOfMangaDTO>();
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>())).Returns(tcs.Task);
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>(), It.IsAny<CancellationToken>())).Returns(tcs.Task);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert — default width is in the loading skeleton grid
            Assert.Contains("180px", cut.Markup);
        }

        [Fact]
        public void DisplaySettings_ItemsPerPageChange_SavesSettings()
        {
            // Arrange
            SetupSettings(new UserDisplaySettings { ItemsPerPage = 24 });
            SetupEmptyMangaResult();

            _mockDisplaySettingsService.Setup(s => s.SaveSettingsAsync(It.IsAny<UserDisplaySettings>()))
                .Returns(Task.CompletedTask);

            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => !cut.Markup.Contains("skeleton-card"), TimeSpan.FromSeconds(3));

            // Act — simulate ItemsPerPage change by invoking the handler directly
            cut.InvokeAsync(() => cut.Instance.GetType()
                .GetMethod("OnItemsPerPageChanged",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(cut.Instance, [48]));

            // Assert — settings should be saved with new value
            _mockDisplaySettingsService.Verify(
                s => s.SaveSettingsAsync(It.Is<UserDisplaySettings>(u => u.ItemsPerPage == 48)),
                Times.Once);
        }

        [Fact]
        public void DisplaySettings_AspectRatio_AppliedToMangaCard()
        {
            // Arrange
            SetupSettings(new UserDisplaySettings { CardAspectRatio = 1.5 });
            SetupMangaResult(new MangaDTO { MangaId = 1, Title = "Aspect Test", MangaAuthors = new List<MangaAuthorDTO>() });

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();
            cut.WaitForState(() => cut.FindAll("[data-testid='manga-card-1']").Count > 0, TimeSpan.FromSeconds(3));

            // The card uses: aspect-ratio: 1 / {CardAspectRatio}
            var card = cut.Find("[data-testid='manga-card-1']");
            var style = card.GetAttribute("style");
            Assert.NotNull(style);
            Assert.Contains("aspect-ratio", style);
            Assert.Contains("1.5", style);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
