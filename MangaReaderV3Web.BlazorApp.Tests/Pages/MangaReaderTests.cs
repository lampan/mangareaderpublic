using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.BlazorApp.Client.Pages;
using MangaReaderV3Web.BlazorApp.Client.Services;
using MangaReaderV3Web.BlazorApp.Client.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;

namespace MangaReaderV3Web.BlazorApp.Tests.Pages
{
    public class MangaReaderTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IMangaClient> _mockMangaClient;
        private readonly Mock<IReadingProgressClient> _mockReadingProgressClient;
        private readonly Mock<IChapterGroupClient> _mockChapterGroupClient;
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<IDialogService> _mockDialogService;
        private readonly Mock<IDisplaySettingsService> _mockDisplaySettingsService;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;
        private readonly MangaTransferService _transferService;

        public MangaReaderTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockMangaClient = new Mock<IMangaClient>();
            _mockReadingProgressClient = new Mock<IReadingProgressClient>();
            _mockChapterGroupClient = new Mock<IChapterGroupClient>();
            _mockSnackbar = new Mock<ISnackbar>();
            _mockDialogService = new Mock<IDialogService>();
            _mockDisplaySettingsService = new Mock<IDisplaySettingsService>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();
            _transferService = new MangaTransferService();

            // Setup display settings
            _mockDisplaySettingsService.Setup(s => s.GetSettingsAsync()).ReturnsAsync(new UserDisplaySettings());

            // Setup auth state (unauthenticated by default)
            var authState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Setup chapter group client (no chapter group by default - returns 404) - both overloads
            _mockChapterGroupClient.Setup(c => c.GetGroupForMangaAsync(It.IsAny<int>()))
                .ThrowsAsync(new ApiException("Not found", 404, "", null, null));
            _mockChapterGroupClient.Setup(c => c.GetGroupForMangaAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new ApiException("Not found", 404, "", null, null));

            // Setup IncrementViewCountAsync (do nothing) - both overloads
            _mockMangaClient.Setup(c => c.IncrementViewCountAsync(It.IsAny<int>()))
                .Returns(Task.CompletedTask);
            _mockMangaClient.Setup(c => c.IncrementViewCountAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Register services
            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockMangaClient.Object);
            _ctx.Services.AddSingleton(_mockReadingProgressClient.Object);
            _ctx.Services.AddSingleton(_mockChapterGroupClient.Object);
            _ctx.Services.AddSingleton(_mockDisplaySettingsService.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockDialogService.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton(_transferService);
        }

        private IRenderedComponent<MangaReader> RenderReader(int mangaId, int pageNumber)
        {
            return _ctx.Render<MangaReader>(parameters => parameters
                .Add(p => p.MangaId, mangaId)
                .Add(p => p.PageNumber, pageNumber));
        }

        private void SetupMangaWithPages(int mangaId, int totalPages)
        {
            var manga = new MangaDTO { MangaId = mangaId, Title = "Test Manga", TotalPages = totalPages };
            _mockMangaClient.Setup(c => c.GetByIdAsync(mangaId, false))
                .ReturnsAsync(manga);
            _mockMangaClient.Setup(c => c.GetByIdAsync(mangaId, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(manga);

            var pages = new List<PageInfo>();
            for (int i = 1; i <= totalPages; i++)
            {
                pages.Add(new PageInfo { PageNumber = i, FileName = $"page{i}.jpg" });
            }
            _mockMangaClient.Setup(c => c.GetPagesAsync(mangaId))
                .ReturnsAsync(new PageListResponse { TotalPages = totalPages, Pages = pages });
            _mockMangaClient.Setup(c => c.GetPagesAsync(mangaId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PageListResponse { TotalPages = totalPages, Pages = pages });
        }

        [Fact]
        public void MangaReader_ShouldRenderReaderContainer()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(1, 1);

            // Assert
            var containers = cut.FindAll(".reader-container");
            Assert.NotEmpty(containers);
        }

        [Fact]
        public void MangaReader_ShouldShowLoadingState_Initially()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(1, 1);

            // Assert - should show MudProgressCircular while loading
            var progress = cut.FindComponents<MudProgressCircular>();
            Assert.NotEmpty(progress);
        }

        [Fact]
        public void MangaReader_ShouldDisplayPageImage_WhenLoaded()
        {
            // Arrange
            SetupMangaWithPages(1, 10);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(1, 3);
            cut.WaitForState(() => cut.FindAll("img.reader-page-image").Count > 0, TimeSpan.FromSeconds(3));

            // Assert
            var img = cut.Find("img.reader-page-image");
            Assert.Contains("/api/Manga/1/page/3", img.GetAttribute("src"));
        }

        [Fact]
        public void MangaReader_LongStrip_ShouldRenderPageIndexMarkers_ForObserverTracking()
        {
            // Arrange
            SetupMangaWithPages(1, 3);
            _mockDisplaySettingsService.Setup(s => s.GetSettingsAsync()).ReturnsAsync(new UserDisplaySettings
            {
                Layout = ReaderLayoutMode.LongStrip,
                WebtoonMode = true
            });

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(1, 1);
            cut.WaitForState(() => cut.FindAll(".webtoon-reader-strip img.reader-page-image").Count == 3, TimeSpan.FromSeconds(3));

            // Assert
            var images = cut.FindAll(".webtoon-reader-strip img.reader-page-image");
            Assert.Equal("1", images[0].GetAttribute("data-page-index"));
            Assert.Equal("2", images[1].GetAttribute("data-page-index"));
            Assert.Equal("3", images[2].GetAttribute("data-page-index"));
        }

        [Fact]
        public void MangaReader_ShouldShowPageCounter()
        {
            // Arrange
            SetupMangaWithPages(1, 10);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(1, 5);
            cut.WaitForState(() => cut.FindAll("[data-testid='reader-page-counter']").Count > 0, TimeSpan.FromSeconds(3));

            // Assert
            var pageCounter = cut.Find("[data-testid='reader-page-counter']");
            Assert.Contains("5", pageCounter.TextContent);
            Assert.Contains("10", pageCounter.TextContent);
        }

        [Fact]
        public void MangaReader_ShouldHaveNavigationZones()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(1, 1);

            // Assert
            Assert.NotEmpty(cut.FindAll("[data-testid='zone-left']"));
            Assert.NotEmpty(cut.FindAll("[data-testid='zone-middle']"));
            Assert.NotEmpty(cut.FindAll("[data-testid='zone-right']"));
        }

