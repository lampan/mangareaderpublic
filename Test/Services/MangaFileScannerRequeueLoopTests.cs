using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Moq;
using Xunit;
using Xunit.Abstractions;
using FluentAssertions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerRequeueLoopTests(ITestOutputHelper output) : MangaFileScannerBaseTests(output)
    {
        [Fact]
        public async Task ProcessMangaFileAsync_WithExactMatchAndStaleTimestamp_ShouldSyncMetadataToPreventLoop()
        {
            // Arrange
            var fileName = "loop_test.zip";
            var filePath = CreateTestFile(fileName);
            var fileHash = "stable_hash";
            var fileInfo = new FileInfo(filePath);
            
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(filePath))
                .ReturnsAsync(fileHash);
            
            // 1. Simulate the file already being in the DB but with an OLD timestamp
            // This is what triggers the Scanner (Step 1) to think it changed.
            var staleLastModified = fileInfo.LastWriteTimeUtc.AddHours(-1);
            
            var existingInfo = new MangaExistenceInfo
            {
                MangaId = 999,
                ExistingFilePath = filePath,
                ExistingFileHash = fileHash,
                ThumbnailPath = "exists.jpg", // Has a thumbnail so it doesn't trigger that check
                ExistingFileSize = fileInfo.Length, // Size matches
                ExistingLastModified = staleLastModified, // BUT Timestamp is stale!
                Reason = MangaExistenceReason.ExactMatch,
                CategoryId = 1
            };

            RepositoryMock.Setup(r => r.FindExistingMangaInfoAsync(fileHash, filePath))
                .ReturnsAsync(existingInfo);

            RepositoryMock.Setup(r => r.GetByIdAsync(999, It.IsAny<bool>()))
                .ReturnsAsync(new MangaDTO { MangaId = 999, Title = "Loop Test Manga", FilePath = filePath });

            // Act
            // This simulates the background job (Step 2) running after the scanner enqueued it.
            // We pass false for forceUpdate.
            var result = await Scanner.ProcessMangaFileAsync(filePath, false, false, null, CancellationToken.None);

            // Assert
            // THE BUG: Current implementation returns null (skips) without updating the DB.
            // If it returns null/skips, the scanner will see the same stale timestamp on next run.
            
            // We WANT it to return the manga and HAVE called UpdateAsync to sync the new timestamp.
            RepositoryMock.Verify(r => r.UpdateAsync(It.Is<Manga>(m => 
                m.MangaId == 999 && 
                Math.Abs((m.LastModified - fileInfo.LastWriteTimeUtc).TotalSeconds) < 1.0
            )), Times.Once, "Processor should update DB with current file timestamp even on ExactMatch to prevent re-scan loops.");
        }
    }
}
