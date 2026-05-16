using System;
using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class ChapterLinkingE2ETests : PlaywrightFixture
    {
        [Test]
        public async Task MangaDetail_ShouldShowLinkToChapterButton_ForAdminAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();

            // Act - Navigate to manga detail page
            await Page.GotoAsync(BaseUrl + "/manga/1");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Assert - Link to Chapter button should be visible for admin
            await Expect(Page.GetByTestId("link-to-chapter-btn")).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaDetail_LinkToChapterButton_ShouldNotBeVisible_ForNonAdminAsync()
        {
            // Arrange - Login as a regular (non-admin) user. Anonymous would redirect to
            // login under the lockdown, so we need a real User-role account to exercise
            // the role-gated UI hiding.
            await ClearAuthAsync();
            await LoginAsNonAdminAsync();

            // Act - Navigate to manga detail page
            await Page.GotoAsync(BaseUrl + "/manga/1");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Assert - Link to Chapter button should NOT be visible to a non-admin user
            await Expect(Page.GetByTestId("link-to-chapter-btn")).ToHaveCountAsync(0);
        }

        [Test]
        public async Task LinkToChapterDialog_ShouldOpenAndShowGroupsAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/manga/1");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Act - Click Link to Chapter button
            await Page.GetByTestId("link-to-chapter-btn").ClickAsync();

            // Assert - Dialog should open
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();

            // Assert - Dialog should have the manga title
            await Expect(Page.Locator(".mud-dialog")).ToContainTextAsync("Link");
        }

        [Test]
        public async Task LinkToChapterDialog_ShouldShowCreateGroupExpansionPanelAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/manga/1");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Act - Click Link to Chapter button
            await Page.GetByTestId("link-to-chapter-btn").ClickAsync();
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();

            // Assert - Create New Group expansion panel should exist
            await Expect(Page.Locator(".mud-dialog").GetByText("Create New Group")).ToBeVisibleAsync();
        }

        [Test]
        public async Task LinkToChapterDialog_SaveButton_ShouldExistAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/manga/1");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Act - Click Link to Chapter button
            await Page.GetByTestId("link-to-chapter-btn").ClickAsync();
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();

            // Assert - Save button should exist
            await Expect(Page.GetByTestId("save-chapter-link-btn")).ToBeVisibleAsync();
        }

        [Test]
        public async Task LinkToChapterDialog_CancelButton_ShouldCloseDialogAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/manga/1");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Act - Open dialog
            await Page.GetByTestId("link-to-chapter-btn").ClickAsync();
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();

            // Click Cancel
            await Page.Locator(".mud-dialog button:has-text('Cancel')").ClickAsync();

            // Assert - Dialog should close
            await Expect(Page.Locator(".mud-dialog")).ToHaveCountAsync(0);
        }

        [Test]
        public async Task LinkToChapterDialog_ShouldBeDisabled_InEditModeAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/manga/1");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Enter edit mode
            await Page.GetByTestId("edit-manga-button").ClickAsync();
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();

            // Assert - Link to Chapter button should be disabled
            await Expect(Page.GetByTestId("link-to-chapter-btn")).ToBeDisabledAsync();
        }
    }
}
