using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Models;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using MassTransit;
using Test.Helpers;
using Xunit.Abstractions;
using FluentAssertions;
using SkiaSharp;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public abstract class MangaFileScannerBaseTests : IDisposable
    {
        protected ITestOutputHelper Output { get; }
        protected Mock<IMangaRepository> RepositoryMock { get; }
        protected Mock<ILogger<MangaFileScanner>> LoggerMock { get; }
        protected Mock<IOptions<MangaDirectoryWatcherOptions>> OptionsMock { get; }
        protected Mock<IFileProcessingService> FileProcessingServiceMock { get; }
        protected Mock<IFileProcessingHelper> FileProcessingHelperMock { get; }
        protected Mock<IMangaMetadataReader> MangaMetadataReaderMock { get; }
        protected Mock<IArchiveService> ArchiveServiceMock { get; }
        protected Mock<IPublishEndpoint> PublishEndpointMock { get; }
        protected Mock<IPendingJobService> PendingJobServiceMock { get; }
        protected string TestDirectory { get; }
        protected MangaFileScanner Scanner { get; }
        protected MangaTestDataGenerator DataGenerator { get; }

        protected MangaFileScannerBaseTests(ITestOutputHelper output)
        {
            Output = output;
            RepositoryMock = new Mock<IMangaRepository>();
            LoggerMock = new Mock<ILogger<MangaFileScanner>>();
            OptionsMock = new Mock<IOptions<MangaDirectoryWatcherOptions>>();
            FileProcessingServiceMock = new Mock<IFileProcessingService>();
            FileProcessingHelperMock = new Mock<IFileProcessingHelper>();
            MangaMetadataReaderMock = new Mock<IMangaMetadataReader>();
            ArchiveServiceMock = new Mock<IArchiveService>();
            PublishEndpointMock = new Mock<IPublishEndpoint>();
            PendingJobServiceMock = new Mock<IPendingJobService>();
            DataGenerator = new MangaTestDataGenerator();

            // Set up options
            OptionsMock.Setup(o => o.Value).Returns(new MangaDirectoryWatcherOptions
            {
                SupportedExtensions = [".zip", ".cbz", ".rar", ".cbr"]
            });

            // Create a test directory
            TestDirectory = Path.Combine(Path.GetTempPath(), "MangaReaderTests", Guid.NewGuid().ToString());
            Directory.CreateDirectory(TestDirectory);

            // Set up file processing helper
            FileProcessingHelperMock.Setup(h => h.NormalizePath(It.IsAny<string>())).Returns<string>(s => s);

            // Set up common mocks
            SetupCommonMocks();

            // Create the scanner
            Scanner = new MangaFileScanner(
                RepositoryMock.Object,
                LoggerMock.Object,
                OptionsMock.Object,
                FileProcessingServiceMock.Object,
                FileProcessingHelperMock.Object,
                MangaMetadataReaderMock.Object,
                ArchiveServiceMock.Object,
                PublishEndpointMock.Object,
                PendingJobServiceMock.Object,
                CreateDefaultConfigMock().Object);
        }

        /// <summary>Creates a mock ISystemConfigService that returns the default parameter value for all GetValue calls.</summary>
        protected static Mock<ISystemConfigService> CreateDefaultConfigMock()
        {
            var mock = new Mock<ISystemConfigService>();
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<int>())).Returns((string _, int def) => def);
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<bool>())).Returns((string _, bool def) => def);
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<string>())).Returns((string _, string def) => def);
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<double>())).Returns((string _, double def) => def);
            return mock;
        }

        // Counter for simulating auto-increment MangaId
        private int _mangaIdCounter = 1;

        protected virtual void SetupCommonMocks()
        {
            // Set up repository to simulate database ID assignment on CreateAsync
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) =>
                {
                    m.MangaId = _mangaIdCounter++;
                    return m;
                });

            // Set up repository to return empty list for GetAllAsync by default
            RepositoryMock.Setup(r => r.GetAllAsync(It.IsAny<bool>()))
                .ReturnsAsync([]);

            // Set up repository to return false for ExistsByHashOrPathAsync by default
            RepositoryMock.Setup(r => r.ExistsByHashOrPathAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync((false, null));

            // Set up repository to return empty list for SearchByFileHashAsync by default
            RepositoryMock.Setup(r => r.SearchByFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync([]);

            // Set up repository to return null for FindExistingMangaInfoAsync by default
            RepositoryMock.Setup(r => r.FindExistingMangaInfoAsync(It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync((MangaExistenceInfo?)null);

            // Set up repository to return empty dictionary for GetMangaMetadataMapAsync by default
            RepositoryMock.Setup(r => r.GetMangaMetadataMapAsync(It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, (long Size, DateTimeOffset? LastModified, string Hash, string? ThumbnailPath)>());

            // Set up manga metadata reader to return empty dictionary by default
            MangaMetadataReaderMock.Setup(m => m.ExtractMetadataAsync(It.IsAny<string>()))
                .ReturnsAsync([]);
            MangaMetadataReaderMock.Setup(m => m.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync([]);

            // Set up file processing service for thumbnail creation (both legacy and context methods)
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(It.IsAny<string>()))
                .ReturnsAsync(new MangaPage
                {
                    MangaPageId = 1,
                    PageNumber = 1,
                    PageImagePath = "dummy_image.jpg",
                    ThumbnailImagePath = "dummy_thumbnail.jpg"
                });

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<ArchiveContext>()))
                .ReturnsAsync(new MangaPage
                {
                    MangaPageId = 1,
                    PageNumber = 1,
                    PageImagePath = "dummy_image.jpg",
                    ThumbnailImagePath = "dummy_thumbnail.jpg"
                });

            // Set up file processing service to calculate a unique hash
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync(() => Guid.NewGuid().ToString());
        }

        /// <summary>
        /// Creates a test file. If the filename has an archive extension (.zip, .cbz),
        /// creates a real ZIP archive with a test image. Otherwise creates a plain text file.
        /// </summary>
        /// <param name="filename">The filename to create</param>
        /// <param name="sizeBytes">Content for non-archive files (ignored for .zip/.cbz)</param>
        protected string CreateTestFile(string filename, long sizeBytes = 100)
        {
            var filePath = Path.Combine(TestDirectory, filename);
            var extension = Path.GetExtension(filename).ToLowerInvariant();

            if (extension == ".zip" || extension == ".cbz" || extension == ".rar" || extension == ".cbr")
            {
                CreateTestZipArchive(filePath, 1);
            }
            else
            {
                File.WriteAllBytes(filePath, new byte[sizeBytes]);
            }

            return filePath;
        }

        /// <summary>
        /// Creates a corrupted/invalid file (not a valid archive) for testing error handling.
        /// This will trigger the legacy fallback path with mocked archive service.
        /// </summary>
        protected string CreateCorruptedFile(string filename, string content = "This is not a valid ZIP file")
        {
            var filePath = Path.Combine(TestDirectory, filename);
            File.WriteAllText(filePath, content);
            return filePath;
        }

        /// <summary>
        /// Creates a real ZIP archive with test images for testing the optimized ArchiveContext path
        /// </summary>
        public static string CreateTestZipArchive(string filePath, int imageCount = 1, bool includeMetadata = false)
        {
            using (var zipStream = new FileStream(filePath, FileMode.Create))
            using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create))
            {
                // Create valid PNG images using SkiaSharp
                for (int i = 0; i < imageCount; i++)
                {
                    var entry = archive.CreateEntry($"page_{i:D3}.png");
                    using var entryStream = entry.Open();

                    // Create a 10x10 red image using SkiaSharp
                    using var bitmap = new SKBitmap(10, 10);
                    using var canvas = new SKCanvas(bitmap);
                    canvas.Clear(new SKColor(255, 0, 0)); // Red color

                    // Encode to PNG
                    using var image = SKImage.FromBitmap(bitmap);
                    using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                    data.SaveTo(entryStream);
                }

                if (includeMetadata)
                {
                    var entry = archive.CreateEntry("info.json");
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write("{\"title\": \"Test Manga\", \"artist\": \"Test Artist\"}");
                }
            }

            return filePath;
        }

        /// <summary>
        /// Verifies that the Publish method was called the expected number of times using the Invocations collection.
        /// This works around Moq's limitation with verifying generic method calls that use anonymous types.
        /// </summary>
        protected void VerifyThumbnailJobPublished(int expectedTimes = 1)
        {
            var publishInvocations = PublishEndpointMock.Invocations
                .Where(i => i.Method.Name == "Publish")
                .ToList();

            int actualLogicalJobs = 0;
            foreach (var inv in publishInvocations)
            {
                if (inv.Arguments.Count > 0)
                {
                    var arg = inv.Arguments[0];
                    // Check if it's a batch job
                    var itemsProp = arg.GetType().GetProperty("Items");
                    if (itemsProp != null)
                    {
                        var items = itemsProp.GetValue(arg) as System.Collections.IEnumerable;
                        if (items != null)
                        {
                            foreach (var _ in items) actualLogicalJobs++;
                        }
                    }
                    else
                    {
                        // Regular single job (IProcessMangaThumbnailJob or anonymous with MangaId)
                        actualLogicalJobs++;
                    }
                }
            }

            actualLogicalJobs.Should().Be(expectedTimes,
                $"Expected {expectedTimes} logical jobs published but found {actualLogicalJobs} across {publishInvocations.Count} invocations");
        }

        /// <summary>
        /// Verifies that the Publish method was called for a specific MangaId using dynamic casting.
        /// </summary>
        protected void VerifyThumbnailJobPublishedForManga(int mangaId)
        {
            var publishInvocations = PublishEndpointMock.Invocations
                .Where(i => i.Method.Name == "Publish")
                .ToList();

            publishInvocations.Should().NotBeEmpty("Expected at least one Publish invocation");

            var foundMangaId = false;
            foreach (var inv in publishInvocations)
            {
                if (inv.Arguments.Count > 0)
                {
                    var arg = inv.Arguments[0];

                    // Check if it's a batch job
                    var itemsProp = arg.GetType().GetProperty("Items");
                    if (itemsProp != null)
                    {
                        var items = itemsProp.GetValue(arg) as System.Collections.IEnumerable;
                        if (items != null)
                        {
                            foreach (var item in items)
                            {
                                var mangaIdProp = item.GetType().GetProperty("MangaId");
                                if (mangaIdProp != null)
                                {
                                    var val = mangaIdProp.GetValue(item);
                                    if (val is int id && id == mangaId)
                                    {
                                        foundMangaId = true;
                                        break;
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        // Single job
                        var prop = arg.GetType().GetProperty("MangaId");
                        if (prop != null)
                        {
                            var val = prop.GetValue(arg);
                            if (val is int id && id == mangaId)
                            {
                                foundMangaId = true;
                            }
                        }
                    }

                    if (foundMangaId) break;
                }
            }

            foundMangaId.Should().BeTrue(
                $"Expected a Publish invocation with MangaId={mangaId} but none was found");
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                // Clean up the test directory
                if (Directory.Exists(TestDirectory))
                {
                    try
                    {
                        Directory.Delete(TestDirectory, true);
                    }
                    catch
                    {
                        // Ignore cleanup errors
                    }
                }
            }
        }
    }
}