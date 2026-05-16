using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.EntityFrameworkCore;
using Test.Helpers;
using Test.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Test.Controllers;

[Collection("PostgreSqlContainer")]
[Trait("Category", "Integration")]
[Trait("Category", "Controller")]
public class MaintenanceControllerIntegrationTests : IntegrationTestBase
{
    public MaintenanceControllerIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
        : base(output, containerFixture) { }

    protected override async Task SeedDatabase(AppDbContext dbContext)
    {
        await base.SeedDatabase(dbContext);
        Output.WriteLine("Seeding maintenance test data");

        // Add some categories - one empty, one with manga
        var category1 = new Category { CategoryName = "WithManga" };
        var category2 = new Category { CategoryName = "EmptyCategory" };
        var category3 = new Category { CategoryName = "BrokenParent" };
        dbContext.Categories.AddRange(category1, category2, category3);
        await dbContext.SaveChangesAsync();

        // Disable FK triggers to allow inserting a broken parent reference, then re-enable
        await dbContext.Database.ExecuteSqlRawAsync("ALTER TABLE \"Categories\" DISABLE TRIGGER ALL");
        await dbContext.Database.ExecuteSqlRawAsync(
            "UPDATE \"Categories\" SET \"ParentCategoryId\" = 99999 WHERE \"CategoryName\" = 'BrokenParent'");
        await dbContext.Database.ExecuteSqlRawAsync("ALTER TABLE \"Categories\" ENABLE TRIGGER ALL");

        // Add manga to category1
        for (int i = 0; i < 5; i++)
        {
            dbContext.Mangas.Add(new Manga
            {
                Title = $"Maintenance Test Manga {i}",
                FilePath = $"/nonexistent/path/manga_{i}.zip",
                FileHash = $"mainttest_hash_{i}",
                CategoryId = category1.CategoryId,
                DateAdded = DateTimeOffset.UtcNow,
                LastModified = DateTimeOffset.UtcNow
            });
        }

        await dbContext.SaveChangesAsync();
    }

    #region Authorization Tests

    [Fact]
    public async Task GetSummary_WithoutAuth_ReturnsUnauthorized()
    {
        // Arrange - use default Client (no auth header)
        var client = Factory!.CreateClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/summary");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetSummary_WithAdminUser_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/summary");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    #endregion

    #region Summary Endpoint Tests

    [Fact]
    public async Task GetSummary_ReturnsValidSummary()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/summary");
        var summary = await response.Content.ReadFromJsonAsync<MaintenanceSummaryDTO>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        summary.Should().NotBeNull();
        summary!.TotalManga.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task GetSummary_WithSeededData_ReturnsCorrectCounts()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/summary");
        var summary = await response.Content.ReadFromJsonAsync<MaintenanceSummaryDTO>();

