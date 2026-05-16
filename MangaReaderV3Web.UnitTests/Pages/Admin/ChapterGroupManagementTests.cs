using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.Pages.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using System.Security.Claims;

namespace MangaReaderV3Web.UnitTests.Pages.Admin
{
    public class ChapterGroupManagementTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IChapterGroupClient> _mockChapterGroupClient;
        private readonly Mock<IMangaClient> _mockMangaClient;
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<IDialogService> _mockDialogService;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;

        public ChapterGroupManagementTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockChapterGroupClient = new Mock<IChapterGroupClient>();
            _mockMangaClient = new Mock<IMangaClient>();
            _mockSnackbar = new Mock<ISnackbar>();
            _mockDialogService = new Mock<IDialogService>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();

            // Setup admin user authentication
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, "admin"),
                new Claim(ClaimTypes.Role, "Admin")
            };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Default setup - empty groups
            _mockChapterGroupClient.Setup(c => c.GetAllGroupsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<MangaChapterGroupDTO>());

            // Services
            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockChapterGroupClient.Object);
            _ctx.Services.AddSingleton(_mockMangaClient.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockDialogService.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton<IAuthorizationPolicyProvider, DefaultAuthorizationPolicyProvider>();
            _ctx.Services.AddSingleton<IAuthorizationService, DefaultAuthorizationService>();
        }

        [Fact]
        public void ChapterGroupManagement_ShouldRenderPageTitle()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ChapterGroupManagement>();

            // Assert
            Assert.Contains("Chapter Group Management", cut.Markup);
        }

        [Fact]
        public void ChapterGroupManagement_ShouldShowCreateGroupForm()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ChapterGroupManagement>();

            // Assert
            Assert.Contains("Create New Group", cut.Markup);
            Assert.Contains("Group Title", cut.Markup);
            Assert.Contains("Create Group", cut.Markup);
        }

        [Fact]
        public void ChapterGroupManagement_ShouldShowEmptyState_WhenNoGroups()
        {
            // Arrange - default setup returns empty list

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ChapterGroupManagement>();
            cut.WaitForState(() => !cut.Markup.Contains("mud-progress-linear"), TimeSpan.FromSeconds(3));

            // Assert
            Assert.Contains("No chapter groups created yet", cut.Markup);
        }

        [Fact]
        public void ChapterGroupManagement_ShouldHaveCreateGroupButton()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ChapterGroupManagement>();

            // Assert - create group button should exist with data-testid
            var markup = cut.Markup;
            Assert.Contains("data-testid=\"create-group-button\"", markup);
        }

        [Fact]
        public void ChapterGroupManagement_ShouldHaveRefreshButton()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<ChapterGroupManagement>();

            // Assert
            Assert.Contains("Refresh", cut.Markup);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
