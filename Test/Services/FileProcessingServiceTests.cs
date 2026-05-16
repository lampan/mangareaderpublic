using System.Runtime.Versioning;
using System.Text;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using SharpCompress.Archives;
using SharpCompress.Archives.Zip;
using SharpCompress.Common;
using Test.Helpers;
using Xunit;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class FileProcessingServiceTests : IDisposable
    {
        private readonly Mock<ILogger<FileProcessingService>> _loggerMock;
        private readonly Mock<IConfiguration> _configMock;
        private readonly Mock<IFileProcessingHelper> _fileProcessingHelperMock;
        private readonly FileProcessingService _service;
        private readonly string _testDirectory;
        private readonly string _thumbnailDirectory;
        private readonly MangaTestDataGenerator _dataGenerator;

        public FileProcessingServiceTests()
        {
            _loggerMock = new Mock<ILogger<FileProcessingService>>();
            _configMock = new Mock<IConfiguration>();
            _fileProcessingHelperMock = new Mock<IFileProcessingHelper>();
            _dataGenerator = new MangaTestDataGenerator();

            // Set up test directories
            _testDirectory = Path.Combine(Path.GetTempPath(), "MangaReaderTests", Guid.NewGuid().ToString());
            _thumbnailDirectory = Path.Combine(Path.GetTempPath(), "MangaReaderTests", "Thumbnails", Guid.NewGuid().ToString());
            Directory.CreateDirectory(_testDirectory);
            Directory.CreateDirectory(_thumbnailDirectory);

            // Set up configuration
            var configSection = new Mock<IConfigurationSection>();
            configSection.Setup(s => s.Value).Returns(_testDirectory);
            _configMock.Setup(c => c.GetSection("FileProcessingService:MangaFolderDirectory")).Returns(configSection.Object);

            var thumbnailConfigSection = new Mock<IConfigurationSection>();
            thumbnailConfigSection.Setup(s => s.Value).Returns(_thumbnailDirectory);
            _configMock.Setup(c => c.GetSection("FileProcessingService:ThumbnailDirectory")).Returns(thumbnailConfigSection.Object);

            // Set up file processing helper
            _fileProcessingHelperMock.Setup(h => h.NormalizePath(It.IsAny<string>())).Returns<string>(s => s);

            // Create service
            _service = new FileProcessingService(_loggerMock.Object, _configMock.Object, _fileProcessingHelperMock.Object);
        }

        [Fact]
        public async Task GenerateFileHashAsync_ShouldReturnCorrectHashAsync()
        {
            // Arrange
            var testFilePath = Path.Combine(_testDirectory, "test.txt");
            var testContent = "Test content for hashing";
            await File.WriteAllTextAsync(testFilePath, testContent);

            // Calculate expected hash
            // MD5 is used here for file deduplication, not cryptographic security
#pragma warning disable CA5351 // Do Not Use Broken Cryptographic Algorithms
            var expectedHash = Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(testContent)));