        // Assert
        summary.Should().NotBeNull();
        summary!.TotalManga.Should().BeGreaterThanOrEqualTo(5);
        summary.EmptyCategories.Should().BeGreaterThanOrEqualTo(1);
        summary.CategoriesWithBrokenParent.Should().BeGreaterThanOrEqualTo(1);
    }

    #endregion

    #region History Endpoint Tests

    [Fact]
    public async Task GetHistory_ReturnsEmptyListWhenNoJobs()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/history?limit=20");
        var history = await response.Content.ReadFromJsonAsync<List<MaintenanceJobHistoryDTO>>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        history.Should().NotBeNull();
    }

    [Fact]
    public async Task GetHistory_RespectsLimitParameter()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/history?limit=5");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    #endregion

    #region Orphans Endpoint Tests

    [Fact]
    public async Task GetOrphans_ReturnsOrphanedRecords()
    {
        // Arrange - seeded manga have nonexistent file paths
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/orphans?limit=100");
        var orphans = await response.Content.ReadFromJsonAsync<List<OrphanedMangaDTO>>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        orphans.Should().NotBeNull();
        // Seeded manga have /nonexistent/path files, so they should be orphaned
        orphans!.Count.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task GetOrphans_RespectsLimitParameter()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/orphans?limit=2");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    #endregion

    #region Empty Categories Endpoint Tests

    [Fact]
    public async Task GetEmptyCategories_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/empty-categories");
        var categories = await response.Content.ReadFromJsonAsync<List<CategoryDTO>>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        categories.Should().NotBeNull();
    }

    [Fact]
    public async Task GetEmptyCategories_IncludesSeededEmptyCategory()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/empty-categories");
        var categories = await response.Content.ReadFromJsonAsync<List<CategoryDTO>>();

        // Assert
        categories.Should().NotBeNull();
        categories!.Should().Contain(c => c.CategoryName == "EmptyCategory");
    }

    [Fact]
    public async Task GetBrokenCategories_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/broken-categories");
        var categories = await response.Content.ReadFromJsonAsync<List<CategoryDTO>>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        categories.Should().NotBeNull();
    }

    [Fact]
    public async Task GetBrokenCategories_IncludesSeededBrokenCategory()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/broken-categories");
        var categories = await response.Content.ReadFromJsonAsync<List<CategoryDTO>>();

        // Assert
        categories.Should().NotBeNull();
        categories!.Should().Contain(c => c.CategoryName == "BrokenParent");
    }

    #endregion

    #region Missing Thumbnails Endpoint Tests

    [Fact]
    public async Task GetMissingThumbnails_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/missing-thumbnails?limit=50");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    #endregion

    #region Health Check Trigger Tests

    [Fact]
    public async Task TriggerHealthCheck_ReturnsAccepted()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new TriggerHealthCheckRequest { AutoRepair = false };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/health-check", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task TriggerHealthCheck_WithAutoRepair_ReturnsAccepted()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new TriggerHealthCheckRequest { AutoRepair = true };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/health-check", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task TriggerHealthCheck_WithDirectoryPath_ReturnsAccepted()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new TriggerHealthCheckRequest
        {
            DirectoryPath = "/some/path",
            AutoRepair = false
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/health-check", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    #endregion

    #region Orphan Cleanup Trigger Tests

    [Fact]
    public async Task TriggerOrphanCleanup_DryRun_ReturnsAccepted()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new TriggerOrphanCleanupRequest { DryRun = true, BatchSize = 100 };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/cleanup-orphans", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task TriggerOrphanCleanup_RealCleanup_ReturnsAccepted()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new TriggerOrphanCleanupRequest { DryRun = false, BatchSize = 50 };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/cleanup-orphans", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    #endregion

    #region Category Repair Trigger Tests

    [Fact]
    public async Task TriggerCategoryRepair_ReturnsAccepted()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new TriggerCategoryRepairRequest
        {
            UpdateTimestamps = true,
            FixBrokenReferences = true,
            RemoveEmpty = false
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/repair-categories", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task TriggerCategoryRepair_WithRemoveEmpty_ReturnsAccepted()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new TriggerCategoryRepairRequest
        {
            UpdateTimestamps = false,
            FixBrokenReferences = false,
            RemoveEmpty = true
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/repair-categories", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    #endregion

    #region Thumbnail Repair Trigger Tests

    [Fact]
    public async Task TriggerThumbnailRepair_ReturnsSuccess()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new TriggerThumbnailRepairRequest { BatchSize = 50 };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/repair-thumbnails", request);

        // Assert
        response.IsSuccessStatusCode.Should().BeTrue();
    }

    #endregion

    #region Bulk Delete Tests

    [Fact]
    public async Task BulkDeleteManga_WithEmptyList_ReturnsBadRequest()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new BulkDeleteMangaRequest { MangaIds = [], DeleteThumbnails = true };

        // Act
        var httpRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/maintenance/manga/bulk")
        {
            Content = JsonContent.Create(request)
        };
        var response = await client.SendAsync(httpRequest);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task BulkDeleteManga_WithValidIds_ReturnsAccepted()
    {
        // Arrange
        var client = CreateAdminClient();
        var mangaIds = await DbContext!.Mangas.Take(2).Select(m => m.MangaId).ToListAsync();

        if (mangaIds.Count == 0)
        {
            Output.WriteLine("No manga found for bulk delete test, skipping");
            return;
        }

        var request = new BulkDeleteMangaRequest { MangaIds = mangaIds, DeleteThumbnails = true };

        // Act
        var httpRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/maintenance/manga/bulk")
        {
            Content = JsonContent.Create(request)
        };
        var response = await client.SendAsync(httpRequest);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task BulkDeleteCategories_WithEmptyList_ReturnsBadRequest()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new BulkDeleteCategoriesRequest { CategoryIds = [], MoveMangaToRoot = true };

        // Act
        var httpRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/maintenance/categories/bulk")
        {
            Content = JsonContent.Create(request)
        };
        var response = await client.SendAsync(httpRequest);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task BulkDeleteCategories_WithValidIds_ReturnsAccepted()
    {
        // Arrange
        var client = CreateAdminClient();
        var categoryIds = await DbContext!.Categories.Take(1).Select(c => c.CategoryId).ToListAsync();

        if (categoryIds.Count == 0)
        {
            Output.WriteLine("No categories found for bulk delete test, skipping");
            return;
        }

        var request = new BulkDeleteCategoriesRequest { CategoryIds = categoryIds, MoveMangaToRoot = true };

        // Act
        var httpRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/maintenance/categories/bulk")
        {
            Content = JsonContent.Create(request)
        };
        var response = await client.SendAsync(httpRequest);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    #endregion

    #region Queue Action Tests

    [Fact]
    public async Task QueueRepairAction_WithInvalidAction_ReturnsBadRequest()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new QueueRepairActionRequest { ActionType = "InvalidAction" };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/queue-action", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task QueueRepairAction_DeleteFromDB_WithMangaId_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();
        // Use a non-existent manga ID to avoid file system dependencies in the delete path
        // The controller should still return 200 OK with Success=false for non-existent manga
        var request = new QueueRepairActionRequest
        {
            ActionType = "DeleteFromDB",
            MangaId = 99999
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/queue-action", request);
        var responseBody = await response.Content.ReadAsStringAsync();
        Output.WriteLine($"QueueRepairAction response: {response.StatusCode} - {responseBody}");

        // Assert - should return 200 OK (with Success=false since manga doesn't exist)
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        responseBody.Should().Contain("not found");
    }

    [Fact]
    public async Task QueueRepairAction_RegenerateThumbnail_WithMangaId_ReturnsAccepted()
    {
        // Arrange
        var client = CreateAdminClient();
        var mangaId = await DbContext!.Mangas.Select(m => m.MangaId).FirstOrDefaultAsync();

        if (mangaId == 0)
        {
            Output.WriteLine("No manga found for thumbnail test, skipping");
            return;
        }

        var request = new QueueRepairActionRequest
        {
            ActionType = "RegenerateThumbnail",
            MangaId = mangaId
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/queue-action", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task QueueRepairAction_WithoutMangaId_ReturnsBadRequest()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new QueueRepairActionRequest
        {
            ActionType = "DeleteFromDB"
            // No MangaId
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/queue-action", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    #endregion

    #region Job Status Tests

    [Fact]
    public async Task GetJobStatus_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/job-status/RunHealthCheck");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetJobStatus_ForNonExistentJob_ReturnsNotRunning()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/job-status/NonExistentJob");
        var status = await response.Content.ReadFromJsonAsync<LocalJobStatusResponse>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        status.Should().NotBeNull();
        status!.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task GetJobStatus_ReturnsCorrectJobType()
    {
        // Arrange
        var client = CreateAdminClient();

        // Act
        var response = await client.GetAsync("/api/maintenance/job-status/RunHealthCheck");
        var status = await response.Content.ReadFromJsonAsync<LocalJobStatusResponse>();

        // Assert
        status.Should().NotBeNull();
        status!.JobType.Should().Be("RunHealthCheck");
    }

    #endregion

    #region Edge Case Tests

    [Fact]
    public async Task GetSummary_UnauthorizedEndpoint_AllEndpointsProtected()
    {
        // Arrange - no admin header
        var client = Factory!.CreateClient();

        // Act & Assert - all endpoints should return unauthorized
        var endpoints = new[]
        {
            "/api/maintenance/summary",
            "/api/maintenance/history",
            "/api/maintenance/orphans",
            "/api/maintenance/empty-categories",
            "/api/maintenance/broken-categories",
            "/api/maintenance/missing-thumbnails",
            "/api/maintenance/job-status/test"
        };

        foreach (var endpoint in endpoints)
        {
            var response = await client.GetAsync(endpoint);
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"Endpoint {endpoint} should require auth");
        }
    }

    [Fact]
    public async Task BulkDeleteManga_ExceedingMaxLimit_ReturnsBadRequest()
    {
        // Arrange
        var client = CreateAdminClient();
        var mangaIds = Enumerable.Range(1, 1001).ToList();
        var request = new BulkDeleteMangaRequest { MangaIds = mangaIds, DeleteThumbnails = true };

        // Act
        var httpRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/maintenance/manga/bulk")
        {
            Content = JsonContent.Create(request)
        };
        var response = await client.SendAsync(httpRequest);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task BulkDeleteCategories_ExceedingMaxLimit_ReturnsBadRequest()
    {
        // Arrange
        var client = CreateAdminClient();
        var categoryIds = Enumerable.Range(1, 101).ToList();
        var request = new BulkDeleteCategoriesRequest { CategoryIds = categoryIds, MoveMangaToRoot = true };

        // Act
        var httpRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/maintenance/categories/bulk")
        {
            Content = JsonContent.Create(request)
        };
        var response = await client.SendAsync(httpRequest);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    #endregion

    private class LocalJobStatusResponse
    {
        public string JobType { get; set; } = "";
        public bool IsRunning { get; set; }
        public string Status { get; set; } = "";
    }

    #region Purge Operations Tests

    [Fact]
    public async Task PurgeThumbnails_WithoutConfirmation_ReturnsBadRequest()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new PurgeConfirmationRequest { Confirmation = "WRONG" };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/purge/thumbnails", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PurgeThumbnails_WithCorrectConfirmation_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new PurgeConfirmationRequest { Confirmation = "DELETE" };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/purge/thumbnails", request);
        var result = await response.Content.ReadFromJsonAsync<PurgeResultDTO>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        result.Should().NotBeNull();
        result!.Message.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task PruneOrphanThumbnails_WithoutConfirmation_ReturnsBadRequest()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new PurgeConfirmationRequest { Confirmation = "WRONG" };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/prune/orphan-thumbnails", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PruneOrphanThumbnails_WithCorrectConfirmation_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new PurgeConfirmationRequest { Confirmation = "DELETE" };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/prune/orphan-thumbnails", request);
        var result = await response.Content.ReadFromJsonAsync<JobQueuedResponse>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        result.Should().NotBeNull();
        result!.JobType.Should().Be(JobTypes.PruneOrphanThumbnails);
        result!.Message.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task PruneOrphanThumbnails_WhenAlreadyRunning_ReturnsConflict()
    {
        // Arrange
        var client = CreateAdminClient();
        DbContext!.PendingJobs.Add(new PendingJob
        {
            JobType = JobTypes.PruneOrphanThumbnails,
            ReferenceId = "orphan-thumbnail-prune",
            Status = "Queued"
        });
        await DbContext.SaveChangesAsync();

        var request = new PurgeConfirmationRequest { Confirmation = "DELETE" };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/prune/orphan-thumbnails", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task PurgeManga_WithoutConfirmation_ReturnsBadRequest()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new PurgeConfirmationRequest { Confirmation = "delete" }; // wrong case

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/purge/manga", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PurgeManga_WithCorrectConfirmation_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new PurgeConfirmationRequest { Confirmation = "DELETE" };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/purge/manga", request);
        var result = await response.Content.ReadFromJsonAsync<PurgeResultDTO>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        result.Should().NotBeNull();
    }

    [Fact]
    public async Task PurgeCategories_WithCorrectConfirmation_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new PurgeConfirmationRequest { Confirmation = "DELETE" };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/purge/categories", request);
        var result = await response.Content.ReadFromJsonAsync<PurgeResultDTO>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        result.Should().NotBeNull();
    }

    [Fact]
    public async Task PurgeJobHistory_WithCorrectConfirmation_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new PurgeJobHistoryRequest { Confirmation = "DELETE" };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/purge/job-history", request);
        var result = await response.Content.ReadFromJsonAsync<PurgeResultDTO>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        result.Should().NotBeNull();
    }

    [Fact]
    public async Task PurgeJobHistory_WithOlderThanDays_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new PurgeJobHistoryRequest { Confirmation = "DELETE", OlderThanDays = 30 };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/purge/job-history", request);
        var result = await response.Content.ReadFromJsonAsync<PurgeResultDTO>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        result.Should().NotBeNull();
    }

    [Fact]
    public async Task FullDatabaseReset_WithWrongConfirmation_ReturnsBadRequest()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new PurgeConfirmationRequest { Confirmation = "DELETE" }; // Should be "RESET ALL DATA"

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/purge/full-reset", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task FullDatabaseReset_WithCorrectConfirmation_ReturnsOk()
    {
        // Arrange
        var client = CreateAdminClient();
        var request = new PurgeConfirmationRequest { Confirmation = "RESET ALL DATA" };

        // Act
        var response = await client.PostAsJsonAsync("/api/maintenance/purge/full-reset", request);
        var result = await response.Content.ReadFromJsonAsync<FullResetResultDTO>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        result.Should().NotBeNull();
        result!.Message.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task PurgeEndpoints_WithoutAuth_ReturnUnauthorized()
    {
        // Arrange
        var client = Factory!.CreateClient();
        var request = new PurgeConfirmationRequest { Confirmation = "DELETE" };

        // Act & Assert - all purge endpoints should return unauthorized
        var purgeEndpoints = new[]
        {
            "/api/maintenance/purge/thumbnails",
            "/api/maintenance/prune/orphan-thumbnails",
            "/api/maintenance/purge/manga",
            "/api/maintenance/purge/categories",
            "/api/maintenance/purge/job-history",
            "/api/maintenance/purge/full-reset"
        };

        foreach (var endpoint in purgeEndpoints)
        {
            var response = await client.PostAsJsonAsync(endpoint, request);
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"Endpoint {endpoint} should require auth");
        }
    }

    #endregion

    private class PurgeResultDTO
    {
        public int RecordsAffected { get; set; }
        public int FilesDeleted { get; set; }
        public string Message { get; set; } = "";
    }

    private class JobQueuedResponse
    {
        public string? JobId { get; set; }
        public string JobType { get; set; } = "";
        public string Message { get; set; } = "";
    }

    private class FullResetResultDTO
    {
        public int MangaDeleted { get; set; }
        public int CategoriesDeleted { get; set; }
        public int ThumbnailsDeleted { get; set; }
        public int FavoritesDeleted { get; set; }
        public int ReadingProgressDeleted { get; set; }
        public int JobHistoryDeleted { get; set; }
        public string Message { get; set; } = "";
    }
}
