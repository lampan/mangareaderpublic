using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using System.Net;
using System.Net.Sockets;

namespace MangaReaderV3.E2ETests.Fixtures
{
    public class PlaywrightFixture : PageTest
    {
        protected string BaseUrl { get; private set; } = null!;
        protected string GatewayUrl { get; private set; } = null!;
        private bool _tracingStarted;

        /// <summary>
        /// When true (default), SetupAsync logs the browser in as admin before each test.
        /// Override to <c>false</c> in test classes that exercise anonymous flows
        /// (Login/Register/Logout, redirect-to-login assertions).
        /// </summary>
        protected virtual bool AutoLoginAsAdmin => true;

        [SetUp]
        public async Task SetupAsync()
        {
            TestContext.Progress.WriteLine($"Start Test: {TestContext.CurrentContext.Test.Name}");

            // Handle Headless override
            var headlessStr = Environment.GetEnvironmentVariable("HEADLESS");
            if (!string.IsNullOrEmpty(headlessStr) && bool.TryParse(headlessStr, out bool headless))
            {
                // Playwright NUnit PageTest doesn't expose a direct way to change launch options easily in SetUp 
                // without overriding BrowserType.LaunchAsync, but for docker compatibility we usually stick to defaults.
                // However, the user can set this in their local environment.
            }

            BaseUrl = GetRequiredEnvironmentVariable("BASE_URL");
            GatewayUrl = GetRequiredEnvironmentVariable("GATEWAY_URL");
            var apiBaseUrl = GetRequiredEnvironmentVariable("API_BASE_URL");

            EnsureSafeE2EEnvironment(BaseUrl, GatewayUrl, apiBaseUrl);

            await Context.Tracing.StartAsync(new()
            {
                Screenshots = true,
                Snapshots = true,
                Sources = true
            });
            _tracingStarted = true;

            // Initialize API Request Context for data seeding

            // Create API context without auth first
            var tempApiContext = await Playwright.APIRequest.NewContextAsync(new()
            {
                BaseURL = apiBaseUrl
            });

            // Login to get JWT token
            string? token = null;
            try
            {
                var loginResponse = await tempApiContext.PostAsync("/api/Auth/login", new()
                {
                    DataObject = new
                    {
                        email = "admin@example.com",
                        password = "SecurePassword123!"
                    },
                    // Short timeout for local mock runs
                    Timeout = 2000
                });

                if (loginResponse.Ok)
                {
                    var loginResult = await loginResponse.JsonAsync();
                    if (loginResult?.TryGetProperty("accessToken", out var tokenProperty) == true)
                    {
                        token = tokenProperty.GetString();
                    }
                }
                else
                {
                    var errorText = await loginResponse.TextAsync();
                    TestContext.Out.WriteLine($"Note: Authentication seeding skipped (API returned {loginResponse.Status}). This is expected for MockTests.");
                }
            }
            catch (Exception ex)
            {
                TestContext.Out.WriteLine($"Note: Authentication seeding skipped (Could not connect to API). This is expected for MockTests. Error: {ex.Message}");
            }

            await tempApiContext.DisposeAsync();

            // Create authenticated API context
            var headers = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(token))
            {
                headers["Authorization"] = $"Bearer {token}";
            }

            ApiRequest = await Playwright.APIRequest.NewContextAsync(new()
            {
                BaseURL = apiBaseUrl,
                ExtraHTTPHeaders = headers
            });

