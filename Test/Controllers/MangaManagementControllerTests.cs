using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Controllers;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MassTransit;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using MangaReaderAPI.Data.Messaging.Contracts;

namespace Test.Controllers
{
    public class MangaManagementControllerTests
    {
        private readonly Mock<IMangaFileScanner> _mockScanner;
        private readonly Mock<ILogger<MangaManagementController>> _mockLogger;
        private readonly Mock<IPublishEndpoint> _mockPublishEndpoint;
        private readonly MangaManagementController _controller;

        public MangaManagementControllerTests()
        {
            _mockScanner = new Mock<IMangaFileScanner>();
            _mockLogger = new Mock<ILogger<MangaManagementController>>();
            _mockPublishEndpoint = new Mock<IPublishEndpoint>();
            _controller = new MangaManagementController(_mockScanner.Object, _mockLogger.Object, _mockPublishEndpoint.Object);

            // Setup HttpContext for RequestAborted
            var httpContext = new DefaultHttpContext();
            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            };
        }

        [Fact]
        public async Task AddMangaFile_WithValidRequest_ReturnsOk()
        {
            // Arrange
            var request = new MangaFileRequest { FilePath = @"C:\Test\Manga.cbz" };
            var manga = new Manga { MangaId = 1, Title = "Test Manga", FilePath = request.FilePath };

            // Mock System.IO.File.Exists - wait, we can't easily mock static methods without a wrapper or library like System.IO.Abstractions.
            // However, the controller checks System.IO.File.Exists(request.FilePath).
            // This is a problem for unit testing if the file doesn't exist on the test runner.
            // I should have wrapped the file system check or simply allowed the Service to handle it.
            // BUT, for now, let's assume the controller does the check.

            // To make this testable without creating real files, I really should have used IFileProcessingHelper or similar if it had FileExists.
            // Or I can just create a temporary file for the test.

            // Actually, let's create a temp file to satisfy the check.
            var tempFile = System.IO.Path.GetTempFileName();
            request.FilePath = tempFile;

            try
            {
                _mockScanner
                    .Setup(s => s.ProcessMangaFileAsync(request.FilePath, false, false, null, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(manga);

                // Act
                var result = await _controller.AddMangaFile(request);

                // Assert
                result.Should().BeOfType<OkObjectResult>();
                var okResult = (OkObjectResult)result;
                dynamic value = okResult.Value!;
                // Using dynamic to access anonymous type properties, or reflection
                // Asserting property existence
                var valType = value.GetType();
                ((int)valType.GetProperty("MangaId")!.GetValue(value, null)!).Should().Be(1);
            }
            finally
            {
                if (System.IO.File.Exists(tempFile))
                    System.IO.File.Delete(tempFile);
            }
        }

        [Fact]
        public async Task AddMangaFile_WithMissingFile_ReturnsNotFound()
        {
            // Arrange
            var request = new MangaFileRequest { FilePath = @"C:\NonExistent\File.cbz" };

            // Act
            var result = await _controller.AddMangaFile(request);

            // Assert
            result.Should().BeOfType<NotFoundObjectResult>();
        }

        [Fact]
        public async Task ScanDirectory_WithValidRequest_ReturnsOk()
        {
            // Arrange
            var tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.IO.Path.GetRandomFileName());
            System.IO.Directory.CreateDirectory(tempDir);
            var request = new MangaDirectoryRequest { DirectoryPath = tempDir };

            try
            {
                // Act
                var result = await _controller.ScanDirectory(request);

                // Assert
                result.Should().BeOfType<OkObjectResult>();
                var okResult = (OkObjectResult)result;
                var value = okResult.Value!;

                var valType = value.GetType();
                ((string)valType.GetProperty("Message")!.GetValue(value, null)!).Should().Be("Directory scan enqueued");

                _mockPublishEndpoint.Verify(p => p.Publish<IScanDirectoryJob>(
                    It.Is<object>(o => o.GetType().GetProperty("DirectoryPath")!.GetValue(o, null)!.ToString() == request.DirectoryPath),
                    It.IsAny<CancellationToken>()), Times.Once);
            }
            finally
            {
                if (System.IO.Directory.Exists(tempDir))
                    System.IO.Directory.Delete(tempDir);
            }
        }
    }
}