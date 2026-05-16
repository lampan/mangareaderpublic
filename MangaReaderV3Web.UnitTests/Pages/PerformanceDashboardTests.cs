using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.Pages;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Xunit;

namespace MangaReaderV3Web.UnitTests.Pages
{
    public class PerformanceDashboardTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IPerformanceClient> _performanceClientMock;
        private readonly Mock<ISnackbar> _snackbarMock;

        public PerformanceDashboardTests()
        {
            _performanceClientMock = new Mock<IPerformanceClient>();
            _snackbarMock = new Mock<ISnackbar>();

            // Add MudBlazor services
            _ctx.Services.AddMudServices();

            // Register mocks
            _ctx.Services.AddSingleton(_performanceClientMock.Object);
            _ctx.Services.AddSingleton(_snackbarMock.Object);

            // Allow loose JS interop for MudBlazor components
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        }

        [Fact]
        public void Dashboard_ShouldRender_WithMetrics()
        {
            // Arrange
            var metrics = new Dictionary<string, long>
            {
                { "HTTP_Total", 100 },
                { "Database_Query", 50 }
            };

            var stats = new Dictionary<string, OperationStatistics>
            {
                { "HTTP_GetManga", new OperationStatistics { Count = 10, TotalTime = 1000, MinTime = 50, MaxTime = 150, LastExecutionTime = DateTime.UtcNow } },
                { "Database_Select", new OperationStatistics { Count = 5, TotalTime = 200, MinTime = 10, MaxTime = 50, LastExecutionTime = DateTime.UtcNow } }
            };

            _performanceClientMock.Setup(c => c.GetMetricsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(metrics);
            _performanceClientMock.Setup(c => c.GetStatisticsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(stats);
            _performanceClientMock.Setup(c => c.GetTotalOperationsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(15);

            // Act
            // Render PopoverProvider is required for some MudBlazor components
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<PerformanceDashboard>();

            // Assert
            // Wait for loading to finish (progress bar disappears)
            cut.WaitForState(() => !cut.Markup.Contains("mud-progress-linear"));

            // Verify Metrics - Use Assert.Contains instead of ShouldContain
            Assert.Contains("HTTP Endpoint Performance", cut.Markup);
            Assert.Contains("Database Operation Performance", cut.Markup);

            // Verify Total Operations
            Assert.Contains("Total Operations", cut.Markup);

            // Verify Stats Table Content using finding text in table cells if possible, or just markup text
            Assert.Contains("GetManga", cut.Markup); // From HTTP_GetManga
            Assert.Contains("Select", cut.Markup); // From Database_Select
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
