using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class LoginTests : PlaywrightFixture
    {
        protected override bool AutoLoginAsAdmin => false;

        [Test]
        public async Task Should_Login_SuccessfullyAsync()
        {
            // Arrange
            // We need a user to login with. Since we are in a containerized env, 
            // we assume the seeder might have run, or we should register one if possible?
            // But we don't have a register page/API easily accessible from E2E without avoiding the feature we are building.
            // However, the user said "I've also got authentication through a login." and "I got e2e tests to click on my frontend and login".
            // So there must be a known user or I can create one via API if possible.
            // Let's look at `MangaListTests.cs` again? No, it used `ApiRequest`.
            // Let's assume there is a way to create a user via API or use a default one.
            // Looking at AuthController, there is a Register endpoint. I can use that via API.

            var email = "admin@example.com";
            var password = "SecurePassword123!";

            // We use the already seeded admin user (check PlaywrightFixture.cs for reference)


            // Act
            await Page.GotoAsync(BaseUrl + "/login");

            await Page.GetByLabel("Email").FillAsync(email);
            await Page.GetByLabel("Password").FillAsync(password);
            await Page.ClickAsync("button:has-text('Login')");

            // Assert
            // The existing code navigates to "" (home) on success.
            // URL might be http://host/ or http://host:80/. We check for ending with / or being base url.
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(BaseUrl.Replace(":80", "") + "/?$"));

            // Optionally check for a logout button or user profile to confirm login state
            // Use a simple check that we are not on login page anymore and maybe see a snackbar
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToHaveTextAsync("Login successful!");
        }

        [Test]
        public async Task Should_Show_Error_On_Invalid_CredentialsAsync()
        {
            // Act
            await Page.GotoAsync(BaseUrl + "/login");

            await Page.GetByLabel("Email").FillAsync("nonexistent@example.com");
            await Page.GetByLabel("Password").FillAsync("WrongPassword123!");
            await Page.ClickAsync("button:has-text('Login')");

            // Assert
            // Expect error message
            await Expect(Page.Locator(".mud-alert-message")).ToHaveTextAsync("Invalid email or password");
            // Should still be on login page
            await Expect(Page).ToHaveURLAsync(MyRegex());
        }

        [System.Text.RegularExpressions.GeneratedRegex(".*login")]
        private static partial System.Text.RegularExpressions.Regex MyRegex();
    }
}