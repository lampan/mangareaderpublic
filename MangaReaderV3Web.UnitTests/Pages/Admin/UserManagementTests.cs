using Bunit;
using MangaReaderV3Web.Pages.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;
using MudBlazor;
using MudBlazor.Services;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text.Json;

namespace MangaReaderV3Web.UnitTests.Pages.Admin
{
    public class UserManagementTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<IDialogService> _mockDialogService;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;
        private readonly Mock<HttpMessageHandler> _mockHttpHandler;

        public UserManagementTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockSnackbar = new Mock<ISnackbar>();
            _mockDialogService = new Mock<IDialogService>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();
            _mockHttpHandler = new Mock<HttpMessageHandler>();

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

            // Setup default HTTP responses
            SetupHttpHandler();

            // Services
            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockDialogService.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton<IAuthorizationPolicyProvider, DefaultAuthorizationPolicyProvider>();
            _ctx.Services.AddSingleton<IAuthorizationService, DefaultAuthorizationService>();

            var httpClient = new HttpClient(_mockHttpHandler.Object)
            {
                BaseAddress = new Uri("http://localhost/")
            };
            _ctx.Services.AddSingleton(httpClient);
        }

        private void SetupHttpHandler()
        {
            // Mock roles endpoint
            var rolesResponse = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new[] { "Admin", "Mod", "Editor", "User" }))
            };

            // Mock users list endpoint
            var usersResponse = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    Users = new[]
                    {
                        new
                        {
                            Id = "user-1",
                            Username = "testuser1",
                            Email = "test1@test.com",
                            Roles = new[] { "User" },
                            IsLockedOut = false,
                            IsDeleted = false,
                            FavoritesCount = 5,
                            ReadingProgressCount = 3,
                            CompletedMangaCount = 1,
                            RatingsCount = 2,
                            TotalReadingTimeSeconds = 3600
                        },
                        new
                        {
                            Id = "user-2",
                            Username = "testuser2",
                            Email = "test2@test.com",
                            Roles = new[] { "Editor" },
                            IsLockedOut = true,
                            IsDeleted = false,
                            FavoritesCount = 10,
                            ReadingProgressCount = 5,
                            CompletedMangaCount = 2,
                            RatingsCount = 8,
                            TotalReadingTimeSeconds = 7200
                        }
                    },
                    TotalCount = 2,
                    Page = 1,
                    PageSize = 20,
                    TotalPages = 1
                }))
            };

            _mockHttpHandler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.RequestUri!.PathAndQuery.Contains("api/admin/users/roles")),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(rolesResponse);

            _mockHttpHandler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.RequestUri!.PathAndQuery.Contains("api/admin/users") && !r.RequestUri.PathAndQuery.Contains("roles")),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(usersResponse);
        }

        [Fact]
        public void UserManagement_ShouldRenderPageTitle()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();

            // Assert
            Assert.Contains("User Management", cut.Markup);
        }

        [Fact]
        public void UserManagement_ShouldShowSearchInput()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();

            // Assert
            Assert.Contains("data-testid=\"user-search-input\"", cut.Markup);
        }

        [Fact]
        public void UserManagement_ShouldShowUsersTable()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();
            cut.WaitForState(() => !cut.Markup.Contains("mud-progress-linear"), TimeSpan.FromSeconds(3));

            // Assert
            Assert.Contains("data-testid=\"users-table\"", cut.Markup);
        }

        [Fact]
        public void UserManagement_ShouldShowUserData_WhenLoaded()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();
            cut.WaitForState(() => cut.Markup.Contains("testuser1"), TimeSpan.FromSeconds(3));

            // Assert
            Assert.Contains("testuser1", cut.Markup);
            Assert.Contains("test1@test.com", cut.Markup);
        }

        [Fact]
        public void UserManagement_ShouldShowRoleChips()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();
            cut.WaitForState(() => cut.Markup.Contains("testuser1"), TimeSpan.FromSeconds(3));

            // Assert - should show role chips
            Assert.Contains("User", cut.Markup);
            Assert.Contains("Editor", cut.Markup);
        }

        [Fact]
        public void UserManagement_ShouldShowLockedStatus()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();
            cut.WaitForState(() => cut.Markup.Contains("testuser1"), TimeSpan.FromSeconds(3));

            // Assert - should show locked status for user-2
            Assert.Contains("Locked", cut.Markup);
            Assert.Contains("Active", cut.Markup);
        }

        [Fact]
        public void UserManagement_ShouldHaveViewDetailsButton()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();
            cut.WaitForState(() => cut.Markup.Contains("testuser1"), TimeSpan.FromSeconds(3));

            // Assert
            Assert.Contains("data-testid=\"view-user-btn\"", cut.Markup);
        }

        [Fact]
        public void UserManagement_ShouldHaveLockUnlockButtons()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();
            cut.WaitForState(() => cut.Markup.Contains("testuser1"), TimeSpan.FromSeconds(3));

            // Assert - should have lock button for active user and unlock for locked user
            Assert.Contains("data-testid=\"lock-user-btn\"", cut.Markup);
            Assert.Contains("data-testid=\"unlock-user-btn\"", cut.Markup);
        }

        [Fact]
        public void UserManagement_ShouldHaveDeleteButton()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();
            cut.WaitForState(() => cut.Markup.Contains("testuser1"), TimeSpan.FromSeconds(3));

            // Assert
            Assert.Contains("data-testid=\"delete-user-btn\"", cut.Markup);
        }

        [Fact]
        public void UserManagement_ShouldShowRoleFilter()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();

            // Assert
            Assert.Contains("Role Filter", cut.Markup);
        }

        [Fact]
        public void UserManagement_ShouldShowStatusFilter()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();

            // Assert
            Assert.Contains("Status Filter", cut.Markup);
        }

        [Fact]
        public void UserManagement_ShouldShowDeletedCheckbox()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<UserManagement>();

            // Assert
            Assert.Contains("Show Deleted", cut.Markup);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