            // Site is now login-required by default. Pre-authenticate the browser via
            // the appropriate login form so tests can navigate freely. Tests that need
            // to start anonymous (Login/Register/Logout, redirect-to-login assertions)
            // override AutoLoginAsAdmin to false.
            if (AutoLoginAsAdmin && !string.IsNullOrEmpty(token))
            {
                try
                {
                    await PerformAutoLoginAsync();
                }
                catch (Exception ex)
                {
                    TestContext.Out.WriteLine($"Warning: Auto-login failed: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Hook for subclasses targeting a non-WASM frontend (HTMX, BlazorApp). Default
        /// logs into the classic WASM app at <see cref="BaseUrl"/>. Override when a test
        /// class always runs against a different frontend so auto-login uses the right form.
        /// </summary>
        protected virtual Task PerformAutoLoginAsync() => LoginAsAdminAsync();

        private static string GetRequiredEnvironmentVariable(string name)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException(
                    $"E2E safety check failed: required environment variable '{name}' is missing. " +
                    "Run E2E through the isolated stack (run-e2e.ps1 / docker-compose.e2e.yml).");
            }
            return value;
        }

        private static void EnsureSafeE2EEnvironment(string baseUrl, string gatewayUrl, string apiBaseUrl)
        {
            var allowNonIsolated = string.Equals(
                Environment.GetEnvironmentVariable("E2E_ALLOW_NON_ISOLATED"),
                "true",
                StringComparison.OrdinalIgnoreCase);

            var isIsolated = string.Equals(
                Environment.GetEnvironmentVariable("E2E_ISOLATED"),
                "true",
                StringComparison.OrdinalIgnoreCase);

            if (allowNonIsolated)
            {
                TestContext.Out.WriteLine("WARNING: E2E_ALLOW_NON_ISOLATED=true. Safety guard bypassed.");
                return;
            }

            if (!isIsolated)
            {
                throw new InvalidOperationException(
                    "E2E safety check failed: E2E_ISOLATED=true is required to run data-mutating E2E tests.");
            }

            // Extra guard: prevent accidental localhost runs unless explicitly bypassed.
            if (IsLocalHost(baseUrl) || IsLocalHost(gatewayUrl) || IsLocalHost(apiBaseUrl))
            {
                throw new InvalidOperationException(
                    "E2E safety check failed: localhost/loopback endpoints are blocked. " +
                    "Use docker-compose.e2e.yml service hosts or set E2E_ALLOW_NON_ISOLATED=true intentionally.");
            }

            EnsureHostResolvable(baseUrl, "BASE_URL");
            EnsureHostResolvable(gatewayUrl, "GATEWAY_URL");
            EnsureHostResolvable(apiBaseUrl, "API_BASE_URL");
        }

        private static bool IsLocalHost(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
                return false;

            var host = uri.Host;
            return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "::1", StringComparison.OrdinalIgnoreCase)
                || IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip);
        }

