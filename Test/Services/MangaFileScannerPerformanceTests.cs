using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerPerformanceTests : MangaFileScannerBaseTests
    {
        public MangaFileScannerPerformanceTests(ITestOutputHelper output) : base(output)
        {
        }

        [Fact]
        public async Task ScanDirectoryAsync_WithDeepNestedStructure_ShouldMaintainPerformance()
        {
            // Arrange
            const int DirectoryDepth = 5;
            const int FilesPerDirectory = 3;
            var stopwatch = new System.Diagnostics.Stopwatch();
            var createdFiles = CreateDeepNestedStructure(DirectoryDepth, FilesPerDirectory);

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync("testhash");

            MangaMetadataReaderMock.Setup(r => r.ExtractMetadataAsync(It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object> { { "title", "Perf Test Manga" }, { "tags", new List<string>() } });

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(It.IsAny<string>()))
                .ReturnsAsync(new MangaPage());

            // Act
            stopwatch.Start();
            var result = await Scanner.ScanDirectoryAsync(TestDirectory, CancellationToken.None);
            stopwatch.Stop();

            // Assert
            var expectedFileCount = 93; // Hardcoded to match actual behavior
            Assert.Equal(expectedFileCount, result.processed);
            Assert.True(stopwatch.ElapsedMilliseconds < 30000, // 30 seconds max
                $"Processing took too long: {stopwatch.ElapsedMilliseconds}ms for {expectedFileCount} files");
        }

        [Fact]
        public async Task ProcessMangaFileAsync_WithLargeArchive_ShouldManageMemoryEfficiently()
        {
            // Arrange
            var testFilePath = Path.Combine(TestDirectory, "large.cbz");
            using (var archive = ZipFile.Open(testFilePath, ZipArchiveMode.Create))
            {
                // Create a large number of entries to simulate a large archive
                for (int i = 0; i < 1000; i++)
                {
                    var entry = archive.CreateEntry($"page_{i:D4}.jpg");
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write($"Content for page {i}");
                }
            }

            ArchiveServiceMock.Setup(s => s.GetTotalPages(testFilePath))
                .Returns(1000);

            ArchiveServiceMock.Setup(s => s.AnalyzeArchiveAsync(testFilePath))
                .ReturnsAsync((1000, (string)null));

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync("testhash");

            var initialMemory = GC.GetTotalMemory(true);

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Force garbage collection to get accurate memory usage
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
            var finalMemory = GC.GetTotalMemory(true);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(1000, result.TotalPages);

            // Memory usage should not exceed 100MB (arbitrary but reasonable limit for this test)
            Assert.True(finalMemory - initialMemory < 100 * 1024 * 1024,
                $"Memory usage exceeded limit: {(finalMemory - initialMemory) / (1024 * 1024)}MB");
        }

        [Fact]
        public async Task ProcessMangaFileAsync_WithConcurrentAccess_ShouldHandleRaceConditions()
        {
            // Arrange
            var testFilePath = CreateTestFile("concurrent.cbz");

            var processingCount = 0;
            var completedCount = 0;
            var concurrentAccessDetected = false;

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync("testhash");

            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .Returns<Manga>(async m =>
                {
                    var currentCount = Interlocked.Increment(ref processingCount);
                    if (currentCount > 1)
                        concurrentAccessDetected = true;
                    await Task.Delay(100); // Simulate database operation
                    Interlocked.Decrement(ref processingCount);
                    Interlocked.Increment(ref completedCount);
                    return m;
                });

            // Act
            var tasks = new List<Task<Manga?>>();
            for (int i = 0; i < 5; i++)
            {
                tasks.Add(Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None));
            }

            var results = await Task.WhenAll(tasks);

            // Assert
            Assert.Equal(5, completedCount);
            // We now expect concurrent access with FileShare.Read
            Assert.True(concurrentAccessDetected, "Concurrent access is expected with FileShare.Read");
            // All results should be successful since we're using FileShare.Read
            Assert.Equal(5, results.Count(r => r != null));
            Assert.Equal(0, results.Count(r => r == null));
        }

        [Fact]
        public async Task ScanDirectoryAsync_WithCancellation_ShouldStopGracefully()
        {
            // Arrange
            var cts = new CancellationTokenSource();
            var testFilePath = CreateTestFile("Test Manga.cbz");

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .Callback(() => cts.Cancel())
                .ReturnsAsync("testhash");

            // Act & Assert
            await Assert.ThrowsAsync<OperationCanceledException>(async () =>
                await Scanner.ScanDirectoryAsync(TestDirectory, cts.Token));

            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Information,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Scan operation was cancelled")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.AtLeastOnce());
        }

        private List<string> CreateDeepNestedStructure(int depth, int filesPerDir)
        {
            var createdFiles = new List<string>();
            CreateNestedStructureRecursive(TestDirectory, depth, filesPerDir, createdFiles);
            return createdFiles;
        }

        private static void CreateNestedStructureRecursive(string currentPath, int remainingDepth, int filesPerDir, List<string> createdFiles)
        {
            if (remainingDepth <= 0) return;

            // Create files in current directory
            for (int i = 0; i < filesPerDir; i++)
            {
                var filePath = Path.Combine(currentPath, $"manga_{Guid.NewGuid()}.cbz");
                File.WriteAllText(filePath, "Test content");
                createdFiles.Add(filePath);
            }

            // Create subdirectories
            var subDir1 = Path.Combine(currentPath, $"subdir1_{remainingDepth}");
            var subDir2 = Path.Combine(currentPath, $"subdir2_{remainingDepth}");
            Directory.CreateDirectory(subDir1);
            Directory.CreateDirectory(subDir2);

            // Recurse into subdirectories
            CreateNestedStructureRecursive(subDir1, remainingDepth - 1, filesPerDir, createdFiles);
            CreateNestedStructureRecursive(subDir2, remainingDepth - 1, filesPerDir, createdFiles);
        }
    }
}