using Bunit;
using MangaReaderV3Web.BlazorApp.Client.Identity;
using MangaReaderV3Web.BlazorApp.Client.Layout;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using System.Security.Claims;
using System.Reflection;

namespace MangaReaderV3Web.BlazorApp.Tests.Layout
{
    public class MainLayoutTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IAccountManagement> _mockAccountManagement;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;

        public MainLayoutTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockAccountManagement = new Mock<IAccountManagement>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();

            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockAccountManagement.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton<IAuthorizationPolicyProvider, DefaultAuthorizationPolicyProvider>();
            _ctx.Services.AddSingleton<IAuthorizationService, DefaultAuthorizationService>();
            _ctx.Services.AddAuthorizationCore();
        }

        private IRenderedComponent<MainLayout> RenderWithAuth(AuthenticationState authState)
        {
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            _ctx.Render<MudPopoverProvider>();
            return _ctx.Render<MainLayout>(parameters => parameters
                .AddCascadingValue(Task.FromResult(authState)));
        }

        [Fact]
        public void MainLayout_ShouldRenderSwitchVersionButton()
        {
            // Arrange - authenticated user
            var claims = new[] { new Claim(ClaimTypes.Name, "testuser") };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);

            // Act
            var cut = RenderWithAuth(authState);

            // Assert
            var switchBtn = cut.Find("[data-testid='switch-version-menu']");
            Assert.NotNull(switchBtn);
        }

        [Fact]
        public void MainLayout_ShouldShowLoginButton_WhenNotAuthenticated()
        {
            // Arrange - unauthenticated user
            var identity = new ClaimsIdentity();
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);

            // Act
            var cut = RenderWithAuth(authState);

            // Assert
            Assert.Contains("Login", cut.Markup);
            Assert.DoesNotContain("Logout", cut.Markup);
        }

        [Fact]
        public void MainLayout_BuildHtmxUrl_FromCanonicalDetailPath_UsesHtmxDetailRoute()
        {
            var claims = new[] { new Claim(ClaimTypes.Name, "testuser") };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            var cut = RenderWithAuth(authState);

            var nav = _ctx.Services.GetRequiredService<NavigationManager>();
            nav.NavigateTo("http://localhost/manga/42");

            var method = typeof(MainLayout).GetMethod("BuildHtmxUrl", BindingFlags.Instance | BindingFlags.NonPublic);
            var result = method?.Invoke(cut.Instance, null) as string;

            Assert.Equal("/htmx/manga/detail/42", result);
        }

        [Fact]
        public void MainLayout_BuildHtmxUrl_FromNewCanonicalDetailPath_PreservesQueryAndUsesHtmxDetailRoute()
        {
            var claims = new[] { new Claim(ClaimTypes.Name, "testuser") };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            var cut = RenderWithAuth(authState);

            var nav = _ctx.Services.GetRequiredService<NavigationManager>();
            nav.NavigateTo("http://localhost/new/manga/42?page=3");

            var method = typeof(MainLayout).GetMethod("BuildHtmxUrl", BindingFlags.Instance | BindingFlags.NonPublic);
            var result = method?.Invoke(cut.Instance, null) as string;

            Assert.Equal("/htmx/manga/detail/42?page=3", result);
        }

        public async ValueTask DisposeAsync()
        {
            _ctx.Dispose();
            await Task.CompletedTask;
        }
    }
}
