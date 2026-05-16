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

namespace MangaReaderV3Web.UnitTests.Pages
{
    public class PageReaderTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IMangaClient> _mockMangaClient;
        private readonly Mock<IReadingProgressClient> _mockReadingProgressClient;
        private readonly Mock<IChapterGroupClient> _mockChapterGroupClient;
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<IDialogService> _mockDialogService;
        private readonly Mock<IConfiguration> _mockConfiguration;
        private readonly Mock<IDisplaySettingsService> _mockDisplaySettingsService;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;
        private readonly MangaTransferService _transferService;

        public PageReaderTests()
        {
            // Add fallback for JSInterop to return defaults for loose mock scenarios
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            // Mock dependencies
            _mockMangaClient = new Mock<IMangaClient>();
            _mockReadingProgressClient = new Mock<IReadingProgressClient>();
            _mockChapterGroupClient = new Mock<IChapterGroupClient>();
            _mockSnackbar = new Mock<ISnackbar>();
            _mockDialogService = new Mock<IDialogService>();
            _mockConfiguration = new Mock<IConfiguration>();
            _mockDisplaySettingsService = new Mock<IDisplaySettingsService>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();
            _transferService = new MangaTransferService();

            // Setup default configuration
            _mockConfiguration.Setup(c => c["ApiBaseUrl"]).Returns("http://localhost:5000");

            // Setup display settings
            _mockDisplaySettingsService.Setup(s => s.GetSettingsAsync()).ReturnsAsync(new UserDisplaySettings());

            // Setup auth state (unauthenticated by default)
            var authState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Setup default response for background tasks
            _mockMangaClient.Setup(c => c.GetPagesAsync(It.IsAny<int>()))
                .ReturnsAsync(new PageListResponse { TotalPages = 0, Pages = new List<PageInfo>() });

            // Setup chapter group client (no chapter group by default - returns 404)
            _mockChapterGroupClient.Setup(c => c.GetGroupForMangaAsync(It.IsAny<int>()))
                .ThrowsAsync(new ApiException("Not found", 404, "", null, null));
            _mockChapterGroupClient.Setup(c => c.GetGroupForMangaAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new ApiException("Not found", 404, "", null, null));

            // Add MudBlazor services
            _ctx.Services.AddMudServices();

            // Register specific services needed by MangaReader
            _ctx.Services.AddSingleton(_mockMangaClient.Object);
            _ctx.Services.AddSingleton(_mockReadingProgressClient.Object);
            _ctx.Services.AddSingleton(_mockChapterGroupClient.Object);
            _ctx.Services.AddSingleton(_mockConfiguration.Object);
            _ctx.Services.AddSingleton(_mockDisplaySettingsService.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockDialogService.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton(_transferService);
        }

        [Fact]
        public void PageReader_ShouldRenderComponents()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(123, 1);

            // Assert
            Assert.NotNull(cut);
            // Verify core MudBlazor components are present
            Assert.NotEmpty(cut.FindAll(".reader-container"));
        }

        [Fact]
        public void PageReader_ShouldShowLoadingState_Initially()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(123, 1);

            // Assert
            // Look for progress bar
            var progress = cut.FindComponents<MudProgressCircular>();
            Assert.NotEmpty(progress);
        }

        [Fact]
        public void PageReader_ShouldCallGetPagesAsync_OnRender()
        {
            // Arrange
            var pages = new List<PageInfo>
            {
                new() { PageNumber = 1, FileName = "page1.jpg" },
                new() { PageNumber = 2, FileName = "page2.jpg" }
            };
            var response = new PageListResponse { TotalPages = 2, Pages = pages };

            _mockMangaClient.Setup(c => c.GetPagesAsync(123))
                .ReturnsAsync(response);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = RenderReader(123, 1);

            // Assert - verify the API was called (may be called during initialization)
            _mockMangaClient.Verify(c => c.GetPagesAsync(123), Times.AtLeastOnce);
        }

        // Helper to render the component under test
        private IRenderedComponent<MangaReader> RenderReader(int mangaId, int pageNumber)
        {
            return _ctx.Render<MangaReader>(parameters => parameters
                .Add(p => p.MangaId, mangaId)
                .Add(p => p.PageNumber, pageNumber));
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
