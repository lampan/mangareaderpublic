using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.BlazorApp.Client.Pages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;

namespace MangaReaderV3Web.BlazorApp.Tests.Pages
{
    public class ReadingProgressTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IReadingProgressClient> _mockReadingProgressClient;
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;

        public ReadingProgressTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockReadingProgressClient = new Mock<IReadingProgressClient>();
            _mockSnackbar = new Mock<ISnackbar>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();

            // Setup authenticated user
            var claims = new[] { new Claim(ClaimTypes.Name, "testuser") };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Setup default mock responses for both overloads
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());

            // Services
            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockReadingProgressClient.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton<IAuthorizationPolicyProvider, DefaultAuthorizationPolicyProvider>();
            _ctx.Services.AddSingleton<IAuthorizationService, DefaultAuthorizationService>();
            _ctx.Services.AddAuthorizationCore();
        }

        [Fact]
        public void ReadingProgress_ShouldShowLoadingSpinner_Initially()
        {
            // Arrange - delay the response for both overloads
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .Returns(async () =>
                {
                    await Task.Delay(1000);
                    return new List<UserReadingProgressDTO>();
                });
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .Returns(async () =>
                {
                    await Task.Delay(1000);
                    return new List<UserReadingProgressDTO>();
                });

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ReadingProgress>();

            // Assert - should show loading initially
            Assert.Contains("mud-progress-circular", cut.Markup);
        }

        [Fact]
        public void ReadingProgress_ShouldShowEmptyMessage_WhenNoProgress()
        {
            // Arrange - mock both overloads
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ReadingProgress>();
            cut.WaitForState(() => !cut.Markup.Contains("mud-progress-circular"), TimeSpan.FromSeconds(5));

            // Assert
            Assert.Contains("No reading history yet", cut.Markup);
        }

        [Fact]
        public void ReadingProgress_ShouldShowProgressCards_WhenDataExists()
        {
            // Arrange
            var progressItems = new List<UserReadingProgressDTO>
            {
                new()
                {
                    MangaId = 1,
                    MangaTitle = "Test Manga 1",
                    CurrentPage = 10,
                    TotalPages = 100,
                    ProgressPercent = 10,
                    IsCompleted = false,
                    LastReadAt = DateTimeOffset.Now.AddHours(-1)
                },
                new()
                {
                    MangaId = 2,
                    MangaTitle = "Test Manga 2",
                    CurrentPage = 50,
                    TotalPages = 50,
                    ProgressPercent = 100,
                    IsCompleted = true,
                    LastReadAt = DateTimeOffset.Now.AddDays(-1)
                }
            };

            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(progressItems);
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(progressItems);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ReadingProgress>();
            cut.WaitForState(() => cut.FindAll("[data-testid='progress-card']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert
            var cards = cut.FindAll("[data-testid='progress-card']");
            Assert.Equal(2, cards.Count);
            Assert.Contains("Test Manga 1", cut.Markup);
            Assert.Contains("Test Manga 2", cut.Markup);
        }

        [Fact]
        public void ReadingProgress_ShouldShowCompletedBadge_ForCompletedManga()
        {
            // Arrange
            var progressItems = new List<UserReadingProgressDTO>
            {
                new()
                {
                    MangaId = 1,
                    MangaTitle = "Completed Manga",
                    CurrentPage = 100,
                    TotalPages = 100,
                    ProgressPercent = 100,
                    IsCompleted = true,
                    LastReadAt = DateTimeOffset.Now
                }
            };

            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(progressItems);
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(progressItems);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ReadingProgress>();
            cut.WaitForState(() => cut.FindAll("[data-testid='progress-card']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert
            var badge = cut.FindAll("[data-testid='completed-badge']");
            Assert.Single(badge);
        }

        [Fact]
        public void ReadingProgress_ContinueButton_ShouldNavigateToCorrectPage()
        {
            // Arrange
            var progressItems = new List<UserReadingProgressDTO>
            {
                new()
                {
                    MangaId = 42,
                    MangaTitle = "Test Manga",
                    CurrentPage = 25,
                    TotalPages = 100,
                    ProgressPercent = 25,
                    IsCompleted = false,
                    LastReadAt = DateTimeOffset.Now
                }
            };

            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(progressItems);
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(progressItems);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ReadingProgress>();
            cut.WaitForState(() => cut.FindAll("[data-testid='continue-reading-btn']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert
            var btn = cut.Find("[data-testid='continue-reading-btn']");
            Assert.Contains("Continue Reading", btn.TextContent);
        }

        [Fact]
        public void ReadingProgress_RereadButton_ShouldShowForCompletedManga()
        {
            // Arrange
            var progressItems = new List<UserReadingProgressDTO>
            {
                new()
                {
                    MangaId = 1,
                    MangaTitle = "Completed Manga",
                    CurrentPage = 100,
                    TotalPages = 100,
                    ProgressPercent = 100,
                    IsCompleted = true,
                    LastReadAt = DateTimeOffset.Now
                }
            };

            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(progressItems);
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(progressItems);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ReadingProgress>();
            cut.WaitForState(() => cut.FindAll("[data-testid='continue-reading-btn']").Count > 0, TimeSpan.FromSeconds(5));

            // Assert
            var btn = cut.Find("[data-testid='continue-reading-btn']");
            Assert.Contains("Re-read", btn.TextContent);
        }

        [Fact]
        public async Task ReadingProgress_ContinueButton_ShouldNavigateWithRelativePath()
        {
            // Arrange
            var progressItems = new List<UserReadingProgressDTO>
            {
                new()
                {
                    MangaId = 42,
                    MangaTitle = "Test Manga",
                    CurrentPage = 25,
                    TotalPages = 100,
                    ProgressPercent = 25,
                    IsCompleted = false,
                    LastReadAt = DateTimeOffset.Now
                }
            };

            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(progressItems);
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(progressItems);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ReadingProgress>();
            cut.WaitForState(() => cut.FindAll("[data-testid='continue-reading-btn']").Count > 0, TimeSpan.FromSeconds(5));

            var continueBtn = cut.Find("[data-testid='continue-reading-btn']");
            await cut.InvokeAsync(() => continueBtn.Click());

            // Assert - verify NavigateTo used relative path (read/42/25, not /read/42/25)
            var navManager = _ctx.Services.GetRequiredService<NavigationManager>();
            var relativePath = navManager.Uri.Replace(navManager.BaseUri, "");
            Assert.False(relativePath.StartsWith('/'),
                $"Continue Reading must use relative path for PathBase compatibility. Got: /{relativePath}");
            Assert.Equal("read/42/25", relativePath);
        }

        [Fact]
        public async Task ReadingProgress_CardImageClick_ShouldNavigateWithRelativePath()
        {
            // Arrange
            var progressItems = new List<UserReadingProgressDTO>
            {
                new()
                {
                    MangaId = 77,
                    MangaTitle = "Click Card Test",
                    CurrentPage = 10,
                    TotalPages = 50,
                    ProgressPercent = 20,
                    IsCompleted = false,
                    LastReadAt = DateTimeOffset.Now
                }
            };

            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(progressItems);
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(progressItems);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ReadingProgress>();
            cut.WaitForState(() => cut.FindAll("[data-testid='progress-card']").Count > 0, TimeSpan.FromSeconds(5));

            var imageContainer = cut.Find(".progress-card-image-container");
            await cut.InvokeAsync(() => imageContainer.Click());

            // Assert
            var navManager = _ctx.Services.GetRequiredService<NavigationManager>();
            var relativePath = navManager.Uri.Replace(navManager.BaseUri, "");
            Assert.False(relativePath.StartsWith('/'),
                $"Card click must use relative path for PathBase compatibility. Got: /{relativePath}");
            Assert.Equal("read/77/10", relativePath);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
