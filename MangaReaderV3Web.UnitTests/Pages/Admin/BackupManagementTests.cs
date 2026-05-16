using Bunit;
using MangaReaderV3Web.Pages.Admin;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;
using MudBlazor;
using MudBlazor.Services;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace MangaReaderV3Web.UnitTests.Pages.Admin
{
    public class BackupManagementTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<HttpMessageHandler> _mockHttpMessageHandler;
        private readonly HttpClient _httpClient;

        public BackupManagementTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockSnackbar = new Mock<ISnackbar>();
            _mockHttpMessageHandler = new Mock<HttpMessageHandler>();

            // Create HttpClient with mock handler
            _httpClient = new HttpClient(_mockHttpMessageHandler.Object)
            {
                BaseAddress = new Uri("http://localhost:5000/")
            };

            // Add MudBlazor services
            _ctx.Services.AddMudServices();

            // Register services
            _ctx.Services.AddSingleton(_httpClient);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
        }

        private IRenderedComponent<BackupManagement> RenderPage()
        {
            _ctx.Render<MudPopoverProvider>();
            return _ctx.Render<BackupManagement>();
        }

        [Fact]
        public void BackupManagement_ShouldRender_PageTitle()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Backup Management", cut.Markup);
        }

        [Fact]
        public void BackupManagement_ShouldRender_CreateBackupSection()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Create Backup", cut.Markup);
            Assert.Contains("Export database to JSON", cut.Markup);
            Assert.Contains("Create & Download Backup", cut.Markup);
        }

        [Fact]
        public void BackupManagement_ShouldRender_RestoreBackupSection()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Restore Backup", cut.Markup);
            Assert.Contains("Import from current format", cut.Markup);
            Assert.Contains("Select Backup File", cut.Markup);
        }

        [Fact]
        public void BackupManagement_ShouldRender_ImportOldBackupSection()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Import Old Backup (Legacy Format)", cut.Markup);
            Assert.Contains("Import from LANraragi/legacy format", cut.Markup);
            Assert.Contains("Select Legacy Backup File", cut.Markup);
        }

        [Fact]
        public void BackupManagement_ShouldRender_AllThreeMudCards()
        {
            // Act
            var cut = RenderPage();

            // Assert - Should have 3 main cards (Create, Restore, Import)
            var cards = cut.FindAll(".mud-card");
            Assert.True(cards.Count >= 3, $"Expected at least 3 MudCards but found {cards.Count}");
        }

        [Fact]
        public void BackupManagement_ShouldRender_CreateBackupButton()
        {
            // Act
            var cut = RenderPage();

            // Assert
            var createButton = cut.FindAll("button").FirstOrDefault(b => b.TextContent.Contains("Create & Download Backup"));
            Assert.NotNull(createButton);
        }

        [Fact]
        public void BackupManagement_ShouldRender_RestoreButton_InitiallyDisabled()
        {
            // Act
            var cut = RenderPage();

            // Assert - Restore button should be disabled when no file is selected
            var restoreButton = cut.FindAll("button").FirstOrDefault(b => b.TextContent.Contains("Restore Backup"));
            Assert.NotNull(restoreButton);
            Assert.True(restoreButton.HasAttribute("disabled"), "Restore Backup button should be disabled when no file is selected");
        }

        [Fact]
        public void BackupManagement_ShouldRender_ImportButton_InitiallyDisabled()
        {
            // Act
            var cut = RenderPage();

            // Assert - Import button should be disabled when no file is selected
            var importButton = cut.FindAll("button").FirstOrDefault(b => b.TextContent.Contains("Import Old Backup"));
            Assert.NotNull(importButton);
            Assert.True(importButton.HasAttribute("disabled"), "Import Old Backup button should be disabled when no file is selected");
        }

        [Fact]
        public void BackupManagement_ShouldHave_ExpectedFormatAlert()
        {
            // Act
            var cut = RenderPage();

            // Assert - Should show the expected format information
            Assert.Contains("Expected format:", cut.Markup);
            Assert.Contains("arcid", cut.Markup);
            Assert.Contains("filename", cut.Markup);
            Assert.Contains("tags", cut.Markup);
        }

        [Fact]
        public async Task CreateBackup_OnClick_ShouldCallApiAsync()
        {
            // Arrange
            var responseContent = new
            {
                success = true,
                message = "Backup created successfully",
                filePath = "/temp/backup.json"
            };
            var jsonContent = JsonSerializer.Serialize(responseContent);

            _mockHttpMessageHandler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(m => m.RequestUri!.ToString().Contains("api/backup/create")),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(new HttpResponseMessage
                {
                    StatusCode = HttpStatusCode.OK,
                    Content = new StringContent(jsonContent, Encoding.UTF8, "application/json")
                });

            var cut = RenderPage();

            // Act
            var createButton = cut.FindAll("button").First(b => b.TextContent.Contains("Create & Download Backup"));
            await cut.InvokeAsync(() => createButton.Click());

            // Assert - Verify API was called
            _mockHttpMessageHandler.Protected().Verify(
                "SendAsync",
                Times.Once(),
                ItExpr.Is<HttpRequestMessage>(m => m.RequestUri!.ToString().Contains("api/backup/create")),
                ItExpr.IsAny<CancellationToken>());
        }

        [Fact]
        public async Task CreateBackup_OnFailure_ShouldShowErrorSnackbarAsync()
        {
            // Arrange
            _mockHttpMessageHandler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(m => m.RequestUri!.ToString().Contains("api/backup/create")),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(new HttpResponseMessage
                {
                    StatusCode = HttpStatusCode.InternalServerError,
                    Content = new StringContent("Server error")
                });

            var cut = RenderPage();

            // Act
            var createButton = cut.FindAll("button").First(b => b.TextContent.Contains("Create & Download Backup"));
            await cut.InvokeAsync(() => createButton.Click());

            // Assert - Snackbar should be called with error
            _mockSnackbar.Verify(s => s.Add(
                It.Is<string>(msg => msg.Contains("Failed to queue backup")),
                Severity.Error,
                It.IsAny<Action<SnackbarOptions>?>(),
                It.IsAny<string?>()),
                Times.Once);
        }

        [Fact]
        public void BackupManagement_ShouldRender_Icons()
        {
            // Act
            var cut = RenderPage();

            // Assert - Check for MudIcon elements (they render as svg)
            var icons = cut.FindAll("svg");
            Assert.True(icons.Count >= 3, "Should have at least 3 icons (CloudDownload, CloudUpload, History)");
        }

        [Fact]
        public void BackupManagement_ResultsSection_NotVisibleInitially()
        {
            // Act
            var cut = RenderPage();

            // Assert - Results section should not be visible when _lastResult is null
            Assert.DoesNotContain("Last Operation Result", cut.Markup);
        }

        public async ValueTask DisposeAsync()
        {
            _httpClient.Dispose();
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
