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
    public class RegisterTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IAccountManagement> _mockAccountManagement;
        private readonly Mock<ISnackbar> _mockSnackbar;

        public RegisterTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockAccountManagement = new Mock<IAccountManagement>();
            _mockSnackbar = new Mock<ISnackbar>();

            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockAccountManagement.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
        }

        [Fact]
        public void Register_ShouldRenderForm_WithAllFields()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Register>();

            // Assert
            Assert.Contains("Register", cut.Markup);
            Assert.Contains("Username", cut.Markup);
            Assert.Contains("Email", cut.Markup);
            Assert.Contains("Password", cut.Markup);
            Assert.Contains("Confirm Password", cut.Markup);
        }

        [Fact]
        public async Task Register_ShouldShowError_WhenRegistrationFails()
        {
            // Arrange
            _mockAccountManagement.Setup(a => a.RegisterAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(new FormResult { Succeeded = false, ErrorList = ["Email already taken"] });

            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Register>();

            // Fill in form fields
            var inputs = cut.FindAll("input");
            inputs[0].Change("testuser");
            inputs[1].Change("test@test.com");
            inputs[2].Change("Password123!");
            inputs[3].Change("Password123!");

            // Act
            var button = cut.Find("[data-testid='register-submit']");
            await cut.InvokeAsync(() => button.Click());

            // Assert
            cut.WaitForAssertion(() =>
            {
                Assert.Contains("Email already taken", cut.Markup);
            });
        }

        [Fact]
        public async Task Register_ShouldNavigateToLogin_OnSuccess()
        {
            // Arrange
            _mockAccountManagement.Setup(a => a.RegisterAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(new FormResult { Succeeded = true, ErrorList = [] });

            var navManager = _ctx.Services.GetRequiredService<NavigationManager>();

            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Register>();

            // Fill in form fields
            var inputs = cut.FindAll("input");
            inputs[0].Change("testuser");
            inputs[1].Change("test@test.com");
            inputs[2].Change("Password123!");
            inputs[3].Change("Password123!");

            // Act
            var button = cut.Find("[data-testid='register-submit']");
            await cut.InvokeAsync(() => button.Click());

            // Assert - must use relative path for PathBase compatibility
            cut.WaitForAssertion(() =>
            {
                var relativePath = navManager.Uri.Replace(navManager.BaseUri, "");
                Assert.Equal("login", relativePath);
                Assert.False(relativePath.StartsWith('/'),
                    $"Register success navigation must use relative path. Got: /{relativePath}");
            });
        }

        [Fact]
        public void Register_ShouldHaveLoginLink()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Register>();

            // Assert
            Assert.Contains("Login here", cut.Markup);
            var loginLink = cut.Find("[data-testid='login-link']");
            Assert.NotNull(loginLink);
        }

        [Fact]
        public void Register_LoginLink_ShouldUseRelativeHref()
        {
            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<Register>();

            // Assert
            var loginLink = cut.Find("[data-testid='login-link']");
            var href = loginLink.GetAttribute("href");
            Assert.NotNull(href);
            Assert.False(href.StartsWith('/'),
                $"Login link href must be relative for PathBase compatibility. Got: {href}");
        }

        public async ValueTask DisposeAsync()
        {
            _ctx.Dispose();
            await Task.CompletedTask;
        }
    }
}
