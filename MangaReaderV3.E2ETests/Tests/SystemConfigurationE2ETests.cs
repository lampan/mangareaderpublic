using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class SystemConfigurationE2ETests : PlaywrightFixture
    {
        /// <summary>
        /// Sets a MudBlazor input value reliably by dispatching native DOM events
        /// that Blazor's event system captures, even under load.
        /// </summary>
        private static async Task SetInputValueAsync(ILocator input, string value)
        {
            await input.FocusAsync();
            await input.EvaluateAsync(@"(el, val) => {
                el.value = val;
                el.dispatchEvent(new Event('input', { bubbles: true }));
                el.dispatchEvent(new Event('change', { bubbles: true }));
            }", value);
        }

        [Test]
        public async Task SystemConfiguration_Should_Be_Accessible_By_Admin()
        {
            await LoginAsAdminAsync();
            await Page.GotoAsync($"{BaseUrl}/admin/configuration");

            await Expect(Page.Locator("text=System Configuration")).ToBeVisibleAsync();
            await Expect(Page.Locator("[data-testid='config-tabs']")).ToBeVisibleAsync();
        }

        [Test]
        public async Task SystemConfiguration_Should_Redirect_Unauthenticated()
        {
            // Strip auto-login state so the redirect-to-login behavior is exercised.
            await ClearAuthAsync();

            // Navigate without logging in
            await Page.GotoAsync($"{BaseUrl}/admin/configuration");

            // Should redirect to login
            await Expect(Page).ToHaveURLAsync(new Regex(".*login"));
        }

        [Test]
        public async Task SystemConfiguration_Should_Display_All_Categories()
        {
            await LoginAsAdminAsync();
            await Page.GotoAsync($"{BaseUrl}/admin/configuration");

            await Expect(Page.Locator("[data-testid='config-tabs']")).ToBeVisibleAsync();

            // Verify category tabs are present - use .mud-tab selector to only match tab headers
            var tabHeaders = Page.Locator("[data-testid='config-tabs'] .mud-tab");
            await Expect(tabHeaders.Filter(new() { HasText = "Cache" })).ToBeVisibleAsync();
            await Expect(tabHeaders.Filter(new() { HasText = "FileProcessing" })).ToBeVisibleAsync();
            await Expect(tabHeaders.Filter(new() { HasText = "Hangfire" })).ToBeVisibleAsync();
            await Expect(tabHeaders.Filter(new() { HasText = "Performance" })).ToBeVisibleAsync();
            await Expect(tabHeaders.Filter(new() { HasText = "Queue" })).ToBeVisibleAsync();
            await Expect(tabHeaders.Filter(new() { HasText = "Security" })).ToBeVisibleAsync();
        }

        [Test]
        public async Task SystemConfiguration_Should_Show_RequiresRestart_Badge()
        {
            await LoginAsAdminAsync();
            await Page.GotoAsync($"{BaseUrl}/admin/configuration");

            await Expect(Page.Locator("[data-testid='config-tabs']")).ToBeVisibleAsync();

            // Navigate to Queue tab which has restart-required settings
            var queueTab = Page.Locator("[data-testid='config-tabs'] .mud-tab").Filter(new() { HasText = "Queue" });
            await queueTab.ClickAsync();
            await Page.WaitForTimeoutAsync(500);

            await Expect(Page.Locator("[data-testid='requires-restart-badge']").First).ToBeVisibleAsync();
        }

        [Test]
        public async Task SystemConfiguration_Should_Update_Setting()
        {
            await LoginAsAdminAsync();
            await Page.GotoAsync($"{BaseUrl}/admin/configuration");

            // Wait for settings to load
            await Expect(Page.Locator("[data-testid='config-tabs']")).ToBeVisibleAsync();
            await Expect(Page.Locator("text=Cache.DefaultTTLMinutes")).ToBeVisibleAsync();

            // Read current value and set a different one (handles persistent DB state across runs)
            var input = Page.Locator("input[type='number']").First;
            var currentValue = await input.InputValueAsync();
            var newValue = int.TryParse(currentValue, out var v) ? (v == 99 ? 88 : 99).ToString() : "99";
            await SetInputValueAsync(input, newValue);

            // Wait for save button to become enabled
            var saveBtn = Page.Locator("[data-testid='config-save-btn']").First;
            await Expect(saveBtn).ToBeEnabledAsync(new() { Timeout = 10000 });

            // Click save
            await saveBtn.ClickAsync();

            // Verify success snackbar
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToContainTextAsync("saved successfully");
        }

        [Test]
        public async Task SystemConfiguration_Should_Show_Audit_History()
        {
            await LoginAsAdminAsync();
            await Page.GotoAsync($"{BaseUrl}/admin/configuration");

            await Expect(Page.Locator("[data-testid='config-tabs']")).ToBeVisibleAsync();

            // Click history button on first setting
            var historyButton = Page.Locator("button[title='View history']").First;
            await historyButton.ClickAsync();

            // Dialog should open
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();
            await Expect(Page.Locator(".mud-dialog")).ToContainTextAsync("History");
        }

        [Test]
        public async Task SystemConfiguration_Should_Reset_To_Default()
        {
            await LoginAsAdminAsync();
            await Page.GotoAsync($"{BaseUrl}/admin/configuration");

            await Expect(Page.Locator("[data-testid='config-tabs']")).ToBeVisibleAsync();

            // Read current value and set a different one (handles persistent DB state across runs)
            var input = Page.Locator("input[type='number']").First;
            var currentValue = await input.InputValueAsync();
            var newValue = int.TryParse(currentValue, out var v) ? (v == 99 ? 88 : 99).ToString() : "99";
            await SetInputValueAsync(input, newValue);

            // Wait for save button to become enabled and save
            var saveBtn = Page.Locator("[data-testid='config-save-btn']").First;
            await Expect(saveBtn).ToBeEnabledAsync(new() { Timeout = 10000 });
            await saveBtn.ClickAsync();

            // Wait for save to complete and snackbar to dismiss
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToContainTextAsync("saved successfully");
            await Expect(Page.Locator(".mud-snackbar")).ToHaveCountAsync(0, new() { Timeout = 10000 });

            // Click reset button (should now be enabled since value differs from default)
            var resetButton = Page.Locator("button[title='Reset to default']").First;
            await Expect(resetButton).ToBeEnabledAsync(new() { Timeout = 10000 });
            await resetButton.ClickAsync();

            // Verify success snackbar for reset
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToContainTextAsync("reset to default");
        }
    }
}