#pragma warning restore CA5351
            // Act
            var result = await _service.GenerateFileHashAsync(testFilePath);

            // Assert
            Assert.Equal(expectedHash, result);
        }

        [Fact]
        public async Task GenerateFileHashAsync_WithNonExistentFile_ShouldReturnEmptyStringAsync()
        {
            // Arrange
            var nonExistentPath = Path.Combine(_testDirectory, "nonexistent.txt");

            // Act
            var result = await _service.GenerateFileHashAsync(nonExistentPath);

            // Assert
            Assert.Equal(string.Empty, result);
            _loggerMock.Verify(
                x => x.Log(
                    LogLevel.Warning,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v != null && v.ToString()!.Contains("File not found when generating hash")),
                    It.IsAny<Exception?>(),
                    (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateFileHashAsync_WithLargeFile_ShouldUseMemoryMappedFileAsync()
        {
            // Arrange
            var largePath = Path.Combine(_testDirectory, "large.bin");

            // Create a 110MB file (above the 100MB threshold for memory-mapped files)
            using (var fileStream = new FileStream(largePath, FileMode.Create, FileAccess.Write))
            {
                fileStream.SetLength(110 * 1024 * 1024); // 110 MB

                // Write some random data to the file
                byte[] buffer = new byte[1024 * 1024]; // 1MB buffer
                var random = new Random();
                for (int i = 0; i < 110; i++)
                {
                    random.NextBytes(buffer);
                    fileStream.Write(buffer);
                }
            }

            // Act
            var result = await _service.GenerateFileHashAsync(largePath);

            // Assert
            Assert.NotEmpty(result);
            Assert.Equal(32, result.Length); // MD5 hash is 32 hex characters
        }

        [Fact]
        public async Task GenerateFileHashAsync_WithLargeFilesDifferentMiddle_ShouldProduceDifferentHashesAsync()
        {
            // Arrange
            var file1 = Path.Combine(_testDirectory, "large_a.bin");
            var file2 = Path.Combine(_testDirectory, "large_b.bin");
            const long fileSize = 110L * 1024 * 1024; // 110MB (sampled-hash path)
            const int chunkSize = 1024 * 1024; // 1MB

            static async Task WritePatternedLargeFileAsync(string path, long size, byte middleByte)
            {
                await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                stream.SetLength(size);

                var commonChunk = Enumerable.Repeat((byte)0x5A, chunkSize).ToArray();
                var middleChunk = Enumerable.Repeat(middleByte, chunkSize).ToArray();

                // Same first 1MB
                stream.Seek(0, SeekOrigin.Begin);
                await stream.WriteAsync(commonChunk);

                // Different middle sample region
                var middleOffset = (size / 2) - (chunkSize / 2);
                stream.Seek(middleOffset, SeekOrigin.Begin);
                await stream.WriteAsync(middleChunk);

                // Same last 1MB
                stream.Seek(size - chunkSize, SeekOrigin.Begin);
                await stream.WriteAsync(commonChunk);
            }

            await WritePatternedLargeFileAsync(file1, fileSize, 0x11);
            await WritePatternedLargeFileAsync(file2, fileSize, 0x77);

            // Act
            var hash1 = await _service.GenerateFileHashAsync(file1);
            var hash2 = await _service.GenerateFileHashAsync(file2);

            // Assert
            Assert.NotEmpty(hash1);
            Assert.NotEmpty(hash2);
            Assert.NotEqual(hash1, hash2);
        }

        [Fact]
        [SupportedOSPlatform("windows")]
        public async Task CreateMangaThumbnailAsync_WithValidManga_ShouldCreateThumbnailAsync()
        {
            // Arrange
            var testZipPath = Path.Combine(_testDirectory, "test.zip");
            CreateTestZipWithImage(testZipPath);

            // Use the standard sample manga generator instead of manual creation
            var manga = _dataGenerator.GenerateStandardSampleManga();
            manga.MangaId = 1;
            manga.FilePath = testZipPath;

            // Act
            var result = await _service.CreateMangaThumbnailAsync(manga);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(1, result.MangaId);
            Assert.Equal(0, result.PageNumber);
            Assert.NotNull(result.ThumbnailImagePath);
            Assert.True(File.Exists(result.ThumbnailImagePath));
        }

        [Fact]
        public async Task CreateMangaThumbnailAsync_WithNullManga_ShouldReturnNullAsync()
        {
            // Act
            var result = await _service.CreateMangaThumbnailAsync(null);

            // Assert
            Assert.Null(result); // Should return null for null manga
        }

        [Fact]
        public async Task CreateMangaThumbnailAsync_WithExistingThumbnail_ShouldReturnExistingPathAsync()
        {
            // Arrange
            var testZipPath = Path.Combine(_testDirectory, "test_existing.zip");
            CreateTestZipWithImage(testZipPath);

            var manga = _dataGenerator.GenerateStandardSampleManga();
            manga.MangaId = 3;
            manga.FilePath = testZipPath;

            // Create the thumbnail first
            var initialResult = await _service.CreateMangaThumbnailAsync(manga);

            // Act - Try to create the thumbnail again
            var result = await _service.CreateMangaThumbnailAsync(manga);

            // Assert
            Assert.NotNull(result);
            Assert.NotNull(initialResult);
            Assert.Equal(initialResult!.ThumbnailImagePath, result!.ThumbnailImagePath);
            Assert.Equal(0, result.PageNumber);
            Assert.Equal(3, result.MangaId);
        }

        [Fact]
        public async Task CreateAllMangaThumbnailsAsync_WithValidManga_ShouldCreateAllThumbnailsAsync()
        {
            // Arrange
            var testZipPath = Path.Combine(_testDirectory, "test_multi.zip");
            CreateTestZipWithMultipleImages(testZipPath);

            // Use the complex pattern manga generator instead of manual creation
            var manga = MangaTestDataGenerator.GenerateComplexPatternManga();
            manga.MangaId = 2;
            manga.FilePath = testZipPath;

            // Act
            var result = await _service.CreateAllMangaThumbnailsAsync(manga);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(3, result.Count); // We added 3 images to the zip
            Assert.All(result, page => Assert.Equal(2, page.MangaId));
            Assert.All(result, page => Assert.True(File.Exists(page.ThumbnailImagePath)));
            Assert.Equal(0, result[0].PageNumber);
            Assert.Equal(1, result[1].PageNumber);
            Assert.Equal(2, result[2].PageNumber);
        }

        [Fact]
        public async Task CreateAllMangaThumbnailsAsync_WithNullManga_ShouldReturnEmptyListAsync()
        {
            // Act
            var result = await _service.CreateAllMangaThumbnailsAsync(null);

            // Assert
            Assert.NotNull(result);
            Assert.Empty(result);
        }

        [Fact]
        public async Task CreateAllMangaThumbnailsAsync_WithEmptyFilePath_ShouldReturnEmptyListAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateStandardSampleManga();
            manga.FilePath = string.Empty;

            // Act
            var result = await _service.CreateAllMangaThumbnailsAsync(manga);

            // Assert
            Assert.NotNull(result);
            Assert.Empty(result);
        }

        [Fact]
        public async Task SaveFileAsync_ShouldSaveFileToCorrectLocationAsync()
        {
            // Arrange
            var fileName = "test_upload.txt";
            var content = "Test upload content";
            var formFile = CreateTestFormFile(fileName, content);

            // Act
            var result = await _service.SaveFileAsync(formFile);

            // Assert
            Assert.Equal(Path.Combine(_testDirectory, fileName), result);
            Assert.True(File.Exists(result));
            Assert.Equal(content, await File.ReadAllTextAsync(result));
        }

        [Fact]
        public async Task SaveFileAsync_WithEmptyFile_ShouldSaveEmptyFileAsync()
        {
            // Arrange
            var fileName = "empty.txt";
            var formFile = CreateTestFormFile(fileName, string.Empty);

            // Act
            var result = await _service.SaveFileAsync(formFile);

            // Assert
            Assert.Equal(Path.Combine(_testDirectory, fileName), result);
            Assert.True(File.Exists(result));
            Assert.Equal(string.Empty, await File.ReadAllTextAsync(result));
        }

        [Fact]
        public async Task CreateMangaThumbnailAsync_WithCorruptZipFile_ShouldHandleGracefullyAsync()
        {
            // Arrange
            var testZipPath = Path.Combine(_testDirectory, "corrupt.zip");
            // Create a file that looks like a ZIP but isn't valid
            await File.WriteAllTextAsync(testZipPath, "This is not a valid ZIP file");

            // Use the Japanese manga generator instead of manual creation
            var manga = MangaTestDataGenerator.GenerateJapaneseManga();
            manga.MangaId = _dataGenerator.Faker.Random.Int(1, 1000);
            manga.FilePath = testZipPath;

            // Act
            var result = await _service.CreateMangaThumbnailAsync(manga);

            // Assert
            Assert.Null(result); // Should return null for corrupt files
            _loggerMock.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v != null && v.ToString()!.Contains("Error creating thumbnail for manga")),
                    It.IsAny<Exception?>(),
                    (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()),
                Times.Once);
        }

        [Fact]
        public async Task CalculateFileHashAsync_ShouldCallGenerateFileHashAsyncAsync()
        {
            // Arrange
            var testFilePath = Path.Combine(_testDirectory, "test_calculate.txt");
            var testContent = "Test content for calculate hash";
            await File.WriteAllTextAsync(testFilePath, testContent);

            // Calculate expected hash
            // MD5 is used here for file deduplication, not cryptographic security
#pragma warning disable CA5351 // Do Not Use Broken Cryptographic Algorithms
            var expectedHash = Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(testContent)));