        [Fact]
        public void MangaReader_ShouldCallGetPagesAsync_OnRender()
        {
            // Arrange
            SetupMangaWithPages(123, 2);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(123, 1);

            // Assert - verify the API was called
            _mockMangaClient.Verify(c => c.GetPagesAsync(123), Times.AtLeastOnce);
        }

        [Fact]
        public void MangaReader_CallsGetGroupForMangaOnInit()
        {
            // Arrange
            SetupMangaWithPages(1, 10);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(1, 1);

            // Assert - verify chapter group API was called
            _mockChapterGroupClient.Verify(c => c.GetGroupForMangaAsync(1), Times.AtLeastOnce);
        }

        [Fact]
        public void MangaReader_ShouldHaveSettingsButton()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(1, 1);

            // Assert
            var settingsButton = cut.FindAll("[data-testid='reader-settings-button']");
            Assert.NotEmpty(settingsButton);
        }

        [Fact]
        public void MangaReader_ShouldHaveFullscreenButton()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(1, 1);

            // Assert
            var fullscreenButton = cut.FindAll("[data-testid='reader-fullscreen-button']");
            Assert.NotEmpty(fullscreenButton);
        }

        [Fact]
        public void MangaReader_ShouldHaveDirectionToggle()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(1, 1);

            // Assert
            var directionToggle = cut.FindAll("[data-testid='reader-direction-toggle']");
            Assert.NotEmpty(directionToggle);
        }

        [Fact]
        public async Task MangaReader_BackButton_ShouldNavigateToMangaDetailWithRelativePath()
        {
            // Arrange
            SetupMangaWithPages(42, 10);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(42, 3);
            cut.WaitForState(() => cut.FindAll("[data-testid='reader-back-button']").Count > 0, TimeSpan.FromSeconds(3));

            var backButton = cut.Find("[data-testid='reader-back-button'] button");
            await cut.InvokeAsync(() => backButton.Click());

            // Assert - verify NavigateTo was called with relative path (no leading /)
            var navManager = _ctx.Services.GetRequiredService<NavigationManager>();
            Assert.Contains("manga/42", navManager.Uri);
            Assert.DoesNotContain("/manga/42", navManager.Uri.Replace(navManager.BaseUri, ""));
        }

        [Fact]
        public async Task MangaReader_HomeButton_ShouldNavigateToMangaListWithRelativePath()
        {
            // Arrange
            SetupMangaWithPages(1, 10);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(1, 5);
            cut.WaitForState(() => cut.FindAll("[data-testid='reader-home-button']").Count > 0, TimeSpan.FromSeconds(3));

            var homeButton = cut.Find("[data-testid='reader-home-button'] button");
            await cut.InvokeAsync(() => homeButton.Click());

            // Assert - verify NavigateTo was called with relative path
            var navManager = _ctx.Services.GetRequiredService<NavigationManager>();
            var relativePath = navManager.Uri.Replace(navManager.BaseUri, "");
            Assert.Equal("manga", relativePath);
        }

        [Fact]
        public async Task MangaReader_ZoneRight_ShouldNavigateWithRelativePath()
        {
            // Arrange
            SetupMangaWithPages(5, 10);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(5, 3);
            cut.WaitForState(() => cut.FindAll("img.reader-page-image").Count > 0, TimeSpan.FromSeconds(3));

            var zoneRight = cut.Find("[data-testid='zone-right']");
            await cut.InvokeAsync(() => zoneRight.Click());

            // Assert - navigation should use relative path (read/5/N)
            var navManager = _ctx.Services.GetRequiredService<NavigationManager>();
            var relativePath = navManager.Uri.Replace(navManager.BaseUri, "");
            Assert.StartsWith("read/", relativePath, StringComparison.Ordinal);
            Assert.False(relativePath.StartsWith("/", StringComparison.Ordinal),
                $"Zone click must use relative path for PathBase compatibility. Got: {relativePath}");
        }

        [Fact]
        public async Task MangaReader_AllNavigateToPaths_ShouldBeRelative()
        {
            // Arrange
            SetupMangaWithPages(7, 10);

            // Act - render and click back button, check for absolute path
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(7, 1);
            cut.WaitForState(() => cut.FindAll("[data-testid='reader-back-button']").Count > 0, TimeSpan.FromSeconds(3));

            var backButton = cut.Find("[data-testid='reader-back-button'] button");
            await cut.InvokeAsync(() => backButton.Click());

            // Assert - the URI after BaseUri should NOT start with /
            var navManager = _ctx.Services.GetRequiredService<NavigationManager>();
            var relativePath = navManager.Uri.Replace(navManager.BaseUri, "");
            Assert.False(relativePath.StartsWith('/'),
                $"NavigateTo path must be relative for PathBase compatibility. Got absolute path: /{relativePath}");
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
