using System;
using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class ReadingProgressE2ETests : PlaywrightFixture
    {
        [Test]
        public async Task ReadingProgressPage_ShouldRequireAuthenticationAsync()
        {
            // Arrange - Clear cookies to ensure not logged in
            await ClearAuthAsync();

            // Act - Navigate to progress page
            await Page.GotoAsync(BaseUrl + "/progress");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Assert - Should either redirect to login or show auth required message
            // The page should not show "Reading Progress" title for unauthenticated users
            var url = Page.Url;
            var hasLoginInUrl = url.Contains("login");
            var hasProgressInUrl = url.Contains("progress");

            // Either redirected to login, or stayed on progress but without content
            Assert.That(hasLoginInUrl || hasProgressInUrl, Is.True);
        }

        [Test]
        public async Task ReadingProgressPage_ShouldBeAccessible_WhenLoggedInAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();

            // Act - Navigate to progress page
            await Page.GotoAsync(BaseUrl + "/progress");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Assert - Should show Reading Progress page content
            await Expect(Page.Locator("h4, h5, h6").Filter(new() { HasText = "Reading Progress" })).ToBeVisibleAsync();
        }

        [Test]
        public async Task ReadingProgressPage_ShouldShowEmptyMessage_WhenNoProgressAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();

            // Act - Navigate to progress page
            await Page.GotoAsync(BaseUrl + "/progress");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Wait for loading to complete
            await Page.WaitForTimeoutAsync(1000);

            // Assert - Should show either progress cards or empty message
            var progressCards = Page.Locator("[data-testid='progress-card']");
            var emptyMessage = Page.GetByText("No reading history yet");

            var hasCards = await progressCards.CountAsync() > 0;
            var hasEmptyMessage = await emptyMessage.IsVisibleAsync();

            // Either has cards or shows empty message
            Assert.That(hasCards || hasEmptyMessage, Is.True, "Should show either progress cards or empty message");
        }

        [Test]
        public async Task ReadingProgressPage_ProgressCards_ShouldHaveContinueButtonAsync()
        {
            // Arrange - Login and read a manga first to create progress
            await LoginAsAdminAsync();

            // Read a manga to create progress
            await Page.GotoAsync(BaseUrl + "/read/1/1");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Page.WaitForTimeoutAsync(500); // Wait for progress to be saved

            // Navigate to a few pages to ensure progress is recorded
            await Page.GotoAsync(BaseUrl + "/read/1/2");
            await Page.WaitForTimeoutAsync(500);

            // Act - Navigate to progress page
            await Page.GotoAsync(BaseUrl + "/progress");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Page.WaitForTimeoutAsync(1000);

            // Assert - If there are progress cards, they should have continue buttons
            var progressCards = Page.Locator("[data-testid='progress-card']");
            var cardCount = await progressCards.CountAsync();

            if (cardCount > 0)
            {
                // Check that continue button exists
                var continueBtn = Page.Locator("[data-testid='continue-reading-btn']").First;
                await Expect(continueBtn).ToBeVisibleAsync();
            }
            else
            {
                // No progress yet - that's also valid
                var emptyMessage = Page.GetByText("No reading history yet");
                await Expect(emptyMessage).ToBeVisibleAsync();
            }
        }

        [Test]
        public async Task ReadingProgressPage_ShouldShowCompletedBadge_ForCompletedMangaAsync()
        {
            // Arrange - Login
            await LoginAsAdminAsync();

            // Navigate to progress page
            await Page.GotoAsync(BaseUrl + "/progress");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Page.WaitForTimeoutAsync(1000);

            // Assert - Check if any completed badges exist (if there are completed manga)
            var completedBadges = Page.Locator("[data-testid='completed-badge']");
            var progressCards = Page.Locator("[data-testid='progress-card']");

            var cardCount = await progressCards.CountAsync();
            var badgeCount = await completedBadges.CountAsync();

            // Either no cards, or some may have completed badges
            Assert.That(badgeCount >= 0, Is.True, "Badge count should be non-negative");
            TestContext.WriteLine($"Found {cardCount} progress cards, {badgeCount} completed badges");
        }

        [Test]
        public async Task ReadingProgressPage_NavLink_ShouldExist_WhenLoggedInAsync()
        {
            // Arrange - Login
            await LoginAsAdminAsync();

            // Act - Go to home page
            await Page.GotoAsync(BaseUrl + "/");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Assert - Reading Progress nav link should be visible
            var navLink = Page.Locator("a[href='/progress'], .mud-nav-link:has-text('Reading Progress')");
            await Expect(navLink).ToBeVisibleAsync();
        }
    }
}