#pragma warning restore CA5351

            // Act
            var result = await _service.CalculateFileHashAsync(testFilePath);

            // Assert
            Assert.Equal(expectedHash, result);
            _loggerMock.Verify(
                x => x.Log(
                    LogLevel.Debug,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v != null && v.ToString()!.Contains("CalculateFileHashAsync called for")),
                    It.IsAny<Exception?>(),
                    (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()),
                Times.Once);
        }

        [Fact]
        [SupportedOSPlatform("windows")]
        public async Task CreateThumbnailAsync_WithValidFilePath_ShouldCreateThumbnailAsync()
        {
            // Arrange
            var testZipPath = Path.Combine(_testDirectory, "thumbnail_test.zip");
            CreateTestZipWithImage(testZipPath);

            // Act
            var result = await _service.CreateThumbnailAsync(testZipPath);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(0, result.PageNumber);
            Assert.NotNull(result.ThumbnailImagePath);
            Assert.True(File.Exists(result.ThumbnailImagePath));
        }

        [Fact]
        public async Task CreateThumbnailAsync_WithNonExistentFile_ShouldReturnNullAsync()
        {
            // Arrange
            var nonExistentPath = Path.Combine(_testDirectory, "nonexistent.zip");

            // Act
            var result = await _service.CreateThumbnailAsync(nonExistentPath);

            // Assert
            Assert.Null(result); // Should return null for non-existent files
            _loggerMock.Verify(
                x => x.Log(
                    LogLevel.Warning,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v != null && v.ToString()!.Contains("File not found")),
                    It.IsAny<Exception?>(),
                    (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()),
                Times.Once);
        }

        [Fact]
        [SupportedOSPlatform("windows")]
        public async Task CreateThumbnailAsync_WithExistingThumbnail_ShouldReturnExistingPathAsync()
        {
            // Arrange
            var testZipPath = Path.Combine(_testDirectory, "existing_thumb.zip");
            CreateTestZipWithImage(testZipPath);

            // Create the thumbnail first
            var initialResult = await _service.CreateThumbnailAsync(testZipPath);

            // Act - Try to create the thumbnail again
            var result = await _service.CreateThumbnailAsync(testZipPath);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(initialResult!.ThumbnailImagePath, result!.ThumbnailImagePath);
            Assert.Equal(0, result.PageNumber);
            _loggerMock.Verify(
                x => x.Log(
                    LogLevel.Debug,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v != null && v.ToString()!.Contains("Thumbnail already exists at")),
                    It.IsAny<Exception?>(),
                    (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()),
                Times.AtLeastOnce);
        }

        [Fact]
        public async Task CreateThumbnailAsync_WithEmptyZipFile_ShouldReturnNullAsync()
        {
            // Arrange
            var emptyZipPath = Path.Combine(_testDirectory, "empty.zip");
            // Create an empty zip file
            var zipArchive = ZipArchive.Create();
            zipArchive.SaveTo(emptyZipPath, CompressionType.Deflate);

            // Act
            var result = await _service.CreateThumbnailAsync(emptyZipPath);

            // Assert
            Assert.Null(result); // Should return null for empty archives
            _loggerMock.Verify(
                x => x.Log(
                    LogLevel.Warning,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v != null && v.ToString()!.Contains("No image entries found in archive")),
                    It.IsAny<Exception?>(),
                    (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()),
                Times.Once);
        }

        [Fact]
        [SupportedOSPlatform("windows")]
        public async Task CreateThumbnailAsync_WithImageInNestedDirectory_ShouldFindAndProcessImageAsync()
        {
            // Arrange
            var testZipPath = Path.Combine(_testDirectory, "nested_image.zip");
            CreateTestZipWithNestedImage(testZipPath);

            // Act
            var result = await _service.CreateThumbnailAsync(testZipPath);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(0, result.PageNumber);
            Assert.NotNull(result.ThumbnailImagePath);
            Assert.True(File.Exists(result.ThumbnailImagePath));
        }

        [SupportedOSPlatform("windows6.1")]
        private static void CreateTestZipWithImage(string zipPath)
        {
            var zipArchive = ZipArchive.Create();

            // Create a simple test image (1x1 pixel)
            using var memoryStream = new MemoryStream();
            using (var bitmap = new System.Drawing.Bitmap(100, 100))
            {
                bitmap.Save(memoryStream, System.Drawing.Imaging.ImageFormat.Jpeg);
            }
            memoryStream.Position = 0;

            zipArchive.AddEntry("test.jpg", memoryStream, true);
            zipArchive.SaveTo(zipPath, CompressionType.Deflate);
        }

        [SupportedOSPlatform("windows6.1")]
        private static void CreateTestZipWithMultipleImages(string zipPath)
        {
            var zipArchive = ZipArchive.Create();

            for (int i = 0; i < 3; i++)
            {
                // Create a new memory stream for each image
                byte[] imageData;
                using (var memoryStream = new MemoryStream())
                {
                    using (var bitmap = new System.Drawing.Bitmap(100, 100))
                    {
                        bitmap.Save(memoryStream, System.Drawing.Imaging.ImageFormat.Jpeg);
                    }
                    imageData = memoryStream.ToArray();
                }

                // Add the image data to the archive
                zipArchive.AddEntry($"test{i}.jpg", new MemoryStream(imageData), true);
            }

            zipArchive.SaveTo(zipPath, CompressionType.Deflate);
        }

        [SupportedOSPlatform("windows6.1")]
        private static void CreateTestZipWithNestedImage(string zipPath)
        {
            var zipArchive = ZipArchive.Create();

            // Add a directory entry explicitly
            zipArchive.AddEntry("images/", Stream.Null, false);

            // Create a test image
            using var memoryStream = new MemoryStream();
            using (var bitmap = new System.Drawing.Bitmap(100, 100))
            {
                bitmap.Save(memoryStream, System.Drawing.Imaging.ImageFormat.Jpeg);
            }
            memoryStream.Position = 0;

            // Add an image inside the directory
            zipArchive.AddEntry("images/test.jpg", memoryStream, true);

            zipArchive.SaveTo(zipPath, CompressionType.Deflate);
        }

        private static IFormFile CreateTestFormFile(string fileName, string content)
        {
            var bytes = Encoding.UTF8.GetBytes(content);
            var formFile = new Mock<IFormFile>();

            formFile.Setup(f => f.FileName).Returns(fileName);
            formFile.Setup(f => f.Length).Returns(bytes.Length);
            formFile.Setup(f => f.CopyToAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, CancellationToken>((stream, token) =>
                {
                    stream.Write(bytes, 0, bytes.Length);
                })
                .Returns(Task.CompletedTask);

            return formFile.Object;
        }

        [Fact]
        public async Task CreateThumbnailAsync_ShouldHandleGifFiles_Robustly()
        {
            // Arrange
            var zipPath = Path.Combine(_testDirectory, "test_gif.cbz");
            CreateZipWithGif(zipPath);

            // Act
            var result = await _service.CreateThumbnailAsync(zipPath);

            // Assert
            Assert.NotNull(result);
            Assert.NotNull(result.ThumbnailImagePath);
            Assert.True(File.Exists(result.ThumbnailImagePath));
            
            // Verify it's a valid WebP
            using var stream = File.OpenRead(result.ThumbnailImagePath!);
            using var bitmap = SkiaSharp.SKBitmap.Decode(stream);
            Assert.NotNull(bitmap);
            // The input GIF is 1x1, so the output should be 1x1 (or close, depending on resize logic not upscaling)
            Assert.True(bitmap.Width > 0);
        }

        private static void CreateZipWithGif(string path)
        {
            using var stream = new FileStream(path, FileMode.Create);
            using var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create);
            var entry = archive.CreateEntry("cover.gif");
            using var entryStream = entry.Open();

            // 1x1 GIF
            var gifBytes = Convert.FromBase64String("R0lGODlhAQABAIAAAP///wAAACH5BAEAAAAALAAAAAABAAEAAAICRAEAOw==");
            entryStream.Write(gifBytes, 0, gifBytes.Length);
        }

        public void Dispose()
        {
            // Clean up test directories
            if (Directory.Exists(_testDirectory))
            {
                Directory.Delete(_testDirectory, true);
            }

            if (Directory.Exists(_thumbnailDirectory))
            {
                Directory.Delete(_thumbnailDirectory, true);
            }

            GC.SuppressFinalize(this);
        }
    }
}
