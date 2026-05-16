using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class RegisterTests : PlaywrightFixture
    {
        // Registration is now admin-only ([Authorize(Roles="Admin")] on Register page).
        // We rely on the base fixture's auto-login as admin to reach /register.

        [Test]
        public async Task Should_Register_Successfully()
        {
            // Arrange
            var username = $"user_{System.Guid.NewGuid().ToString("N").Substring(0, 8)}";
            var email = $"{username}@example.com";
            var password = "SecurePassword123!";

            // Act - admin (already logged in via auto-login) navigates to register and creates a user
            await Page.GotoAsync(BaseUrl + "/register");

            await Page.GetByLabel("Username").FillAsync(username);
            await Page.GetByLabel("Email").FillAsync(email);
            await Page.GetByLabel("Password").First.FillAsync(password);
            await Page.GetByLabel("Confirm Password").FillAsync(password);

            await Page.ClickAsync("button:has-text('Register')");

            // Assert
            // Should redirect to login
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(".*login"));

            // Should show success message
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToHaveTextAsync("Registration successful! Please login.");

            // Verify we can login with the new user
            await Page.GetByLabel("Email").FillAsync(email);
            await Page.GetByLabel("Password").First.FillAsync(password);
            await Page.ClickAsync("button:has-text('Login')");

            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(BaseUrl.Replace(":80", "") + "/?$"));
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToHaveTextAsync("Login successful!");
        }

        [Test]
        public async Task Should_Show_Error_When_Password_Mismatch()
        {
            // Arrange
            var username = "mismatch";
            var email = "mismatch@example.com";
            var password = "Password123!";

            // Act
            await Page.GotoAsync(BaseUrl + "/register");

            await Page.GetByLabel("Username").FillAsync(username);
            await Page.GetByLabel("Email").FillAsync(email);
            await Page.GetByLabel("Password").First.FillAsync(password);
            await Page.GetByLabel("Confirm Password").FillAsync("DifferentPassword");

            // Trigger validation (clicking button or blurring)
            await Page.ClickAsync("button:has-text('Register')");

            // Assert
            // Should stay on page
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(".*register"));

            // Should show error on confirm password field or as form error
            // MudBlazor validation message usually appears below the field
            var errorText = Page.GetByText("Passwords do not match");
            await Expect(errorText).ToBeVisibleAsync();
        }
    }
}