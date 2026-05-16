using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.BlazorApp.Client.Pages;
using MangaReaderV3Web.BlazorApp.Client.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;

namespace MangaReaderV3Web.BlazorApp.Tests.Pages
{
    public class MangaDetailTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IMangaClient> _mockMangaClient;
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;
        private readonly MangaTransferService _transferService;

        public MangaDetailTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockMangaClient = new Mock<IMangaClient>();
            _mockSnackbar = new Mock<ISnackbar>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();
            _transferService = new MangaTransferService();

            // Setup unauthenticated user by default
            var authState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Setup default empty pages response - both overloads
            _mockMangaClient.Setup(c => c.GetPagesAsync(It.IsAny<int>()))
                .ReturnsAsync(new PageListResponse { Pages = new List<PageInfo>() });
            _mockMangaClient.Setup(c => c.GetPagesAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PageListResponse { Pages = new List<PageInfo>() });

            // Setup IncrementViewCount - both overloads
            _mockMangaClient.Setup(c => c.IncrementViewCountAsync(It.IsAny<int>()))
                .Returns(Task.CompletedTask);
            _mockMangaClient.Setup(c => c.IncrementViewCountAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Services
            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockMangaClient.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton(_transferService);
        }

        private MangaDTO CreateTestManga(int id = 1, string title = "Test Manga")
        {
            return new MangaDTO
            {
                MangaId = id,
                Title = title,
                TotalPages = 50,
                FileSize = 52428800, // 50 MB
                DateAdded = DateTimeOffset.Now.AddDays(-30),
                Rating = 4,
                Status = "completed",
                Language = "english",
                Description = "A test manga description",
                MangaAuthors = new List<MangaAuthorDTO> { new() { Name = "Test Author" } },
                MangaArtists = new List<MangaArtistDTO> { new() { Name = "Test Artist" } },
                MangaTags = new List<MangaTagDto>
                {
                    new() { TagName = "action", Prefix = "female" },
                    new() { TagName = "comedy", Prefix = "other" }
                },
                Characters = new List<string> { "Char A", "Char B" },
                Parodies = new List<string> { "Parody X" }
            };
        }

        private void SetupMangaFetch(MangaDTO manga)
        {
            _mockMangaClient.Setup(c => c.GetByIdAsync(manga.MangaId, It.IsAny<bool?>()))
                .ReturnsAsync(manga);
            _mockMangaClient.Setup(c => c.GetByIdAsync(manga.MangaId, It.IsAny<bool?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(manga);
        }

        [Fact]
        public void MangaDetail_ShouldShowLoadingSpinner_Initially()
        {
            // Arrange - delay the response
            var tcs = new TaskCompletionSource<MangaDTO>();
            _mockMangaClient.Setup(c => c.GetByIdAsync(It.IsAny<int>(), It.IsAny<bool?>()))
                .Returns(tcs.Task);
            _mockMangaClient.Setup(c => c.GetByIdAsync(It.IsAny<int>(), It.IsAny<bool?>(), It.IsAny<CancellationToken>()))
                .Returns(tcs.Task);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 1));

            // Assert
            Assert.Contains("mud-progress-circular", cut.Markup);
            Assert.Contains("Loading Manga", cut.Markup);
        }

        [Fact]
        public void MangaDetail_ShouldShowErrorMessage_WhenMangaNotFound()
        {
            // Arrange
            _mockMangaClient.Setup(c => c.GetByIdAsync(It.IsAny<int>(), It.IsAny<bool?>()))
                .ThrowsAsync(new ApiException("Not found", 404, "", null, null));
            _mockMangaClient.Setup(c => c.GetByIdAsync(It.IsAny<int>(), It.IsAny<bool?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new ApiException("Not found", 404, "", null, null));

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 999));

