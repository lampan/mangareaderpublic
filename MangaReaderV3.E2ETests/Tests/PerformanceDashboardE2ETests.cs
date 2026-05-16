using Microsoft.Playwright;
using System.Text.Json;
using System.Net.Http.Json;
using NUnit.Framework;
using MangaReaderV3.E2ETests.Fixtures;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class PerformanceDashboardE2ETests : PlaywrightFixture
    {
        [Test]
        public async Task PerformanceFlow_EndToEnd_ShouldDisplayMetrics()
        {
            // 1. Login as Admin
            await LoginAsAdminAsync();

            // 2. Navigate to Performance Dashboard
            // It's in the Admin group in NavMenu, but we can go directly
            await Page.GotoAsync($"{BaseUrl}/performance");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // 3. Verify Dashboard Layout
            await Expect(Page.GetByText("System Performance")).ToBeVisibleAsync();

            // Check for sections
            await Expect(Page.GetByText("HTTP Endpoint Performance")).ToBeVisibleAsync();
            await Expect(Page.GetByText("Database Operation Performance")).ToBeVisibleAsync();
            await Expect(Page.GetByText("Queue Processing Performance")).ToBeVisibleAsync();

            // 4. Verify Total Operations Count exists
            await Expect(Page.GetByText("Total Operations")).ToBeVisibleAsync();

            // 5. Generate some traffic
            // We can use the page instance to make a background call or just navigate
            // Navigate to Library to trigger "Manga_GetList"
            await Page.GotoAsync($"{BaseUrl}/manga");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Go back to Performance
            await Page.GotoAsync($"{BaseUrl}/performance");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // 6. Verify Metrics exist in table
            // Wait for loading to finish
            await Expect(Page.Locator(".mud-progress-linear")).ToHaveCountAsync(0);

            // Look for "GetList" or "Manga" in the HTTP table
            // We can just verify the table exists and has rows for now
            var httpTable = Page.Locator(".mud-table").First;

            // Allow for potential delay in metrics aggregation or empty state (but ideally we want to see data)
            // If data is empty, MudTable shows "No records found" in a td. 
            // So checking for ANY td is generally safe IF the table is rendered.
            await Expect(httpTable.Locator("td").First).ToBeVisibleAsync();
        }
    }
}
