using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class AdminDashboardTests : PlaywrightFixture
    {
        [Test]
        public async Task AdminDashboard_Should_Be_Accessible_By_AdminAsync()
        {
            // Arrange
            // Login as admin (using helper with robust wait)
            await LoginAsAdminAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/admin/dashboard");

            // Assert
            await Expect(Page).ToHaveURLAsync(MyRegex());
            await Expect(Page.Locator("text=System Management")).ToBeVisibleAsync();
            await Expect(Page.Locator("text=PostgreSQL")).ToBeVisibleAsync();
            await Expect(Page.Locator("text=Redis Cache")).ToBeVisibleAsync();
            await Expect(Page.Locator("text=RabbitMQ (MassTransit)")).ToBeVisibleAsync();
        }

        [Test]
        public async Task AdminDashboard_Should_Unauthorized_Non_AdminAsync()
        {
            // Note: This would require a non-admin user. 
            // For now, testing redirect for unauthenticated user.
            await ClearAuthAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/admin/dashboard");

            // Assert
            // Blazor [Authorize] usually redirects to login or shows "Not authorized"
            await Expect(Page).ToHaveURLAsync(MyRegex1());
        }

        [Test]
        public async Task ClearCache_Should_Show_Success_NotificationAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/dashboard");

            // Act
            await Page.ClickAsync("button:has-text('Clear All Cache')");

            // Assert
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToHaveTextAsync("Cache cleared successfully");
        }

        [Test]
        public async Task StartStopWorkers_Should_Show_NotificationsAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/dashboard");

            // Act - Stop
            await Page.ClickAsync("button:has-text('Stop Workers')");
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToHaveTextAsync("Message workers stopping...");

            // Act - Start
            await Page.ClickAsync("button:has-text('Start Workers')");
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToHaveTextAsync("Message workers starting...");
        }

        [Test]
        public async Task AdminDashboard_Should_Show_Enhanced_Menu_OptionsAsync()
        {
            // Arrange
            await LoginAsAdminAsync();

            // Act - Expand Admin Menu (if collapsed, but we set Expanded=true by default)
            // Verify links exist
            await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Cache" })).ToBeVisibleAsync();
            await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Queues" })).ToBeVisibleAsync();

            // Navigate to Cache
            await Page.GetByRole(AriaRole.Link, new() { Name = "Cache" }).ClickAsync();
            await Expect(Page).ToHaveURLAsync(MyRegex2());
            await Expect(Page.Locator("h3:has-text('Cache Management')")).ToBeVisibleAsync();

            // Navigate to Queues
            await Page.GetByRole(AriaRole.Link, new() { Name = "Queues" }).ClickAsync();
            await Expect(Page).ToHaveURLAsync(MyRegex3());
            await Expect(Page.Locator("h3:has-text('Queue Management')")).ToBeVisibleAsync();
        }

        private new async Task LoginAsAdminAsync()
        {
            await Page.GotoAsync(BaseUrl + "/login");
            await Page.GetByLabel("Email").FillAsync("admin@example.com");
            await Page.GetByLabel("Password").FillAsync("SecurePassword123!");
            await Page.ClickAsync("button:has-text('Login')");
            // Wait for navigation - use Regex like LoginTests to be robust against trailing slashes
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(BaseUrl.Replace(":80", "") + "/?$"));
        }

        [System.Text.RegularExpressions.GeneratedRegex(".*admin/dashboard")]
        private static partial System.Text.RegularExpressions.Regex MyRegex();
        [System.Text.RegularExpressions.GeneratedRegex(".*login.*")]
        private static partial System.Text.RegularExpressions.Regex MyRegex1();
        [System.Text.RegularExpressions.GeneratedRegex(".*admin/cache")]
        private static partial System.Text.RegularExpressions.Regex MyRegex2();
        [System.Text.RegularExpressions.GeneratedRegex(".*admin/queues")]
        private static partial System.Text.RegularExpressions.Regex MyRegex3();
    }
}
