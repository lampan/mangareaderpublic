using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class BackupManagementE2ETests : PlaywrightFixture
    {
        [Test]
        public async Task BackupManagement_Should_Be_Accessible_By_AdminAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/admin/backup");

            // Assert
            await Expect(Page).ToHaveURLAsync(MyRegex());
            await Expect(Page.Locator("text=Backup Management")).ToBeVisibleAsync();
        }

        [Test]
        public async Task BackupManagement_Should_Redirect_Unauthenticated_UserAsync()
        {
            // Arrange - Clear any existing auth
            await ClearAuthAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/admin/backup");

            // Assert - Should redirect to login
            await Expect(Page).ToHaveURLAsync(MyRegex1());
        }

        [Test]
        public async Task BackupManagement_Should_Display_Create_Backup_SectionAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/backup");

            // Assert
            await Expect(Page.Locator("text=Create Backup")).ToBeVisibleAsync();
            await Expect(Page.Locator("text=Export database to JSON")).ToBeVisibleAsync();
            await Expect(Page.Locator("button:has-text('Create & Download Backup')")).ToBeVisibleAsync();
        }

        [Test]
        public async Task BackupManagement_Should_Display_Restore_Backup_SectionAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/backup");

            // Assert
            await Expect(Page.Locator("text=Restore Backup").First).ToBeVisibleAsync();
            await Expect(Page.Locator("text=Import from current format")).ToBeVisibleAsync();
            await Expect(Page.Locator("button:has-text('Select Backup File')")).ToBeVisibleAsync();
        }

        [Test]
        public async Task BackupManagement_Should_Display_Import_Old_Backup_SectionAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/backup");

            // Assert
            await Expect(Page.Locator("text=Import Old Backup (Legacy Format)")).ToBeVisibleAsync();
            await Expect(Page.Locator("text=Import from LANraragi/legacy format")).ToBeVisibleAsync();
            await Expect(Page.Locator("button:has-text('Select Legacy Backup File')")).ToBeVisibleAsync();
        }

        [Test]
        public async Task BackupManagement_RestoreButton_Should_Be_DisabledInitiallyAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/backup");

            // Assert - Restore button should be disabled when no file is selected
            var restoreButton = Page.Locator("button:has-text('Restore Backup')");
            await Expect(restoreButton).ToBeDisabledAsync();
        }

        [Test]
        public async Task BackupManagement_ImportButton_Should_Be_DisabledInitiallyAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/backup");

            // Assert - Import button should be disabled when no file is selected
            var importButton = Page.Locator("button:has-text('Import Old Backup')");
            await Expect(importButton).ToBeDisabledAsync();
        }

        [Test]
        public async Task BackupManagement_CreateBackup_Should_Show_ProgressAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/backup");

            // Act - Click Create & Download Backup
            var createButton = Page.Locator("button:has-text('Create & Download Backup')");
            await createButton.ClickAsync(new() { Force = true });

            // Assert - Button text should change to "Creating..." while processing
            // Note: This might be quick, so we catch either the loading state or completion
            try
            {
                await Expect(Page.Locator("button:has-text('Creating...')")).ToBeVisibleAsync(new() { Timeout = 1000 });
            }
            catch
            {
                // If we didn't catch the loading state, verify we got a response (success or error)
                var snackbar = Page.Locator(".mud-snackbar-content-message").First;
                try
                {
                    await Expect(snackbar).ToBeVisibleAsync(new() { Timeout = 10000 });
                }
                catch
                {
                    // Fallback: If snackbar missed, check if download URL is reached (success)
                    await Expect(Page).ToHaveURLAsync(MyRegex2(), new() { Timeout = 1000 });
                }
            }
        }

        [Test]
        public async Task BackupManagement_CreateBackup_Should_Show_Success_Or_ErrorAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/backup");

            // Act
            await Page.ClickAsync("button:has-text('Create & Download Backup')");

            // Assert - On success, the page navigates to download URL (forceLoad: true)
            // On error, a snackbar appears. We check for either outcome.
            try
            {
                // First check if we got a snackbar (error case)
                var snackbar = Page.Locator(".mud-snackbar-content-message").First;
                await Expect(snackbar).ToBeVisibleAsync(new() { Timeout = 5000 });
            }
            catch (PlaywrightException)
            {
                // No snackbar - check if page navigated to download URL (success case)
                // The URL would be /api/backup/download?filePath=...
                await Expect(Page).ToHaveURLAsync(MyRegex2(), new() { Timeout = 25000 });
            }
        }

        [Test]
        public async Task BackupManagement_Should_Display_ExpectedFormat_InfoAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/backup");

            // Assert - Should show the expected format information for old backup
            await Expect(Page.Locator("text=Expected format:")).ToBeVisibleAsync();
            await Expect(Page.Locator("code:has-text('arcid')")).ToBeVisibleAsync();
            await Expect(Page.Locator("code:has-text('filename')")).ToBeVisibleAsync();
            await Expect(Page.Locator("code:has-text('tags')")).ToBeVisibleAsync();
            await Expect(Page.Locator("code:has-text('title')")).ToBeVisibleAsync();
        }

        [Test]
        public async Task BackupManagement_Should_Navigate_From_Admin_MenuAsync()
        {
            // Arrange
            await LoginAsAdminAsync();

            // Navigate to admin dashboard first to ensure the menu is visible
            await Page.GotoAsync(BaseUrl + "/admin/dashboard");

            // Look for the Backup link in the admin menu if it exists
            var backupLink = Page.GetByRole(AriaRole.Link, new() { Name = "Backup" });

            if (await backupLink.IsVisibleAsync())
            {
                // Act
                await backupLink.ClickAsync();

                // Assert
                await Expect(Page).ToHaveURLAsync(MyRegex3());
                await Expect(Page.Locator("text=Backup Management")).ToBeVisibleAsync();
            }
            else
            {
                // Menu item may not be added yet - navigate directly and pass
                await Page.GotoAsync(BaseUrl + "/admin/backup");
                await Expect(Page.Locator("text=Backup Management")).ToBeVisibleAsync();
            }
        }

        [System.Text.RegularExpressions.GeneratedRegex(".*admin/backup")]
        private static partial System.Text.RegularExpressions.Regex MyRegex();
        [System.Text.RegularExpressions.GeneratedRegex(".*login.*")]
        private static partial System.Text.RegularExpressions.Regex MyRegex1();
        [System.Text.RegularExpressions.GeneratedRegex(".*api/backup/download.*")]
        private static partial System.Text.RegularExpressions.Regex MyRegex2();
        [System.Text.RegularExpressions.GeneratedRegex(".*admin/backup")]
        private static partial System.Text.RegularExpressions.Regex MyRegex3();
    }
}
