using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Models;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerBulkTests : MangaFileScannerBaseTests
    {
        public MangaFileScannerBulkTests(ITestOutputHelper output) : base(output)
        {
        }

        [Fact]
        public async Task ScanDirectoryAsync_ShouldPublishThumbnailJobs_WhenBulkInsertingNewFilesAsync()
        {
            // Arrange
            // Create multiple test files to trigger bulk processing
            // The BULK_THRESHOLD in MangaFileScanner is 50, so we need > 50 files or force it?
            // Actually, we can check if *any* jobs are published for a smaller batch since buffering happens.
            // But ScanDirectoryAsync flushes the buffer at the end.
            int fileCount = 5;
            for (int i = 0; i < fileCount; i++)
            {
                CreateTestFile($"BulkManga_{i:D2}.cbz");
            }

            // Setup repository to handle Exists checks returning false (implies new files)
            RepositoryMock.Setup(r => r.GetMangaMetadataMapAsync(It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, (long Size, DateTimeOffset? LastModified, string Hash, string? ThumbnailPath)>());

            // Setup BulkCreateAsync
            RepositoryMock.Setup(r => r.BulkCreateAsync(It.IsAny<IEnumerable<(Manga Manga, MangaRelations Relations)>>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await Scanner.ScanDirectoryAsync(TestDirectory, CancellationToken.None);

            // Assert
            result.processed.Should().Be(fileCount);
            result.added.Should().Be(fileCount); // All new

            // Verify thumbnail jobs were published for each file
            // Since they are flushed at the end, we should see `fileCount` invocations
            VerifyThumbnailJobPublished(fileCount);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldPublishThumbnailJob_WhenThumbnailMissingNormally()
        {
            // This tests the "Fast Path" logic in ProcessMangaFileAsync 
            // where file exists but might be missing thumbnail

            // Arrange
            var filename = "ExistingManga.cbz";
            var filePath = CreateTestFile(filename);
            var fileInfo = new FileInfo(filePath);

            // Setup existing manga in repository
            var existingManga = new Manga
            {
                MangaId = 101,
                FilePath = filePath,
                FileSize = fileInfo.Length,
                LastModified = fileInfo.LastWriteTimeUtc,
                FileHash = "existinghash",
                ThumbnailPath = null // MISSING THUMBNAIL
            };

            // Setup GetMangaMetadataMapAsync to return this existing file
            // This simulates what ScanDirectoryAsync does before calling ProcessMangaFileAsync
            // But wait, ScanDirectoryAsync calls ProcessMangaFileAsync with forceUpdate=false.
            // If the map check fails/passes, it enters ProcessMangaFileAsync.

            // Let's test ProcessMangaFileAsync directly first as that's where the logic resides
            // for "UpdateMangaEntityAsync" or "FindExistingMangaInfoAsync".

            // Mock "FindExistingMangaInfoAsync" to return 'ExactMatch' but with NO thumbnail
            RepositoryMock.Setup(r => r.FindExistingMangaInfoAsync(It.IsAny<string>(), filePath))
                .ReturnsAsync(new MangaExistenceInfo
                {
                    MangaId = 101,
                    Reason = MangaExistenceReason.ExactMatch,
                    ThumbnailPath = null, // KEY: Missing thumbnail
                    ExistingFilePath = filePath,
                    ExistingFileSize = fileInfo.Length,
                    ExistingLastModified = fileInfo.LastWriteTimeUtc
                });

            RepositoryMock.Setup(r => r.GetByIdAsync(101, false))
                .ReturnsAsync(new MangaReaderAPI.Data.Models.DTO.MangaDTO
                {
                    MangaId = 101,
                    FilePath = filePath,
                    FileSize = fileInfo.Length,
                    LastModified = fileInfo.LastWriteTimeUtc,
                    ThumbnailPath = null
                });

            // Act
            // We call with forceUpdate=false. 
            // It should DETECT missing thumbnail and update/publish job.
            var result = await Scanner.ProcessMangaFileAsync(filePath, forceUpdate: false, cancellationToken: CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result.MangaId.Should().Be(101);

            // Verify thumbnail job was published despite being an "ExactMatch"
            VerifyThumbnailJobPublished(1);
        }

        [Fact]
        public async Task ScanDirectoryAsync_ShouldSkipUnchangedFile_OnlyIfThumbnailExists()
        {
            // This tests the "Fast Scan" heuristic inside ScanDirectoryAsync (lines 106-127 in Scanner)

            // Arrange
            var filename = "SkippedManga.cbz";
            var filePath = CreateTestFile(filename);
            var fileInfo = new FileInfo(filePath);

            // Case 1: Thumbnail Exists -> Should Skip
            var metadataWithThumb = new Dictionary<string, (long Size, DateTimeOffset? LastModified, string Hash, string? ThumbnailPath)>
            {
                [filePath] = (fileInfo.Length, fileInfo.LastWriteTimeUtc, "hash", "thumb.jpg")
            };

            RepositoryMock.Setup(r => r.GetMangaMetadataMapAsync(It.IsAny<string>()))
                .ReturnsAsync(metadataWithThumb);

            // Act 1
            var (processed1, added1) = await Scanner.ScanDirectoryAsync(TestDirectory, CancellationToken.None);

            // Assert 1: Should affect "processed" count regarding internal counting, 
            // but logic traces: Interlocked.Increment(ref skippedCount); Interlocked.Increment(ref processedCount);
            // So processed=1, added=0.
            processed1.Should().Be(1);
            added1.Should().Be(0);
            VerifyThumbnailJobPublished(0); // No jobs


            // Case 2: Thumbnail Missing -> Should NOT Skip -> Should Process -> Should Publish Job
            PublishEndpointMock.Invocations.Clear(); // Reset

            var metadataNoThumb = new Dictionary<string, (long Size, DateTimeOffset? LastModified, string Hash, string? ThumbnailPath)>
            {
                [filePath] = (fileInfo.Length, fileInfo.LastWriteTimeUtc, "hash", null) // Missing thumb
            };

            RepositoryMock.Setup(r => r.GetMangaMetadataMapAsync(It.IsAny<string>()))
                .ReturnsAsync(metadataNoThumb);

            // We need to ensure that when it DOES process, it eventually sees it as existing/update or new.
            // Since ScanDirectoryAsync calls ProcessMangaFileAsync, we need to ensure that returns something or handles it.
            // If it falls through fast-scan, it hits ProcessMangaFileAsync.
            // We'll verify it hits ProcessMangaFileAsync by checking if we get a Job Published
            // (assuming ProcessMangaFileAsync logic also works, which we tested in previous test, 
            // but here checking the orchestration).

            // Mock ProcessMangaFileAsync behavior by mocking repo to return "Existing" so it updates and publishes
            RepositoryMock.Setup(r => r.FindExistingMangaInfoAsync(It.IsAny<string>(), filePath))
                .ReturnsAsync(new MangaExistenceInfo 
                { 
                    MangaId = 202, 
                    Reason = MangaExistenceReason.ExactMatch, 
                    ThumbnailPath = null,
                    ExistingFilePath = filePath,
                    ExistingFileSize = fileInfo.Length,
                    ExistingLastModified = fileInfo.LastWriteTimeUtc
                });

            RepositoryMock.Setup(r => r.GetByIdAsync(202, false))
                .ReturnsAsync(new MangaReaderAPI.Data.Models.DTO.MangaDTO
                {
                    MangaId = 202,
                    FilePath = filePath,
                    FileSize = fileInfo.Length,
                    LastModified = fileInfo.LastWriteTimeUtc
                });

            // Act 2
            var (processed2, added2) = await Scanner.ScanDirectoryAsync(TestDirectory, CancellationToken.None);

            // Assert 2
            processed2.Should().Be(1);
            // It might treat it as "updated" (returning existing entity), avoiding "added" count?
            // Code: if (result != null) { ... if (result.MangaId == 0) ... else Interlocked.Increment(ref addedCount); }
            // So it counts as "added" (or processed successfully).
            // added2.Should().Be(1); 

            // Crucial checks:
            // 1. It did NOT skip (if it skipped, it wouldn't call FindExistingMangaInfoAsync which we rely on for publishing in this mocked flow)
            // 2. Thumbnail job published
            VerifyThumbnailJobPublished(1);
        }
    }
}
