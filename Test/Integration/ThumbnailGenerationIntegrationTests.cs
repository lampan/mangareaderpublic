using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Test.Services;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration.Services
{
    public class ThumbnailGenerationIntegrationTests : IntegrationTestBase
    {
        public ThumbnailGenerationIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldCreatePendingJobsForThumbnailAndMetadata()
        {
            // Arrange
            using var scope = Factory!.Services.CreateScope();
            var scanner = scope.ServiceProvider.GetRequiredService<IMangaFileScanner>();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Create a test manga file (dummy)
            var testFilePath = "test_manga_for_jobs.cbz";
            // We need a real-ish file for the scanner to not bail out
            // But since scanner uses mocks for some things, it might be tricky.
            // Wait, in INTEGRATION tests, we use real services.
            // MangaFileScanner in DI is likely the real one.

            // Let's create a real zip for the scanner
            var fullPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), testFilePath);
            MangaFileScannerBaseTests.CreateTestZipArchive(fullPath, imageCount: 1, includeMetadata: true);

            try
            {
                // Act
                var result = await scanner.ProcessMangaFileAsync(fullPath, forceUpdate: true);

                // Assert
                Assert.NotNull(result);

                var pendingJobs = await dbContext.PendingJobs
                    .Where(j => j.ReferenceId == result.MangaId.ToString())
                    .ToListAsync();

                // Check if Thumbnail job exists OR if thumbnail was already created (race condition fix)
                // The thumbnail consumer might be running and processing jobs in parallel
                var thumbnailJobExists = pendingJobs.Any(j => j.JobType == JobTypes.ProcessMangaThumbnail);
                var listing = await dbContext.Mangas.FindAsync(result.MangaId);
                var thumbnailCreated = !string.IsNullOrEmpty(listing?.ThumbnailPath);

                Assert.True(thumbnailJobExists || thumbnailCreated,
                    "Expected either a pending thumbnail job or a created thumbnail, but found neither.");

                Assert.Contains(pendingJobs, j => j.JobType == JobTypes.ProcessMangaMetadata);
            }
            finally
            {
                if (System.IO.File.Exists(fullPath))
                {
                    // Retry cleanup a few times to account for file locks from background processing
                    for (int i = 0; i < 5; i++)
                    {
                        try
                        {
                            System.IO.File.Delete(fullPath);
                            break;
                        }
                        catch (IOException)
                        {
                            await Task.Delay(500);
                        }
                        catch (Exception)
                        {
                            // If it's not an IO exception (e.g. access denied), ignore or break
                            break;
                        }
                    }
                }
            }
        }

        [Fact]
        public async Task RetryJob_WithThumbnailJob_ShouldReturnOk()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            using var scope = Factory!.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Create a dummy manga for the job to reference
            var manga = new Manga
            {
                MangaId = 123,
                Title = "Test Manga",
                FilePath = "test_path.zip",
                FileHash = "hash",
                DateAdded = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };
            dbContext.Mangas.Add(manga);

            var job = new PendingJob
            {
                JobType = JobTypes.ProcessMangaThumbnail,
                ReferenceId = manga.MangaId.ToString(),
                Status = "Stale"
            };
            dbContext.PendingJobs.Add(job);
            await dbContext.SaveChangesAsync();

            // Act
            var response = await adminClient.PostAsync($"/api/QueueManagement/retry/{job.Id}", null);

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            using var verifyScope = Factory!.Services.CreateScope();
            var verifyDbContext = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var updatedJob = await verifyDbContext.PendingJobs.FindAsync(job.Id);
            // Status might be Queued or Running depending on how fast the background worker picks it up
            Assert.True(updatedJob!.Status == "Queued" || updatedJob.Status == "Running",
                $"Expected status Queued or Running but got {updatedJob.Status}");
        }

        [Fact]
        public async Task ScanMultipleMangaAsync_ShouldCreateAllThumbnailsAndJobs()
        {
            // Arrange
            using var scope = Factory!.Services.CreateScope();
            var scanner = scope.ServiceProvider.GetRequiredService<IMangaFileScanner>();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var testDir = Path.Combine(Path.GetTempPath(), "MangaBulkTest_" + Path.GetRandomFileName());
            Directory.CreateDirectory(testDir);

            const int count = 60; // Exceeds BULK_THRESHOLD (50) in MangaFileScanner
            var filePaths = new List<string>();

            try
            {
                for (int i = 0; i < count; i++)
                {
                    var filePath = Path.Combine(testDir, $"manga_{i:D3}.cbz");
                    // Ensure unique content for each file to prevent hash collisions -> same thumbnail path -> file lock errors
                    MangaFileScannerBaseTests.CreateTestZipArchive(filePath, imageCount: 1, includeMetadata: true);

                    // Add a unique file to the zip to ensure different hash
                    using var archive = ZipFile.Open(filePath, ZipArchiveMode.Update);
                    var entry = archive.CreateEntry($"unique_{i}.txt");
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write(Guid.NewGuid().ToString());

                    filePaths.Add(filePath);
                }

                // Clear any existing pending jobs from previous tests to ensure isolation
                await dbContext.PendingJobs.ExecuteDeleteAsync();

                // Act
                await scanner.ScanDirectoryAsync(testDir);

                // Assert
                // Check if all manga were created in DB
                var mangaCount = await dbContext.Mangas.CountAsync(m => m.FilePath.StartsWith(testDir));
                Assert.Equal(count, mangaCount);

                // Wait for background processing to complete (up to 60 seconds for bulk)
                // In integration tests, MassTransit consumers run in the background.
                int timeoutMs = 60000;
                int elapsedMs = 0;
                int processedWithThumbnails = 0;

                while (elapsedMs < timeoutMs)
                {
                    // Use a fresh scope to see DB changes
                    using var pollScope = Factory.Services.CreateScope();
                    var pollDb = pollScope.ServiceProvider.GetRequiredService<AppDbContext>();

                    var pendingCount = await pollDb.PendingJobs.CountAsync();
                    processedWithThumbnails = await pollDb.Mangas
                        .CountAsync(m => m.FilePath.StartsWith(testDir) && !string.IsNullOrEmpty(m.ThumbnailPath));

                    // We wait until ALL jobs are done (both thumbnail and metadata)
                    if (pendingCount == 0 && processedWithThumbnails == count) break;

                    await Task.Delay(2000);
                    elapsedMs += 2000;

                    Output.WriteLine($"Progress: {processedWithThumbnails}/{count} thumbnails created. Pending jobs: {pendingCount}");
                    if (pendingCount > 0 && elapsedMs > 30000) // Log details if stuck for > 30s
                    {
                        var jobs = await pollDb.PendingJobs.Take(10).ToListAsync();
                        foreach (var job in jobs)
                        {
                            Output.WriteLine($"Pending Job: ID={job.Id}, Type={job.JobType}, Status={job.Status}, Created={job.CreatedAt}, Updated={job.LastUpdated}");
                        }
                    }
                }

                using var finalScope = Factory.Services.CreateScope();
                var finalDb = finalScope.ServiceProvider.GetRequiredService<AppDbContext>();

                var finalProcessedCount = await finalDb.Mangas
                    .CountAsync(m => m.FilePath.StartsWith(testDir) && !string.IsNullOrEmpty(m.ThumbnailPath));
                Assert.Equal(count, finalProcessedCount);

                var remainingJobs = await finalDb.PendingJobs.CountAsync();
                Assert.Equal(0, remainingJobs);
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, true); } catch { /* Ignore cleanup errors in test */ }
                }
            }
        }
    }
}
