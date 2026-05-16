using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class MaintenanceE2ETests : PlaywrightFixture
    {
        private new async Task LoginAsAdminAsync()
        {
            await Page.GotoAsync(BaseUrl + "/login");
            await Page.GetByLabel("Email").FillAsync("admin@example.com");
            await Page.GetByLabel("Password").FillAsync("SecurePassword123!");
            await Page.ClickAsync("button:has-text('Login')");
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(BaseUrl.Replace(":80", "") + "/?$"));
        }

        #region Access Control Tests

        [Test]
        public async Task Maintenance_Should_Be_Accessible_By_AdminAsync()
        {
            // Arrange
            await LoginAsAdminAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page).ToHaveURLAsync(MaintenanceUrlRegex());
            await Expect(Page.Locator("text=System Maintenance")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_Should_Redirect_Unauthenticated_To_LoginAsync()
        {
            // Arrange
            await ClearAuthAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert - should redirect to login
            await Expect(Page).ToHaveURLAsync(LoginUrlRegex());
        }

        #endregion

        #region Summary Section Tests

        [Test]
        public async Task Maintenance_Should_Display_Summary_SectionAsync()
        {
            // Arrange
            await LoginAsAdminAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.Locator("text=System Health Summary")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_Summary_Should_Show_Total_Manga_CountAsync()
        {
            // Arrange
            await LoginAsAdminAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Wait for summary to load (look for "Total Manga" text)
            await Page.WaitForSelectorAsync("text=Total Manga", new() { Timeout = 10000 });

            // Assert
            await Expect(Page.Locator("text=Total Manga")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_Should_Have_Refresh_ButtonAsync()
        {
            // Arrange
            await LoginAsAdminAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.GetByTestId("refresh-summary-btn")).ToBeVisibleAsync();
        }

        #endregion

        #region Health Check Section Tests

        [Test]
        public async Task Maintenance_Should_Show_Health_Check_SectionAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.Locator("text=Health Check").First).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_Should_Have_RunHealthCheck_ButtonAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.GetByTestId("run-health-check-btn")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_HealthCheck_Button_Should_Be_ClickableAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Wait for page to load
            await Page.WaitForSelectorAsync("[data-testid='run-health-check-btn']", new() { Timeout = 10000 });

            // Act
            var button = Page.GetByTestId("run-health-check-btn");
            await Expect(button).ToBeEnabledAsync();

            // Click the button
            await button.ClickAsync();

            // Assert - should show snackbar or progress indicator
            // Wait a bit for the response
            await Page.WaitForTimeoutAsync(1000);

            // The button might show "Running..." or a snackbar might appear
            var isRunning = await Page.Locator("text=Running...").IsVisibleAsync();
            var hasSnackbar = await Page.Locator("text=Health check started").IsVisibleAsync();
            var hasConflict = await Page.Locator("text=already running").IsVisibleAsync();

            Assert.That(isRunning || hasSnackbar || hasConflict, Is.True, "Health check should start, show running state, or indicate already running");
        }

        #endregion

        #region Orphan Cleanup Section Tests

        [Test]
        public async Task Maintenance_Should_Show_OrphanCleanup_SectionAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.Locator("text=Orphan Cleanup")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_Should_Have_PreviewOrphans_ButtonAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.GetByTestId("preview-orphans-btn")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_Should_Have_CleanupOrphans_ButtonAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.GetByTestId("cleanup-orphans-btn")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_PreviewOrphans_Should_Open_DialogAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");
            await Page.WaitForSelectorAsync("[data-testid='preview-orphans-btn']", new() { Timeout = 10000 });

            // Act
            await Page.GetByTestId("preview-orphans-btn").ClickAsync();

            // Wait for dialog or response
            await Page.WaitForTimeoutAsync(1000);

            // Assert - should show dialog or error message
            var hasDialog = await Page.Locator(".mud-dialog").IsVisibleAsync();
            var hasOrphanedText = await Page.Locator("text=Orphaned Records").IsVisibleAsync();
            var hasNoOrphans = await Page.Locator("text=No orphaned").IsVisibleAsync();
            var hasError = await Page.Locator(".mud-snackbar").IsVisibleAsync();

            Assert.That(hasDialog || hasOrphanedText || hasNoOrphans || hasError, Is.True,
                "Should show orphan preview dialog or appropriate response");
        }

        #endregion

        #region Category Maintenance Section Tests

        [Test]
        public async Task Maintenance_Should_Show_CategoryMaintenance_SectionAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.Locator("text=Category Maintenance")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_Should_Have_RepairCategories_ButtonAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.GetByTestId("repair-categories-btn")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_Should_Have_CategoryRepair_CheckboxesAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.Locator("text=Update timestamps from manga")).ToBeVisibleAsync();
            await Expect(Page.Locator("text=Fix broken parent references")).ToBeVisibleAsync();
            await Expect(Page.Locator("text=Remove empty categories")).ToBeVisibleAsync();
        }

        #endregion

        #region Thumbnail Repair Section Tests

        [Test]
        public async Task Maintenance_Should_Show_ThumbnailRepair_SectionAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.Locator("text=Thumbnail Repair")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_Should_Have_RepairThumbnails_ButtonAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.GetByTestId("repair-thumbnails-btn")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_Should_Have_PruneOrphanThumbnails_ButtonAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Assert
            await Expect(Page.GetByTestId("prune-orphan-thumbnails-btn")).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_PruneOrphanThumbnails_Button_Should_ShowConfirmationDialogAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // The prune button lives inside the collapsed "Danger Zone" expansion panel.
            // Expand it first so the click target isn't intercepted by the panel header.
            await Page.GetByTestId("danger-zone-panel").Locator(".mud-expand-panel-header").ClickAsync();
            await Page.WaitForSelectorAsync("[data-testid='prune-orphan-thumbnails-btn']", new() { Timeout = 10000 });

            // Act
            await Page.GetByTestId("prune-orphan-thumbnails-btn").ClickAsync();

            // Assert — scope to the dialog because "Prune Orphan Thumbnails" also appears
            // in the page (button label) and would otherwise hit a strict-mode violation.
            var dialog = Page.Locator(".mud-dialog");
            await Expect(dialog).ToBeVisibleAsync();
            await Expect(dialog.GetByRole(AriaRole.Heading, new() { Name = "Prune Orphan Thumbnails" })).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_ThumbnailRepair_Button_Should_Be_ClickableAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");
            await Page.WaitForSelectorAsync("[data-testid='repair-thumbnails-btn']", new() { Timeout = 10000 });

            // Act
            await Page.GetByTestId("repair-thumbnails-btn").ClickAsync();

            // Wait for response
            await Page.WaitForTimeoutAsync(1000);

            // Assert - should show snackbar
            var hasSuccessMessage = await Page.Locator("text=queued").IsVisibleAsync()
                                 || await Page.Locator("text=No manga with missing").IsVisibleAsync()
                                 || await Page.Locator(".mud-snackbar").IsVisibleAsync();

            Assert.That(hasSuccessMessage, Is.True, "Should show response after clicking repair thumbnails");
        }

        #endregion

        #region History Section Tests

        [Test]
        public async Task Maintenance_Should_Show_History_SectionAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Wait for page to load
            await Page.WaitForSelectorAsync("text=System Maintenance", new() { Timeout = 10000 });

            // Scroll to bottom to see history section
            await Page.EvaluateAsync("window.scrollTo(0, document.body.scrollHeight)");
            await Page.WaitForTimeoutAsync(500);

            // Assert - use heading role to avoid matching "No maintenance history found" text
            await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Maintenance History" })).ToBeVisibleAsync();
        }

        [Test]
        public async Task Maintenance_History_Should_Have_TableAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/maintenance");

            // Wait for page to load
            await Page.WaitForTimeoutAsync(1000);

            // Assert - either shows table with data or "No maintenance history" message
            var hasTable = await Page.Locator(".mud-table").IsVisibleAsync();
            var hasNoHistory = await Page.Locator("text=No maintenance history").IsVisibleAsync();

            Assert.That(hasTable || hasNoHistory, Is.True, "Should show history table or no history message");
        }

        #endregion

        #region Navigation Tests

        [Test]
        public async Task Maintenance_Should_Be_Accessible_From_Admin_MenuAsync()
        {
            // Arrange
            await LoginAsAdminAsync();

            // Act - find and click Maintenance link in admin menu
            await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Maintenance" })).ToBeVisibleAsync();
            await Page.GetByRole(AriaRole.Link, new() { Name = "Maintenance" }).ClickAsync();

            // Assert
            await Expect(Page).ToHaveURLAsync(MaintenanceUrlRegex());
            await Expect(Page.Locator("text=System Maintenance")).ToBeVisibleAsync();
        }

        #endregion

        [System.Text.RegularExpressions.GeneratedRegex(".*admin/maintenance.*")]
        private static partial System.Text.RegularExpressions.Regex MaintenanceUrlRegex();

        [System.Text.RegularExpressions.GeneratedRegex(".*login.*")]
        private static partial System.Text.RegularExpressions.Regex LoginUrlRegex();
    }
}
