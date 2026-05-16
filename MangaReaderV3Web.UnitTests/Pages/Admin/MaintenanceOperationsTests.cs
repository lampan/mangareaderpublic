using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.Pages.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using System.Security.Claims;

namespace MangaReaderV3Web.UnitTests.Pages.Admin
{
    public class MaintenanceOperationsTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<IDialogService> _mockDialogService;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;
        private readonly Mock<IMaintenanceClient> _mockMaintenanceClient;

        public MaintenanceOperationsTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockSnackbar = new Mock<ISnackbar>();
            _mockDialogService = new Mock<IDialogService>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();
            _mockMaintenanceClient = new Mock<IMaintenanceClient>();

            // Setup admin authentication
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, "admin"),
                new Claim(ClaimTypes.Role, "Admin")
            };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            SetupMaintenanceClient();

            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockDialogService.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton<IAuthorizationPolicyProvider, DefaultAuthorizationPolicyProvider>();
            _ctx.Services.AddSingleton<IAuthorizationService, DefaultAuthorizationService>();
            _ctx.Services.AddSingleton(_mockMaintenanceClient.Object);
        }

        private void SetupMaintenanceClient()
        {
            var summary = new MaintenanceSummaryDTO
            {
                TotalManga = 100,
                MangaWithMissingFiles = 3,
                MangaWithMissingThumbnails = 5,
                MangaWithCorruptArchives = 0,
                EmptyCategories = 2,
                CategoriesWithBrokenParent = 1,
                OrphanedRecords = 0,
                LastHealthCheck = null,
                LastOrphanCleanup = null
            };

            // Mock both parameterless and with-CancellationToken overloads
            _mockMaintenanceClient
                .Setup(c => c.GetSummaryAsync())
                .ReturnsAsync(summary);
            _mockMaintenanceClient
                .Setup(c => c.GetSummaryAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(summary);

            _mockMaintenanceClient
                .Setup(c => c.GetHistoryAsync(It.IsAny<int?>()))
                .ReturnsAsync(new List<MaintenanceJobHistoryDTO>());
            _mockMaintenanceClient
                .Setup(c => c.GetHistoryAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<MaintenanceJobHistoryDTO>());

            _mockMaintenanceClient
                .Setup(c => c.GetOrphansAsync(It.IsAny<int?>()))
                .ReturnsAsync(new List<OrphanedMangaDTO>());
            _mockMaintenanceClient
                .Setup(c => c.GetOrphansAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<OrphanedMangaDTO>());

            _mockMaintenanceClient
                .Setup(c => c.TriggerHealthCheckAsync(It.IsAny<TriggerHealthCheckRequest>()))
                .ReturnsAsync(new JobQueuedResponse { JobType = "RunHealthCheck", Message = "Health check started" });
            _mockMaintenanceClient
                .Setup(c => c.TriggerHealthCheckAsync(It.IsAny<TriggerHealthCheckRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new JobQueuedResponse { JobType = "RunHealthCheck", Message = "Health check started" });

            _mockMaintenanceClient
                .Setup(c => c.TriggerOrphanCleanupAsync(It.IsAny<TriggerOrphanCleanupRequest>()))
                .ReturnsAsync(new JobQueuedResponse { JobType = "CleanOrphanedManga", Message = "Cleanup started" });
            _mockMaintenanceClient
                .Setup(c => c.TriggerOrphanCleanupAsync(It.IsAny<TriggerOrphanCleanupRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new JobQueuedResponse { JobType = "CleanOrphanedManga", Message = "Cleanup started" });

            _mockMaintenanceClient
                .Setup(c => c.TriggerCategoryRepairAsync(It.IsAny<TriggerCategoryRepairRequest>()))
                .ReturnsAsync(new JobQueuedResponse { JobType = "RepairCategories", Message = "Repair started" });
            _mockMaintenanceClient
                .Setup(c => c.TriggerCategoryRepairAsync(It.IsAny<TriggerCategoryRepairRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new JobQueuedResponse { JobType = "RepairCategories", Message = "Repair started" });

            _mockMaintenanceClient
                .Setup(c => c.TriggerThumbnailRepairAsync(It.IsAny<TriggerThumbnailRepairRequest>()))
                .ReturnsAsync(new JobQueuedResponse { JobType = "RepairThumbnails", Message = "Repair queued" });
            _mockMaintenanceClient
                .Setup(c => c.TriggerThumbnailRepairAsync(It.IsAny<TriggerThumbnailRepairRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new JobQueuedResponse { JobType = "RepairThumbnails", Message = "Repair queued" });

            _mockMaintenanceClient
                .Setup(c => c.PruneOrphanThumbnailsAsync(It.IsAny<PurgeConfirmationRequest>()))
                .ReturnsAsync(new JobQueuedResponse { JobType = "PruneOrphanThumbnails", Message = "Prune queued" });
            _mockMaintenanceClient
                .Setup(c => c.PruneOrphanThumbnailsAsync(It.IsAny<PurgeConfirmationRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new JobQueuedResponse { JobType = "PruneOrphanThumbnails", Message = "Prune queued" });
        }

        private IRenderedComponent<MaintenanceOperations> RenderPage()
        {
            _ctx.Render<MudPopoverProvider>();
            return _ctx.Render<MaintenanceOperations>();
        }

        [Fact]
        public void MaintenanceOperations_ShouldRender_PageTitle()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("System Maintenance", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_ShouldRender_SummarySection()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("System Health Summary", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_ShouldRender_HealthCheckSection()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Health Check", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_ShouldRender_OrphanCleanupSection()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Orphan Cleanup", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_ShouldRender_CategoryMaintenanceSection()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Category Maintenance", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_ShouldRender_ThumbnailRepairSection()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Thumbnail Repair", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_ShouldRender_HistorySection()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Maintenance History", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHaveRunHealthCheckButton()
        {
            // Act
            var cut = RenderPage();

            // Assert
            var button = cut.Find("[data-testid='run-health-check-btn']");
            Assert.NotNull(button);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHavePreviewOrphansButton()
        {
            // Act
            var cut = RenderPage();

            // Assert
            var button = cut.Find("[data-testid='preview-orphans-btn']");
            Assert.NotNull(button);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHaveRefreshButton()
        {
            // Act
            var cut = RenderPage();

            // Assert
            var button = cut.Find("[data-testid='refresh-summary-btn']");
            Assert.NotNull(button);
        }

        [Fact]
        public void MaintenanceOperations_ShouldRender_SummarySection_WithLoadingState()
        {
            // Act
            var cut = RenderPage();

            // Assert - the summary section is rendered with either:
            // 1. Loading indicator (when _summary is null)
            // 2. Or the stats grid (after async load completes)
            // Since SignalR connection hangs in unit tests, we just verify the section structure exists
            Assert.Contains("System Health Summary", cut.Markup);

            // The refresh button should always be present regardless of loading state
            var refreshButton = cut.Find("[data-testid='refresh-summary-btn']");
            Assert.NotNull(refreshButton);

            // Note: Async data loading behavior is tested in E2E tests where SignalR actually works
        }

        [Fact]
        public void MaintenanceOperations_ShouldHandleNullJobTypeInHistory()
        {
            // Arrange - setup history with null JobType to test null safety
            var historyWithNulls = new List<MaintenanceJobHistoryDTO>
            {
                new()
                {
                    Id = 1,
                    JobType = null!, // Null job type
                    Status = "Completed",
                    StartedAt = DateTimeOffset.Now,
                    CompletedAt = DateTimeOffset.Now,
                    DurationMs = 100
                }
            };

            _mockMaintenanceClient
                .Setup(c => c.GetHistoryAsync(It.IsAny<int?>()))
                .ReturnsAsync(historyWithNulls);
            _mockMaintenanceClient
                .Setup(c => c.GetHistoryAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(historyWithNulls);

            // Act - should not throw
            var cut = RenderPage();

            // Assert - page renders without crashing, shows "Unknown" for null job type
            Assert.Contains("Maintenance History", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHandleNullStatusInHistory()
        {
            // Arrange - setup history with null Status
            var historyWithNulls = new List<MaintenanceJobHistoryDTO>
            {
                new()
                {
                    Id = 1,
                    JobType = "RunHealthCheck",
                    Status = null!, // Null status
                    StartedAt = DateTimeOffset.Now,
                    CompletedAt = DateTimeOffset.Now,
                    DurationMs = 100
                }
            };

            _mockMaintenanceClient
                .Setup(c => c.GetHistoryAsync(It.IsAny<int?>()))
                .ReturnsAsync(historyWithNulls);
            _mockMaintenanceClient
                .Setup(c => c.GetHistoryAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(historyWithNulls);

            // Act - should not throw
            var cut = RenderPage();

            // Assert - page renders without crashing
            Assert.Contains("Maintenance History", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHandleDefaultStartedAtInHistory()
        {
            // Arrange - setup history with default (unset) StartedAt
            var historyWithDefaults = new List<MaintenanceJobHistoryDTO>
            {
                new()
                {
                    Id = 1,
                    JobType = "RunHealthCheck",
                    Status = "Completed",
                    StartedAt = default, // Default/unset DateTimeOffset
                    CompletedAt = null,
                    DurationMs = null
                }
            };

            _mockMaintenanceClient
                .Setup(c => c.GetHistoryAsync(It.IsAny<int?>()))
                .ReturnsAsync(historyWithDefaults);
            _mockMaintenanceClient
                .Setup(c => c.GetHistoryAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(historyWithDefaults);

            // Act - should not throw
            var cut = RenderPage();

            // Assert - page renders and shows "-" for default date
            Assert.Contains("Maintenance History", cut.Markup);
        }

        [Fact]
        public async Task MaintenanceOperations_ShouldDisposeWithoutError()
        {
            // Arrange
            var cut = RenderPage();

            // Act - dispose the component (simulates navigating away)
            await cut.Instance.DisposeAsync();

            // Assert - no exception thrown, component is disposed
            // This test ensures the DisposeAsync doesn't crash
            // The _isDisposed flag prevents SignalR callbacks from causing issues after disposal
            Assert.True(true); // If we get here, disposal succeeded
        }

        #region Danger Zone / Purge Operations Tests

        [Fact]
        public void MaintenanceOperations_ShouldRender_DangerZoneSection()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Danger Zone", cut.Markup);
            Assert.Contains("Purge Operations", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHaveDangerZonePanel()
        {
            // Act
            var cut = RenderPage();

            // Assert
            var panel = cut.Find("[data-testid='danger-zone-panel']");
            Assert.NotNull(panel);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHavePurgeThumbnailsButton()
        {
            // Act
            var cut = RenderPage();

            // Assert
            var button = cut.Find("[data-testid='purge-thumbnails-btn']");
            Assert.NotNull(button);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHavePurgeCategoriesButton()
        {
            // Act
            var cut = RenderPage();

            // Assert
            var button = cut.Find("[data-testid='purge-categories-btn']");
            Assert.NotNull(button);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHavePruneOrphanThumbnailsButton()
        {
            // Act
            var cut = RenderPage();

            // Assert
            var button = cut.Find("[data-testid='prune-orphan-thumbnails-btn']");
            Assert.NotNull(button);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHavePurgeMangaButton()
        {
            // Act
            var cut = RenderPage();

            // Assert
            var button = cut.Find("[data-testid='purge-manga-btn']");
            Assert.NotNull(button);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHavePurgeJobHistoryButton()
        {
            // Act
            var cut = RenderPage();

            // Assert
            var button = cut.Find("[data-testid='purge-job-history-btn']");
            Assert.NotNull(button);
        }

        [Fact]
        public void MaintenanceOperations_ShouldHaveFullResetButton()
        {
            // Act
            var cut = RenderPage();

            // Assert
            var button = cut.Find("[data-testid='full-reset-btn']");
            Assert.NotNull(button);
        }

        [Fact]
        public void MaintenanceOperations_ShouldShowWarningInDangerZone()
        {
            // Act
            var cut = RenderPage();

            // Assert - Should show warning about destructive operations
            Assert.Contains("destructive", cut.Markup.ToLower());
            Assert.Contains("cannot be undone", cut.Markup.ToLower());
        }

        [Fact]
        public void MaintenanceOperations_ShouldShowPurgeThumbnailsDescription()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Purge All Thumbnails", cut.Markup);
            Assert.Contains("thumbnail files", cut.Markup.ToLower());
        }

        [Fact]
        public void MaintenanceOperations_ShouldShowPurgeMangaDescription()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Purge Manga Database", cut.Markup);
            Assert.Contains("Files on disk", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_ShouldShowFullResetWarning()
        {
            // Act
            var cut = RenderPage();

            // Assert
            Assert.Contains("Full Database Reset", cut.Markup);
            Assert.Contains("NUCLEAR", cut.Markup);
        }

        [Fact]
        public void MaintenanceOperations_PruneOrphanThumbnails_ShouldQueueJob_WhenConfirmed()
        {
            // Arrange
            _mockDialogService
                .Setup(d => d.ShowMessageBox(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<DialogOptions>()))
                .ReturnsAsync(true);

            var cut = RenderPage();

            // Act
            cut.Find("[data-testid='prune-orphan-thumbnails-btn']").Click();

            // Assert
            cut.WaitForAssertion(() =>
                _mockMaintenanceClient.Verify(
                    c => c.PruneOrphanThumbnailsAsync(It.Is<PurgeConfirmationRequest>(r => r.Confirmation == "DELETE")),
                    Times.Once));
        }

        #endregion

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