        private static void EnsureHostResolvable(string url, string variableName)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                throw new InvalidOperationException(
                    $"E2E safety check failed: {variableName} is not a valid absolute URL: '{url}'.");
            }

            try
            {
                var addresses = Dns.GetHostAddresses(uri.Host);
                if (addresses.Length == 0)
                {
                    throw new InvalidOperationException(
                        $"E2E infrastructure check failed: host '{uri.Host}' from {variableName} is not resolvable. " +
                        "Run tests with .\\run-e2e.ps1 so they execute inside the docker-compose.e2e network.");
                }
            }
            catch (Exception ex) when (ex is SocketException or ArgumentException)
            {
                throw new InvalidOperationException(
                    $"E2E infrastructure check failed: host '{uri.Host}' from {variableName} is not resolvable. " +
                    "Run tests with .\\run-e2e.ps1 so they execute inside the docker-compose.e2e network.", ex);
            }
        }

        protected IAPIRequestContext ApiRequest { get; private set; } = null!;

        public async Task LoginAsAdminAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/login");
            await Page.GetByLabel("Email").FillAsync("admin@example.com");
            await Page.GetByLabel("Password").FillAsync("SecurePassword123!");
            await Page.ClickAsync("button:has-text('Login')");
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(BaseUrl!.Replace(":80", "") + "/?$"));
        }

        /// <summary>
        /// Logs into the classic WASM frontend as a non-admin (User role) account. Creates the
        /// account via the admin user-create endpoint on first call (admin-only and idempotent —
        /// subsequent calls reuse the same email/password). Use to assert that admin-only UI
        /// is hidden for regular users without simulating it via anonymous (which now redirects).
        /// </summary>
        public async Task LoginAsNonAdminAsync()
        {
            const string email = "regularuser@example.com";
            const string username = "regularuser";
            const string password = "RegularUser123!";

            // Issue an admin-scoped API token so we can hit POST /api/admin/users.
            var apiBaseUrl = GetRequiredEnvironmentVariable("API_BASE_URL");
            var bootstrap = await Playwright.APIRequest.NewContextAsync(new() { BaseURL = apiBaseUrl });
            try
            {
                var loginResponse = await bootstrap.PostAsync("/api/Auth/login", new()
                {
                    DataObject = new { email = "admin@example.com", password = "SecurePassword123!" }
                });
                if (loginResponse.Ok)
                {
                    var json = await loginResponse.JsonAsync();
                    if (json?.TryGetProperty("accessToken", out var tokenProp) == true)
                    {
                        var token = tokenProp.GetString();
                        // Create the user (409/400 if already exists — fine to ignore).
                        await bootstrap.PostAsync("/api/admin/users", new()
                        {
                            DataObject = new { username, email, password, role = "User" },
                            Headers = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" }
                        });
                    }
                }
            }
            finally
            {
                await bootstrap.DisposeAsync();
            }

            // If we're already on the /login page (e.g. after ClearAuth), skip the goto so the
            // page state stays consistent. Otherwise navigate fresh.
            if (!Page.Url.Contains("/login", StringComparison.OrdinalIgnoreCase))
            {
                await Page.GotoAsync($"{BaseUrl}/login");
            }
            await Page.GetByLabel("Email").FillAsync(email);
            await Page.GetByLabel("Password").FillAsync(password);
            await Page.ClickAsync("button:has-text('Login')");
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(BaseUrl!.Replace(":80", "") + "/?$"));
        }

        /// <summary>Logs into the HTMX frontend (cookie-based session auth).</summary>
        public async Task LoginAsAdminHtmxAsync()
        {
            await Page.GotoAsync($"{GatewayUrl}/htmx/Login");
            await Page.Locator("input[name='Username']").FillAsync("admin@example.com");
            await Page.Locator("input[name='Password']").FillAsync("SecurePassword123!");
            await Page.ClickAsync("button:has-text('Login')");
            await Expect(Page).ToHaveURLAsync(
                new System.Text.RegularExpressions.Regex(@".*/htmx/(manga|Manga|Manga/Index).*"),
                new() { Timeout = 10000 });
        }

        /// <summary>Logs into the new Blazor Web App frontend (served at /new/).</summary>
        public async Task LoginAsAdminNewAppAsync()
        {
            await Page.GotoAsync($"{GatewayUrl}/new/login");

            // MudTextField puts the data-testid directly on the inner <input>. Wait for it
            // to be visible — SSR includes the markup, visibility lands once WASM hydrates.
            var emailInput = Page.GetByTestId("login-email");
            await emailInput.WaitForAsync(new() { Timeout = 30000, State = WaitForSelectorState.Visible });
            await emailInput.FillAsync("admin@example.com");
            await Page.GetByTestId("login-password").FillAsync("SecurePassword123!");
            await Page.GetByTestId("login-submit").ClickAsync();
            await Expect(Page).ToHaveURLAsync(
                new System.Text.RegularExpressions.Regex(@".*/new/(manga|Manga)?.*"),
                new() { Timeout = 15000 });
        }

        /// <summary>Logs into the classic WASM frontend via the gateway (so localStorage
        /// is scoped to the gateway origin, not the direct web container).</summary>
        public async Task LoginAsAdminClassicViaGatewayAsync()
        {
            await Page.GotoAsync($"{GatewayUrl}/login");
            await Page.GetByLabel("Email").FillAsync("admin@example.com");
            await Page.GetByLabel("Password").FillAsync("SecurePassword123!");
            await Page.ClickAsync("button:has-text('Login')");
            await Expect(Page).ToHaveURLAsync(
                new System.Text.RegularExpressions.Regex($"{System.Text.RegularExpressions.Regex.Escape(GatewayUrl!)}/?$"),
                new() { Timeout = 10000 });
        }

        /// <summary>Logs into all three frontends via the gateway. Used by site-switcher
        /// tests that navigate freely between Classic, New, and HTMX.</summary>
        public async Task LoginAsAdminAllFrontendsAsync()
        {
            await LoginAsAdminClassicViaGatewayAsync();
            await LoginAsAdminNewAppAsync();
            await LoginAsAdminHtmxAsync();
        }

        /// <summary>
        /// Opens the version-switch MudMenu and clicks the destination menu item. Retries
        /// once after a hydration delay if the URL doesn't change — MudMenu's @onclick
        /// only fires post-WASM-hydration, so the first attempt can land too early on
        /// SSR-rendered pages (BlazorApp / NewApp).
        /// </summary>
        public async Task SwitchVersionAsync(string destinationTestId, System.Text.RegularExpressions.Regex expectedUrl)
        {
            await OpenMenuAndClickItemAsync(destinationTestId);
            try
            {
                await Expect(Page).ToHaveURLAsync(expectedUrl, new() { Timeout = 5000 });
                return;
            }
            catch (Microsoft.Playwright.PlaywrightException)
            {
                await Page.WaitForTimeoutAsync(1500);
                await OpenMenuAndClickItemAsync(destinationTestId);
                await Expect(Page).ToHaveURLAsync(expectedUrl, new() { Timeout = 10000 });
            }
        }

        private async Task OpenMenuAndClickItemAsync(string destinationTestId)
        {
            var menu = Page.GetByTestId("switch-version-menu");
            await Expect(menu).ToBeVisibleAsync(new() { Timeout = 5000 });
            await menu.ClickAsync();
            var item = Page.GetByTestId(destinationTestId);
            await item.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 10000 });
            await item.ClickAsync();
        }

        /// <summary>
        /// Clicks an element and waits for the URL to change to one matching the given
        /// regex. If the URL hasn't changed after a short wait (a tell that the click
        /// landed before WASM hydration attached the @onclick handler), waits a beat and
        /// re-clicks. Use for buttons in BlazorApp / NewApp tests where SSR-then-hydrate
        /// makes the first click unreliable.
        /// </summary>
        public async Task ClickAndWaitForUrlAsync(
            ILocator clickable,
            System.Text.RegularExpressions.Regex expectedUrl,
            int firstAttemptTimeoutMs = 5000,
            int retryDelayMs = 1500,
            int retryTimeoutMs = 10000)
        {
            await clickable.ClickAsync();
            try
            {
                await Expect(Page).ToHaveURLAsync(expectedUrl, new() { Timeout = firstAttemptTimeoutMs });
                return;
            }
            catch (Microsoft.Playwright.PlaywrightException)
            {
                // First click likely fired before WASM hydration. Wait, retry once.
                await Page.WaitForTimeoutAsync(retryDelayMs);
                await clickable.ClickAsync();
                await Expect(Page).ToHaveURLAsync(expectedUrl, new() { Timeout = retryTimeoutMs });
            }
        }

        /// <summary>
        /// Clears every form of session state Playwright can see: cookies, plus
        /// localStorage / sessionStorage on whichever origin the page is currently on.
        /// Use this in tests that assert "anonymous user is redirected to login" — the
        /// classic-app fixture auto-logs-in into localStorage, so cookie-only clears
        /// leave the user signed in.
        /// </summary>
        public async Task ClearAuthAsync()
        {
            await Page.Context.ClearCookiesAsync();
            try
            {
                // Navigate to a same-origin page first so JS can touch storage.
                if (Page.Url == "about:blank" || string.IsNullOrEmpty(Page.Url))
                {
                    await Page.GotoAsync(BaseUrl);
                }
                await Page.EvaluateAsync("() => { try { localStorage.clear(); sessionStorage.clear(); } catch (e) {} }");
            }
            catch
            {
                // Best-effort: storage may be unreachable from a redirect target.
            }
        }

        [TearDown]
        public async Task TeardownAsync()
        {
            TestContext.Progress.WriteLine($"End Test: {TestContext.CurrentContext.Test.Name} - {TestContext.CurrentContext.Result.Outcome.Status}");

            // Stop tracing and save it to a zip file if the test failed
            if (_tracingStarted && TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
            {
                var tracePath = Path.Combine(TestContext.CurrentContext.WorkDirectory, "playwright-traces", $"{TestContext.CurrentContext.Test.Name}.zip");
                await Context.Tracing.StopAsync(new()
                {
                    Path = tracePath
                });
                TestContext.AddTestAttachment(tracePath);
            }
            else if (_tracingStarted)
            {
                await Context.Tracing.StopAsync(new() { });
            }

            if (ApiRequest != null)
            {
                await ApiRequest.DisposeAsync();
            }
        }

    }
}
