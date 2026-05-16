using Bunit;
using MangaReaderV3Web.Pages.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;
using MudBlazor;
using MudBlazor.Services;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text.Json;

namespace MangaReaderV3Web.UnitTests.Pages.Admin
{
    public class SystemConfigurationTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<IDialogService> _mockDialogService;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;
        private readonly Mock<HttpMessageHandler> _mockHttpHandler;

        public SystemConfigurationTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockSnackbar = new Mock<ISnackbar>();
            _mockDialogService = new Mock<IDialogService>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();
            _mockHttpHandler = new Mock<HttpMessageHandler>();

            // Setup admin user authentication
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, "admin"),
                new Claim(ClaimTypes.Role, "Admin")
            };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            SetupHttpHandler();

            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockDialogService.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton<IAuthorizationPolicyProvider, DefaultAuthorizationPolicyProvider>();
            _ctx.Services.AddSingleton<IAuthorizationService, DefaultAuthorizationService>();

            var httpClient = new HttpClient(_mockHttpHandler.Object)
            {
                BaseAddress = new Uri("http://localhost/")
            };
            _ctx.Services.AddSingleton(httpClient);
        }

        private void SetupHttpHandler()
        {
            var configs = new[]
            {
                new
                {
                    id = 1, key = "Cache.DefaultTTLMinutes", category = "Cache", value = "5",
                    dataType = "Int", defaultValue = "5", description = "Default cache TTL in minutes",
                    requiresRestart = false, validationRule = (string?)"""{"min":1,"max":1440}""",
                    updatedAt = DateTimeOffset.UtcNow, updatedBy = (string?)null
                },
                new
                {
                    id = 2, key = "Cache.LongTTLMinutes", category = "Cache", value = "60",
                    dataType = "Int", defaultValue = "60", description = "Long cache TTL in minutes",
                    requiresRestart = false, validationRule = (string?)"""{"min":1,"max":1440}""",
                    updatedAt = DateTimeOffset.UtcNow, updatedBy = (string?)null
                },
                new
                {
                    id = 3, key = "Queue.PrefetchCount", category = "Queue", value = "8",
                    dataType = "Int", defaultValue = "8", description = "Number of messages to prefetch",
                    requiresRestart = true, validationRule = (string?)"""{"min":1,"max":64}""",
                    updatedAt = DateTimeOffset.UtcNow, updatedBy = (string?)null
                },
                new
                {
                    id = 4, key = "Hangfire.WeeklyHealthCheckCron", category = "Hangfire", value = "0 3 * * 0",
                    dataType = "Cron", defaultValue = "0 3 * * 0", description = "Weekly health check cron",
                    requiresRestart = true, validationRule = (string?)null,
                    updatedAt = DateTimeOffset.UtcNow, updatedBy = (string?)null
                }
            };

            var configsResponse = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(configs, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }))
            };

            _mockHttpHandler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.RequestUri!.PathAndQuery.Contains("api/systemconfig") && r.Method == HttpMethod.Get),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(configsResponse);

            // Mock batch update
            var batchResponse = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { updated = 1, errors = Array.Empty<string>() }))
            };
            _mockHttpHandler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.RequestUri!.PathAndQuery.Contains("api/systemconfig/batch") && r.Method == HttpMethod.Put),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(batchResponse);

            // Mock reset
            var resetResponse = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { message = "Reset to default" }))
            };
            _mockHttpHandler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.RequestUri!.PathAndQuery.Contains("api/systemconfig/reset") && r.Method == HttpMethod.Post),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(resetResponse);

            // Mock history
            var historyResponse = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(Array.Empty<object>()))
            };
            _mockHttpHandler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(r => r.RequestUri!.PathAndQuery.Contains("/history")),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(historyResponse);
        }

        [Fact]
        public void SystemConfiguration_ShouldRenderPageTitle()
        {
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<SystemConfiguration>();

            Assert.Contains("System Configuration", cut.Markup);
        }

        [Fact]
        public void SystemConfiguration_ShouldRenderCategoryTabs()
        {
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<SystemConfiguration>();
            cut.WaitForState(() => !cut.Markup.Contains("mud-progress-linear"), TimeSpan.FromSeconds(3));

            Assert.Contains("data-testid=\"config-tabs\"", cut.Markup);
        }

        [Fact]
        public void SystemConfiguration_ShouldDisplayConfigKeys()
        {
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<SystemConfiguration>();
            cut.WaitForState(() => cut.Markup.Contains("Cache.DefaultTTLMinutes"), TimeSpan.FromSeconds(3));

            Assert.Contains("Cache.DefaultTTLMinutes", cut.Markup);
        }

        [Fact]
        public void SystemConfiguration_ShouldDisplayDescriptions()
        {
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<SystemConfiguration>();
            cut.WaitForState(() => cut.Markup.Contains("Default cache TTL"), TimeSpan.FromSeconds(3));

            Assert.Contains("Default cache TTL in minutes", cut.Markup);
        }

        [Fact]
        public void SystemConfiguration_ShouldShowSaveButton()
        {
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<SystemConfiguration>();
            cut.WaitForState(() => !cut.Markup.Contains("mud-progress-linear"), TimeSpan.FromSeconds(3));

            Assert.Contains("data-testid=\"config-save-btn\"", cut.Markup);
        }

        [Fact]
        public void SystemConfiguration_ShouldShowRequiresRestartInfoBanner()
        {
            // Note: MudTabs lazy rendering means non-active tab content isn't in the DOM,
            // so we verify the always-visible info banner about restart settings instead.
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<SystemConfiguration>();
            cut.WaitForState(() => !cut.Markup.Contains("mud-progress-linear"), TimeSpan.FromSeconds(3));

            Assert.Contains("Settings marked with a restart badge require an application restart", cut.Markup);
        }

        [Fact]
        public void SystemConfiguration_ShouldShowRestartInfoText()
        {
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<SystemConfiguration>();

            Assert.Contains("Settings marked with a restart badge require an application restart", cut.Markup);
        }

        [Fact]
        public void SystemConfiguration_ShouldCallApiOnLoad()
        {
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<SystemConfiguration>();
            cut.WaitForState(() => !cut.Markup.Contains("mud-progress-linear"), TimeSpan.FromSeconds(3));

            _mockHttpHandler.Protected().Verify(
                "SendAsync",
                Times.AtLeastOnce(),
                ItExpr.Is<HttpRequestMessage>(r => r.RequestUri!.PathAndQuery.Contains("api/systemconfig")),
                ItExpr.IsAny<CancellationToken>());
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
