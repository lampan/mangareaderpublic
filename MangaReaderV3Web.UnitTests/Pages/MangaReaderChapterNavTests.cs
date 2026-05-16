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
    /// <summary>
    /// Note: MangaReader has complex async initialization that doesn't complete properly in bUnit
    /// due to concurrent Task.WhenAll calls, timers, and JS interop. The chapter navigation
    /// functionality is better tested via E2E tests (ChapterNavigationE2ETests).
    ///
    /// This test class verifies that the component can be instantiated with proper mocks.
    /// </summary>
    public class MangaReaderChapterNavTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IMangaClient> _mockMangaClient;
        private readonly Mock<IReadingProgressClient> _mockReadingProgressClient;
        private readonly Mock<IChapterGroupClient> _mockChapterGroupClient;
        private readonly Mock<IConfiguration> _mockConfiguration;
        private readonly MangaTransferService _transferService;
        private readonly Mock<IDisplaySettingsService> _mockDisplaySettingsService;
        private readonly Mock<IDialogService> _mockDialogService;
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;

        public MangaReaderChapterNavTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockMangaClient = new Mock<IMangaClient>();
            _mockReadingProgressClient = new Mock<IReadingProgressClient>();
            _mockChapterGroupClient = new Mock<IChapterGroupClient>();
            _mockConfiguration = new Mock<IConfiguration>();
            _transferService = new MangaTransferService();
            _mockDisplaySettingsService = new Mock<IDisplaySettingsService>();
            _mockDialogService = new Mock<IDialogService>();
            _mockSnackbar = new Mock<ISnackbar>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();

            // Setup defaults
            _mockConfiguration.Setup(c => c["ApiBaseUrl"]).Returns("http://localhost:5000");

            // Setup Settings
            _mockDisplaySettingsService.Setup(s => s.GetSettingsAsync())
                .ReturnsAsync(new UserDisplaySettings());

            // Setup unauthenticated user (simpler for tests)
            var authState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Setup default API responses
            SetupDefaultMocks();

            // Services
            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockMangaClient.Object);
            _ctx.Services.AddSingleton(_mockReadingProgressClient.Object);
            _ctx.Services.AddSingleton(_mockChapterGroupClient.Object);
            _ctx.Services.AddSingleton(_mockConfiguration.Object);
            _ctx.Services.AddSingleton(_transferService);
            _ctx.Services.AddSingleton(_mockDisplaySettingsService.Object);
            _ctx.Services.AddSingleton(_mockDialogService.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
        }

        private void SetupDefaultMocks()
        {
            var manga = new MangaDTO
            {
                MangaId = 1,
                Title = "Test Manga",
                TotalPages = 50,
                MangaAuthors = new List<MangaAuthorDTO>()
            };

            _mockMangaClient.Setup(c => c.GetByIdAsync(It.IsAny<int>(), It.IsAny<bool?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(manga);
            _mockMangaClient.Setup(c => c.IncrementViewCountAsync(It.IsAny<int>()))
                .Returns(Task.CompletedTask);

            var pages = new List<PageInfo>
            {
                new() { PageNumber = 1, FileName = "page1.jpg" },
                new() { PageNumber = 2, FileName = "page2.jpg" }
            };
            _mockMangaClient.Setup(c => c.GetPagesAsync(It.IsAny<int>()))
                .ReturnsAsync(new PageListResponse { TotalPages = pages.Count, Pages = pages });

            // No chapter group by default
            _mockChapterGroupClient.Setup(c => c.GetGroupForMangaAsync(It.IsAny<int>()))
                .ThrowsAsync(new ApiException("Not found", 404, "", null, null));
        }

        [Fact]
        public void MangaReader_CanBeInstantiated()
        {
            // Act - render the component
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaReader>(parameters => parameters
                .Add(p => p.MangaId, 1)
                .Add(p => p.PageNumber, 1));

            // Assert - component renders without throwing
            Assert.NotNull(cut);
            Assert.Contains("reader-container", cut.Markup);
        }

        [Fact]
        public void MangaReader_CallsGetPagesOnInit()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaReader>(parameters => parameters
                .Add(p => p.MangaId, 1)
                .Add(p => p.PageNumber, 1));

            // Assert - verify API was called
            _mockMangaClient.Verify(c => c.GetPagesAsync(1), Times.AtLeastOnce);
        }

        [Fact]
        public void MangaReader_CallsGetGroupForMangaOnInit()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaReader>(parameters => parameters
                .Add(p => p.MangaId, 1)
                .Add(p => p.PageNumber, 1));

            // Assert - verify chapter group API was called
            _mockChapterGroupClient.Verify(c => c.GetGroupForMangaAsync(1), Times.AtLeastOnce);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
