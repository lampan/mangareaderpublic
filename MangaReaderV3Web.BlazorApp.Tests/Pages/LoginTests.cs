using Bunit;
using MangaReaderV3Web.BlazorApp.Client.Identity;
using MangaReaderV3Web.BlazorApp.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using Microsoft.AspNetCore.Components;
using MudBlazor.Services;

namespace MangaReaderV3Web.BlazorApp.Tests.Pages
{
    public class LoginTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IAccountManagement> _mockAccountManagement;
        private readonly Mock<ISnackbar> _mockSnackbar;

        public LoginTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockAccountManagement = new Mock<IAccountManagement>();
            _mockSnackbar = new Mock<ISnackbar>();

            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockAccountManagement.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
        }

        [Fact]
        public void Login_ShouldRenderForm_WithEmailAndPassword()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Login>();

            // Assert
            Assert.Contains("Login", cut.Markup);
            Assert.Contains("Email", cut.Markup);
            Assert.Contains("Password", cut.Markup);
        }

        [Fact]
        public async Task Login_ShouldShowError_WhenLoginFails()
        {
            // Arrange
            _mockAccountManagement.Setup(a => a.LoginAsync(It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(new FormResult { Succeeded = false, ErrorList = ["Invalid credentials"] });

            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Login>();

            // Fill in form fields
            var emailInput = cut.FindAll("input")[0];
            var passwordInput = cut.FindAll("input")[1];
            emailInput.Change("test@test.com");
            passwordInput.Change("password123");

            // Act - click login button
            var button = cut.Find("[data-testid='login-submit']");
            await cut.InvokeAsync(() => button.Click());

            // Assert
            cut.WaitForAssertion(() =>
            {
                Assert.Contains("Invalid credentials", cut.Markup);
            });
        }

        [Fact]
        public async Task Login_ShouldNavigateToManga_OnSuccess()
        {
            // Arrange
            _mockAccountManagement.Setup(a => a.LoginAsync(It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(new FormResult { Succeeded = true, ErrorList = [] });

            var navManager = _ctx.Services.GetRequiredService<NavigationManager>();

            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Login>();

            // Fill in form fields
            var inputs = cut.FindAll("input");
            inputs[0].Change("test@test.com");
            inputs[1].Change("password123");

            // Act
            var button = cut.Find("[data-testid='login-submit']");
            await cut.InvokeAsync(() => button.Click());

            // Assert - must use relative path for PathBase compatibility
            cut.WaitForAssertion(() =>
            {
                var relativePath = navManager.Uri.Replace(navManager.BaseUri, "");
                Assert.Equal("manga", relativePath);
                Assert.False(relativePath.StartsWith('/'),
                    $"Login success navigation must use relative path. Got: /{relativePath}");
            });
        }

        [Fact]
        public async Task Login_ShouldShowLoadingState_DuringLogin()
        {
            // Arrange - delay the response
            var tcs = new TaskCompletionSource<FormResult>();
            _mockAccountManagement.Setup(a => a.LoginAsync(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(tcs.Task);

            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Login>();

            var inputs = cut.FindAll("input");
            inputs[0].Change("test@test.com");
            inputs[1].Change("password123");

            // Act - click login (task not completed yet)
            var button = cut.Find("[data-testid='login-submit']");
            await cut.InvokeAsync(() => button.Click());

            // Assert - should show loading state
            Assert.Contains("Logging in...", cut.Markup);

            // Cleanup
            tcs.SetResult(new FormResult { Succeeded = true, ErrorList = [] });
        }

        // Register link removed: registration is now admin-only (Pages/Register.razor
        // has [Authorize(Roles = "Admin")]) and is not advertised on the public Login page.

        public async ValueTask DisposeAsync()
        {
            _ctx.Dispose();
            await Task.CompletedTask;
        }
    }
}
