using System.IO;
using System.Text.Json;
using System.Reflection;
using System.Collections.Concurrent;
using FluentAssertions;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Models;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using MassTransit;
using MangaReaderAPI.Data.Messaging.Contracts;
using Test.Helpers;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaDirectoryWatcherServiceTests : IDisposable
    {
        private readonly ITestOutputHelper _output;
        private readonly Mock<ILogger<MangaDirectoryWatcherService>> _loggerMock;
        private readonly Mock<IServiceScopeFactory> _scopeFactoryMock;
        private readonly Mock<IOptions<MangaDirectoryWatcherOptions>> _optionsMock;
        private readonly Mock<IMangaRepository> _mangaRepositoryMock;
        private readonly Mock<ILogger<MangaFileScanner>> _scannerLoggerMock;
        private readonly Mock<IFileProcessingHelper> _fileProcessingHelperMock;
        private readonly Mock<IBus> _mockBus;
        private readonly Mock<IScanStateService> _scanStateServiceMock;
        private readonly Mock<IPublishEndpoint> _publishEndpointMock;
        private readonly MangaDirectoryWatcherService _service;
        private readonly string _testDirectory;
        private readonly MangaTestDataGenerator _dataGenerator;

        public MangaDirectoryWatcherServiceTests(ITestOutputHelper output)
        {
            _output = output;
            _loggerMock = new Mock<ILogger<MangaDirectoryWatcherService>>();
            _scopeFactoryMock = new Mock<IServiceScopeFactory>();
            _optionsMock = new Mock<IOptions<MangaDirectoryWatcherOptions>>();
            _mangaRepositoryMock = new Mock<IMangaRepository>();
            _scannerLoggerMock = new Mock<ILogger<MangaFileScanner>>();
            _fileProcessingHelperMock = new Mock<IFileProcessingHelper>();
            _mockBus = new Mock<IBus>();
            _scanStateServiceMock = new Mock<IScanStateService>();
            _scanStateServiceMock.Setup(s => s.TryStartScan(It.IsAny<string>())).Returns(true);
            _publishEndpointMock = new Mock<IPublishEndpoint>();
            _dataGenerator = new MangaTestDataGenerator();

            // Create a test directory in the temp folder
            _testDirectory = Path.Combine(Path.GetTempPath(), "MangaReaderTests", Guid.NewGuid().ToString());
            Directory.CreateDirectory(_testDirectory);

            // Set up options
            _optionsMock.Setup(o => o.Value).Returns(new MangaDirectoryWatcherOptions
            {
                Directories = new List<string> { _testDirectory },
                ScanIntervalMinutes = 5,
                ScanOnStartup = true,
                SupportedExtensions = new List<string> { ".zip", ".cbz", ".rar", ".cbr", ".pdf" }
            });

            // Set up scope factory to return a scope with our mocked services
            var scopeMock = new Mock<IServiceScope>();
            var serviceProviderMock = new Mock<IServiceProvider>();

            var fileProcessingServiceMock = new Mock<IFileProcessingService>();
            var mangaMetadataReaderMock = new Mock<IMangaMetadataReader>();
            var archiveServiceMock = new Mock<IArchiveService>();
            var pendingJobServiceMock = new Mock<IPendingJobService>();

            var scanner = new MangaFileScanner(
                _mangaRepositoryMock.Object,
                _scannerLoggerMock.Object,
                _optionsMock.Object,
                fileProcessingServiceMock.Object,
                _fileProcessingHelperMock.Object,
                mangaMetadataReaderMock.Object,
                archiveServiceMock.Object,
                _publishEndpointMock.Object,
                pendingJobServiceMock.Object,
                CreateDefaultConfigMock().Object);

            serviceProviderMock
                .Setup(sp => sp.GetService(typeof(ISystemConfigService)))
                .Returns(CreateDefaultConfigMock().Object);

            serviceProviderMock
                .Setup(sp => sp.GetService(typeof(IMangaFileScanner)))
                .Returns(scanner);

            serviceProviderMock
                .Setup(sp => sp.GetService(typeof(IFileProcessingHelper)))
                .Returns(_fileProcessingHelperMock.Object);

            serviceProviderMock
                .Setup(sp => sp.GetService(typeof(IArchiveService)))
                .Returns(archiveServiceMock.Object);

            scopeMock.Setup(s => s.ServiceProvider).Returns(serviceProviderMock.Object);
            _scopeFactoryMock.Setup(f => f.CreateScope()).Returns(scopeMock.Object);

            // Create service
            _service = new MangaDirectoryWatcherService(
                _loggerMock.Object,
                _scopeFactoryMock.Object,
                _optionsMock.Object,
                _mockBus.Object,
                _scanStateServiceMock.Object);
        }

        [Fact]
        public void Constructor_ShouldInitializeProperties()
        {
            // Act
            _service.Should().NotBeNull();
            _service.GetScanInterval().Should().Be(5);
            _service.GetWatchedDirectories().Should().BeEmpty(); // Directories are added in ExecuteAsync
        }

        [Fact]
        public async Task AddDirectoryAsync_ShouldAddDirectoryToWatchedList()
        {
            // Arrange
            var nonNormalizedPath = _testDirectory.Replace('\\', '/');
            _fileProcessingHelperMock.Setup(h => h.NormalizePath(nonNormalizedPath)).Returns(_testDirectory);

            // Act
            await _service.AddDirectoryAsync(nonNormalizedPath);

            // Assert
            _service.IsWatchingDirectory(nonNormalizedPath).Should().BeTrue();
            _service.GetWatchedDirectories().Should().Contain(_testDirectory);
        }

        [Fact]
        public async Task AddDirectoryAsync_ShouldThrowException_WhenDirectoryDoesNotExist()
        {
            // Arrange
            var nonExistentDirectory = Path.Combine(Path.GetTempPath(), "NonExistentDirectory");

            // Act & Assert
            await Assert.ThrowsAsync<DirectoryNotFoundException>(
                async () => await _service.AddDirectoryAsync(nonExistentDirectory));
        }

        [Fact]
        public async Task RemoveDirectoryAsync_ShouldRemoveDirectoryFromWatchedList()
        {
            // Arrange
            var nonNormalizedPath = _testDirectory.Replace('\\', '/');
            _fileProcessingHelperMock.Setup(h => h.NormalizePath(nonNormalizedPath)).Returns(_testDirectory);

            // Act
            await _service.RemoveDirectoryAsync(nonNormalizedPath);

            // Assert
            _service.IsWatchingDirectory(nonNormalizedPath).Should().BeFalse();
            _service.GetWatchedDirectories().Should().NotContain(_testDirectory);
        }

        [Fact]
        public void SetScanInterval_ShouldUpdateScanInterval()
        {
            // Arrange
            var options = new MangaDirectoryWatcherOptions { ScanIntervalMinutes = 5 };
            _optionsMock.Setup(o => o.Value).Returns(options);

            // Act
            _service.SetScanInterval(10);

            // Assert
            _service.GetScanInterval().Should().Be(10);
        }

        [Fact]
        public void SetScanInterval_ShouldThrowException_WhenIntervalIsLessThanOne()
        {
            // Act & Assert
            Assert.Throws<ArgumentException>(() => _service.SetScanInterval(0));
        }

        [Fact]
        public async Task ScanDirectoryAsync_ShouldCallMangaFileScanner()
        {
            // Arrange
            var nonNormalizedPath = _testDirectory.Replace('\\', '/');
            _fileProcessingHelperMock.Setup(h => h.NormalizePath(nonNormalizedPath)).Returns(_testDirectory);

            // Act
            await _service.ScanDirectoryAsync(nonNormalizedPath);

            // Assert
            _mockBus.Verify(p => p.Publish<IScanDirectoryJob>(
                It.Is<object>(o => Normalize(o.GetType().GetProperty("DirectoryPath").GetValue(o, null).ToString()) == Normalize(_testDirectory)),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ScanDirectoryAsync_ShouldHandleNonExistentDirectory()
        {
            // Arrange
            var nonNormalizedPath = _testDirectory.Replace('\\', '/');
            _fileProcessingHelperMock.Setup(h => h.NormalizePath(nonNormalizedPath)).Returns(_testDirectory);

            // Delete the test directory
            Directory.Delete(_testDirectory);

            // Act
            await _service.ScanDirectoryAsync(nonNormalizedPath);

            // Assert
            // The service now just publishes a message, so we verify that
            _mockBus.Verify(p => p.Publish<IScanDirectoryJob>(
                It.Is<object>(o => Normalize(o.GetType().GetProperty("DirectoryPath").GetValue(o, null).ToString()) == Normalize(_testDirectory)),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public void IsWatchingDirectory_ShouldNormalizePath_BeforeChecking()
        {
            // Arrange
            var nonNormalizedPath = _testDirectory.Replace('\\', '/');
            _fileProcessingHelperMock.Setup(h => h.NormalizePath(nonNormalizedPath)).Returns(_testDirectory);

            // Act
            _service.IsWatchingDirectory(nonNormalizedPath);

            // Assert
            _fileProcessingHelperMock.Verify(h => h.NormalizePath(nonNormalizedPath), Times.Once);
        }

        [Fact]
        public async Task ScanDirectoryAsync_ShouldNormalizePath_BeforeScanning()
        {
            // Arrange
            var nonNormalizedPath = _testDirectory.Replace('\\', '/');
            _fileProcessingHelperMock.Setup(h => h.NormalizePath(nonNormalizedPath)).Returns(_testDirectory);

            // Act
            await _service.ScanDirectoryAsync(nonNormalizedPath);

            // Assert
            _fileProcessingHelperMock.Verify(h => h.NormalizePath(nonNormalizedPath), Times.Once);
        }

        [Fact]
        public async Task ScanDirectoryAsync_ShouldSkip_WhenScanInProgress()
        {
            // Arrange
            var directory = _testDirectory;
            _scanStateServiceMock.Setup(s => s.TryStartScan(It.IsAny<string>())).Returns(false); // Simulate scan in progress
            _fileProcessingHelperMock.Setup(h => h.NormalizePath(It.IsAny<string>())).Returns(directory);

            // Act
            await _service.ScanDirectoryAsync(directory);

            // Assert
            // Should NOT publish a scan job
            _mockBus.Verify(p => p.Publish<IScanDirectoryJob>(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Never);

            // Should have checked if scan is possible
            _scanStateServiceMock.Verify(s => s.TryStartScan(It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task AddDirectoryAsync_ShouldConfigureWatcherWithWildcardFilter()
        {
            // Arrange
            _fileProcessingHelperMock.Setup(h => h.NormalizePath(It.IsAny<string>()))
                .Returns<string>(p => p);

            // Act
            await _service.AddDirectoryAsync(_testDirectory);

            // Assert
            var watchers = GetPrivateField<ConcurrentDictionary<string, FileSystemWatcher>>("_watchers");
            watchers.Should().ContainKey(_testDirectory);
            watchers[_testDirectory].Filter.Should().Be("*");
        }

        [Fact]
        public async Task QueueFileDeletionAsync_ShouldIgnoreUnsupportedExtension()
        {
            // Act
            await InvokePrivateTask("QueueFileDeletionAsync", Path.Combine(_testDirectory, "not-manga.txt"));

            // Assert
            _mockBus.Verify(p => p.Publish<IProcessFileDeletedJob>(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task QueueFileDeletionAsync_ShouldPublishForSupportedExtension()
        {
            // Arrange
            var filePath = Path.Combine(_testDirectory, "chapter.cbz");

            // Act
            await InvokePrivateTask("QueueFileDeletionAsync", filePath);

            // Assert
            _mockBus.Verify(p => p.Publish<IProcessFileDeletedJob>(
                It.Is<object>(o => HasFilePath(o, filePath)),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        private static string Normalize(string path) => path.Replace('\\', '/');

        private static bool HasFilePath(object payload, string expectedFilePath)
        {
            var property = payload.GetType().GetProperty("FilePath");
            if (property == null)
            {
                return false;
            }

            var actualValue = property.GetValue(payload, null) as string;
            if (actualValue == null)
            {
                return false;
            }

            return Normalize(actualValue) == Normalize(expectedFilePath);
        }

        private T GetPrivateField<T>(string fieldName)
        {
            var field = typeof(MangaDirectoryWatcherService).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            field.Should().NotBeNull($"Expected private field '{fieldName}' to exist.");
            return (T)field!.GetValue(_service)!;
        }

        private async Task InvokePrivateTask(string methodName, params object[] args)
        {
            var method = typeof(MangaDirectoryWatcherService).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            method.Should().NotBeNull($"Expected private method '{methodName}' to exist.");
            var result = method!.Invoke(_service, args);
            result.Should().BeAssignableTo<Task>();
            await (Task)result!;
        }

        private static Mock<ISystemConfigService> CreateDefaultConfigMock()
        {
            var mock = new Mock<ISystemConfigService>();
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<int>())).Returns((string _, int def) => def);
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<bool>())).Returns((string _, bool def) => def);
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<string>())).Returns((string _, string def) => def);
            mock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<double>())).Returns((string _, double def) => def);
            return mock;
        }

        public void Dispose()
        {
            // Clean up the test directory
            if (Directory.Exists(_testDirectory))
            {
                Directory.Delete(_testDirectory, true);
            }
        }
    }
}