            // Wait for error state
            cut.WaitForState(() => cut.FindAll("[data-testid='error-message']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert
            var errorMsg = cut.Find("[data-testid='error-message']");
            Assert.NotNull(errorMsg);
        }

        [Fact]
        public void MangaDetail_ShouldDisplayMangaTitle_WhenLoaded()
        {
            // Arrange
            var manga = CreateTestManga(title: "My Amazing Manga");
            SetupMangaFetch(manga);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 1));
            cut.WaitForState(() => cut.FindAll("[data-testid='manga-title']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert
            var title = cut.Find("[data-testid='manga-title']");
            Assert.Contains("My Amazing Manga", title.TextContent);
        }

        [Fact]
        public void MangaDetail_ShouldDisplayThumbnail_WhenLoaded()
        {
            // Arrange
            var manga = CreateTestManga();
            SetupMangaFetch(manga);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 1));
            cut.WaitForState(() => cut.FindAll("[data-testid='manga-thumbnail']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert
            var thumbnail = cut.Find("[data-testid='manga-thumbnail']");
            Assert.NotNull(thumbnail);
        }

        [Fact]
        public void MangaDetail_ShouldShowBackToLibraryButton()
        {
            // Arrange
            var manga = CreateTestManga();
            SetupMangaFetch(manga);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 1));
            cut.WaitForState(() => cut.FindAll("[data-testid='back-to-library-btn']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert
            var btn = cut.Find("[data-testid='back-to-library-btn']");
            Assert.Contains("Back to Library", btn.TextContent);
        }

        [Fact]
        public void MangaDetail_ShouldShowStartReadingButton()
        {
            // Arrange
            var manga = CreateTestManga();
            SetupMangaFetch(manga);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 1));
            cut.WaitForState(() => cut.FindAll("[data-testid='start-reading-btn']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert
            var btn = cut.Find("[data-testid='start-reading-btn']");
            Assert.Contains("Start Reading", btn.TextContent);
            Assert.Contains("read/1/1", btn.GetAttribute("href"));
        }

        [Fact]
        public void MangaDetail_ShouldDisplayTags_WhenPresent()
        {
            // Arrange
            var manga = CreateTestManga();
            SetupMangaFetch(manga);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 1));
            cut.WaitForState(() => cut.FindAll("[data-testid='tags-container']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert
            var tagsContainer = cut.Find("[data-testid='tags-container']");
            Assert.Contains("action", tagsContainer.TextContent);
            Assert.Contains("comedy", tagsContainer.TextContent);
        }

        [Fact]
        public void MangaDetail_ShouldUseCacheFromTransferService()
        {
            // Arrange - pre-cache the manga
            var manga = CreateTestManga(id: 42, title: "Cached Manga");
            _transferService.CacheManga(manga);

            // Don't setup the API call - if it uses cache, it won't need it initially
            _mockMangaClient.Setup(c => c.GetByIdAsync(42, It.IsAny<bool?>()))
                .ReturnsAsync(manga);
            _mockMangaClient.Setup(c => c.GetByIdAsync(42, It.IsAny<bool?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(manga);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 42));

            // Assert - should immediately show title from cache (no loading spinner)
            Assert.Contains("Cached Manga", cut.Markup);
        }

        [Fact]
        public async Task MangaDetail_BackToLibraryButton_ShouldNavigateWithRelativePath()
        {
            // Arrange
            var manga = CreateTestManga();
            SetupMangaFetch(manga);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 1));
            cut.WaitForState(() => cut.FindAll("[data-testid='back-to-library-btn']").Count > 0, TimeSpan.FromSeconds(5));

            var backBtn = cut.Find("[data-testid='back-to-library-btn']");
            await cut.InvokeAsync(() => backBtn.Click());

            // Assert - verify NavigateTo was called with relative path "manga" (not "/manga")
            var navManager = _ctx.Services.GetRequiredService<NavigationManager>();
            var relativePath = navManager.Uri.Replace(navManager.BaseUri, "");
            Assert.Equal("manga", relativePath);
            Assert.False(relativePath.StartsWith('/'),
                "Back to Library must use relative path for PathBase compatibility");
        }

        [Fact]
        public void MangaDetail_StartReadingButton_ShouldHaveRelativeHref()
        {
            // Arrange
            var manga = CreateTestManga(id: 55);
            SetupMangaFetch(manga);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 55));
            cut.WaitForState(() => cut.FindAll("[data-testid='start-reading-btn']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert - href should be relative (read/55/1, NOT /read/55/1)
            var btn = cut.Find("[data-testid='start-reading-btn']");
            var href = btn.GetAttribute("href");
            Assert.NotNull(href);
            Assert.False(href.StartsWith('/'),
                $"Start Reading href must be relative for PathBase compatibility. Got: {href}");
            Assert.Equal("read/55/1", href);
        }

        [Fact]
        public void MangaDetail_AllInternalHrefs_ShouldBeRelative()
        {
            // Arrange
            var manga = CreateTestManga();
            SetupMangaFetch(manga);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 1));
            cut.WaitForState(() => cut.FindAll("[data-testid='manga-title']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert - find all anchor elements and verify their hrefs
            var anchors = cut.FindAll("a[href]");
            foreach (var anchor in anchors)
            {
                var href = anchor.GetAttribute("href");
                if (string.IsNullOrEmpty(href)) continue;

                // Skip external links (Target="_blank" elements use absolute URLs which is fine)
                var target = anchor.GetAttribute("target");
                if (target == "_blank") continue;

                // Skip API paths (they are absolute by design, e.g., /api/Manga/...)
                if (href.StartsWith("/api/", StringComparison.Ordinal)) continue;

                // Internal navigation hrefs must be relative
                Assert.False(href.StartsWith('/'),
                    $"Internal href must be relative for PathBase compatibility. Got: {href}");
            }
        }

        [Fact]
        public async Task MangaDetail_ErrorState_BackToLibraryButton_ShouldNavigateWithRelativePath()
        {
            // Arrange - make API throw 404
            _mockMangaClient.Setup(c => c.GetByIdAsync(It.IsAny<int>(), It.IsAny<bool?>()))
                .ThrowsAsync(new ApiException("Not found", 404, "", null, null));
            _mockMangaClient.Setup(c => c.GetByIdAsync(It.IsAny<int>(), It.IsAny<bool?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new ApiException("Not found", 404, "", null, null));

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaDetail>(p => p.Add(x => x.Id, 999));
            cut.WaitForState(() => cut.FindAll("[data-testid='back-to-library-btn']").Count > 0, TimeSpan.FromSeconds(5));

            var backBtn = cut.Find("[data-testid='back-to-library-btn']");
            await cut.InvokeAsync(() => backBtn.Click());

            // Assert
            var navManager = _ctx.Services.GetRequiredService<NavigationManager>();
            var relativePath = navManager.Uri.Replace(navManager.BaseUri, "");
            Assert.Equal("manga", relativePath);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
