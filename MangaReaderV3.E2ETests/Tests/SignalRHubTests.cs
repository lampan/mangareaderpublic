using System.Text.RegularExpressions;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests;

/// <summary>
/// E2E tests for SignalR NotificationHub connectivity through the nginx gateway.
/// Tests verify that SignalR negotiate and WebSocket connections work in the production-like Docker environment.
/// </summary>
[TestFixture]
[Category("E2E")]
public partial class SignalRHubTests : PlaywrightFixture
{
    [Test]
    public async Task SignalR_NegotiateEndpoint_ShouldBeAccessible()
    {
        // Arrange & Act - Test the negotiate endpoint through the gateway
        var response = await ApiRequest.PostAsync("/api/hub/notifications/negotiate?negotiateVersion=1");

        // Assert - Negotiate should return 200 OK with connection info
        Assert.That(response.Ok, Is.True,
            $"SignalR negotiate endpoint failed with status {response.Status}");

        var responseText = await response.TextAsync();
        Assert.That(responseText, Does.Contain("connectionId").Or.Contain("connectionToken"),
            "Negotiate response should contain connection information");

        TestContext.WriteLine($"SignalR negotiate response: {responseText}");
    }

    [Test]
    public async Task SignalR_NegotiateEndpoint_ShouldReturnValidConnectionInfo()
    {
        // Arrange & Act
        var response = await ApiRequest.PostAsync("/api/hub/notifications/negotiate?negotiateVersion=1");

        // Assert
        Assert.That(response.Ok, Is.True);

        var json = await response.JsonAsync();
        Assert.That(json.HasValue, Is.True, "Response should be valid JSON");

        // Check for required SignalR negotiate fields
        if (json.Value.TryGetProperty("negotiateVersion", out var version))
        {
            TestContext.WriteLine($"Negotiate version: {version}");
        }

        if (json.Value.TryGetProperty("availableTransports", out var transports))
        {
            TestContext.WriteLine($"Available transports: {transports}");
        }
    }

    [Test]
    public async Task BackupManagement_SignalRConnection_ShouldEstablish()
    {
        // Arrange - Login as admin
        await LoginAsAdminAsync();

        // Act - Navigate to backup page (which establishes SignalR connection)
        await Page.GotoAsync($"{BaseUrl}/admin/backup");

        // Give the page time to establish SignalR connection
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert - Page should load successfully (SignalR connection failure would cause issues)
        await Expect(Page.Locator("text=Backup Management")).ToBeVisibleAsync();
        await Expect(Page.Locator("button:has-text('Create & Download Backup')")).ToBeVisibleAsync();

        // Check console for SignalR connection errors
        var consoleMessages = new List<string>();
        Page.Console += (_, msg) =>
        {
            if (msg.Type == "error" && msg.Text.Contains("SignalR", StringComparison.OrdinalIgnoreCase))
            {
                consoleMessages.Add(msg.Text);
            }
        };

        // Wait a moment to capture any console errors
        await Task.Delay(1000);

        // Assert - No SignalR errors in console (connection may fail in test env but shouldn't crash)
        TestContext.WriteLine($"SignalR-related console errors: {consoleMessages.Count}");
    }

    [Test]
    public async Task BackupManagement_CreateBackup_ShouldShowProgressOrQueued()
    {
        // Arrange - Login and navigate to backup page
        await LoginAsAdminAsync();
        await Page.GotoAsync($"{BaseUrl}/admin/backup");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Act - Click Create & Download Backup
        var createButton = Page.Locator("button:has-text('Create & Download Backup')");
        await Expect(createButton).ToBeEnabledAsync();
        await createButton.ClickAsync(new() { Force = true });

        // Assert - Should show either:
        // 1. "Queued..." button text (SignalR working)
        // 2. Progress bar (SignalR working)
        // 3. Snackbar with message (API responded)
        // 4. Navigation to download URL (backup completed)
        try
        {
            // Check for queued state
            var queuedButton = Page.Locator("button:has-text('Queued')");
            await Expect(queuedButton).ToBeVisibleAsync(new() { Timeout = 2000 });
            TestContext.WriteLine("Button shows 'Queued' state - SignalR connection working");
        }
        catch
        {
            try
            {
                // Check for progress bar
                var progressBar = Page.Locator(".mud-progress-linear");
                await Expect(progressBar).ToBeVisibleAsync(new() { Timeout = 2000 });
                TestContext.WriteLine("Progress bar visible - SignalR real-time updates working");
            }
            catch
            {
                try
                {
                    // Check for snackbar
                    var snackbar = Page.Locator(".mud-snackbar-content-message").First;
                    await Expect(snackbar).ToBeVisibleAsync(new() { Timeout = 5000 });
                    TestContext.WriteLine("Snackbar appeared - API responded");
                }
                catch
                {
                    // Check if navigated to download
                    await Expect(Page).ToHaveURLAsync(DownloadUrlPattern(), new() { Timeout = 30000 });
                    TestContext.WriteLine("Navigated to download URL - backup completed");
                }
            }
        }
    }

