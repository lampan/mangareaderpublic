using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class LogoutTests : PlaywrightFixture
    {
        [Test]
        public async Task Should_Logout_Successfully()
        {
            // Arrange
            await Page.GotoAsync(BaseUrl + "/login");
            await Page.GetByLabel("Email").FillAsync("admin@example.com");
            await Page.GetByLabel("Password").FillAsync("SecurePassword123!");
            await Page.ClickAsync("button:has-text('Login')");

            // Wait for snackbar to ensure login logic completed
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToHaveTextAsync("Login successful!");

            // Wait for redirect to home
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(BaseUrl.Replace(":80", "") + "/?$"));



            // Act
            // 2. Click Logout button (it's inside AuthorizeView, so valid only if logged in)
            await Page.ClickAsync("button:has-text('Logout')");

            // Assert
            // 3. Should be redirected to login page
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(".*login"));

            // 4. Verify we are actually logged out (Logout button should be gone, Login button should appear)
            var logoutButton = Page.Locator("button:has-text('Logout')");
            await Expect(logoutButton).Not.ToBeVisibleAsync();

            // Use specific selector for Login button to avoid strict mode violations (heading vs button)
            await Expect(Page.Locator("button:has-text('Login')").First).ToBeVisibleAsync();
        }
    }
}