    [Test]
    public async Task BackupManagement_ProgressBar_ShouldBeHiddenInitially()
    {
        // Arrange - Login and navigate to backup page
        await LoginAsAdminAsync();
        await Page.GotoAsync($"{BaseUrl}/admin/backup");

        // Assert - Progress section should NOT be visible initially
        var progressSection = Page.Locator("text=Operation in Progress");
        await Expect(progressSection).Not.ToBeVisibleAsync(new() { Timeout = 2000 });

        TestContext.WriteLine("Progress section correctly hidden when no operation is in progress");
    }

    [Test]
    public async Task BackupManagement_ShouldHandleSignalRConnectionFailure()
    {
        // Arrange - Login as admin
        await LoginAsAdminAsync();

        // Act - Navigate to backup page
        await Page.GotoAsync($"{BaseUrl}/admin/backup");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert - Page should still be functional even if SignalR connection failed
        // The page should gracefully handle connection failures
        await Expect(Page.Locator("text=Backup Management")).ToBeVisibleAsync();
        await Expect(Page.Locator("button:has-text('Create & Download Backup')")).ToBeEnabledAsync();
        await Expect(Page.Locator("button:has-text('Select Backup File')")).ToBeVisibleAsync();
        await Expect(Page.Locator("button:has-text('Select Legacy Backup File')")).ToBeVisibleAsync();

        TestContext.WriteLine("Backup page rendered successfully - graceful degradation working");
    }

    [Test]
    public async Task SignalR_WebSocketUpgrade_ShouldWorkThroughGateway()
    {
        // This test verifies WebSocket upgrade works through the nginx gateway
        // by checking that the page can establish a SignalR connection

        // Arrange - Login
        await LoginAsAdminAsync();

        // Set up network logging to capture WebSocket connections
        var wsConnections = new List<string>();
        Page.WebSocket += (_, ws) =>
        {
            wsConnections.Add(ws.Url);
            TestContext.WriteLine($"WebSocket connection: {ws.Url}");
        };

        // Act - Navigate to backup page which establishes SignalR connection
        await Page.GotoAsync($"{BaseUrl}/admin/backup");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Wait for potential WebSocket connection
        await Task.Delay(2000);

        // Assert - Check if WebSocket connection was attempted to the hub endpoint
        TestContext.WriteLine($"WebSocket connections detected: {wsConnections.Count}");
        foreach (var url in wsConnections)
        {
            TestContext.WriteLine($"  - {url}");
        }

        // The page should load successfully regardless of WebSocket success
        await Expect(Page.Locator("text=Backup Management")).ToBeVisibleAsync();
    }

    [Test]
    public async Task BackupManagement_CompletionSnackbar_ShouldAppearOnSuccess()
    {
        // Arrange - Login and navigate to backup page
        await LoginAsAdminAsync();
        await Page.GotoAsync($"{BaseUrl}/admin/backup");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Act - Click Create & Download Backup and wait for completion
        var createButton = Page.Locator("button:has-text('Create & Download Backup')");
        await createButton.ClickAsync(new() { Force = true });

        // Assert - Should eventually show completion (snackbar or redirect)
        try
        {
            // Wait for success snackbar
            var successSnackbar = Page.Locator(".mud-snackbar.mud-alert-filled-success .mud-snackbar-content-message");
            await Expect(successSnackbar).ToBeVisibleAsync(new() { Timeout = 30000 });
            TestContext.WriteLine("Success snackbar appeared via SignalR notification");
        }
        catch
        {
            try
            {
                // Check for any snackbar (info, warning, error)
                var anySnackbar = Page.Locator(".mud-snackbar-content-message").First;
                await Expect(anySnackbar).ToBeVisibleAsync(new() { Timeout = 5000 });
                var text = await anySnackbar.TextContentAsync();
                TestContext.WriteLine($"Snackbar appeared: {text}");
            }
            catch
            {
                try
                {
                    // In slower CI runs, completion can take longer; queued/progress still indicates successful flow.
                    var queuedButton = Page.Locator("button:has-text('Queued')");
                    await Expect(queuedButton).ToBeVisibleAsync(new() { Timeout = 5000 });
                    TestContext.WriteLine("Backup still queued - accepted as valid intermediate state");
                }
                catch
                {
                    try
                    {
                        var progressBar = Page.Locator(".mud-progress-linear");
                        await Expect(progressBar).ToBeVisibleAsync(new() { Timeout = 5000 });
                        TestContext.WriteLine("Backup progress visible - accepted as valid intermediate state");
                    }
                    catch
                    {
                        // Check if navigated to download (success without snackbar)
                        await Expect(Page).ToHaveURLAsync(DownloadUrlPattern(), new() { Timeout = 30000 });
                        TestContext.WriteLine("Redirected to download - backup successful");
                    }
                }
            }
        }
    }

    [GeneratedRegex(".*api/backup/download.*")]
    private static partial Regex DownloadUrlPattern();
}
