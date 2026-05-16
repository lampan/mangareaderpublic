using System.Security.Claims;
using FluentAssertions;
using MangaReaderAPI.Controllers;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Test.Controllers;

[Trait("Category", "Controllers")]
public class BackupControllerTests : IDisposable
{
    private readonly Mock<IBackupService> _mockBackupService;
    private readonly Mock<IConfiguration> _mockConfiguration;
    private readonly Mock<ILogger<BackupController>> _mockLogger;
    private readonly Mock<IPublishEndpoint> _mockPublishEndpoint;
    private readonly Mock<IPendingJobService> _mockPendingJobService;
    private readonly BackupController _controller;
    private readonly string _tempBackupDir;

    public BackupControllerTests()
    {
        _mockBackupService = new Mock<IBackupService>();
        _mockConfiguration = new Mock<IConfiguration>();
        _mockLogger = new Mock<ILogger<BackupController>>();
        _mockPublishEndpoint = new Mock<IPublishEndpoint>();
        _mockPendingJobService = new Mock<IPendingJobService>();

        // Create temp backup directory for tests
        _tempBackupDir = Path.Combine(Path.GetTempPath(), $"backup_ctrl_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempBackupDir);

        // Setup configuration mock for GetValue<string> extension method
        var configSection = new Mock<IConfigurationSection>();
        configSection.Setup(s => s.Value).Returns(_tempBackupDir);
        _mockConfiguration.Setup(c => c.GetSection("BackupSettings:Directory")).Returns(configSection.Object);

        _controller = new BackupController(
            _mockBackupService.Object,
            _mockConfiguration.Object,
            _mockLogger.Object,
            _mockPublishEndpoint.Object,
            _mockPendingJobService.Object);

        // Setup ControllerContext with HttpContext so User is not null
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "TestAdmin"),
            new Claim(ClaimTypes.Role, "Admin")
        ], "TestAuth"));

        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = user }
        };
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempBackupDir))
        {
            try { Directory.Delete(_tempBackupDir, true); } catch { }
        }
        GC.SuppressFinalize(this);
    }

    #region CreateBackup Tests

    [Fact]
    public async Task CreateBackup_ShouldReturnAccepted_WhenJobQueued()
    {
        // Arrange
        _mockPendingJobService
            .Setup(s => s.TryAddPendingJobAsync(It.IsAny<string>(), It.IsAny<string>(), null))
            .ReturnsAsync(true);

        // Act
        var result = await _controller.CreateBackup();

        // Assert
        var acceptedResult = result.Should().BeOfType<AcceptedResult>().Subject;
        var value = acceptedResult.Value;
        // Check dynamic/anonymous object properties via reflection or dynamic
        var message = (string?)value?.GetType().GetProperty("Message")?.GetValue(value);
        var jobId = (string?)value?.GetType().GetProperty("JobId")?.GetValue(value);

        message.Should().Be("Backup creation queued");
        jobId.Should().NotBeNullOrEmpty();

        // Verify job registration and publishing
        _mockPendingJobService.Verify(s => s.TryAddPendingJobAsync("CreateBackup", jobId!, null), Times.Once);
        _mockPublishEndpoint.Verify(p => p.Publish<ICreateBackupJob>(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateBackup_ShouldReturn500_WhenQueueFails()
    {
        // Arrange
        _mockPendingJobService
            .Setup(s => s.TryAddPendingJobAsync(It.IsAny<string>(), It.IsAny<string>(), null))
            .ThrowsAsync(new Exception("Queue failed"));

        // Act
        var result = await _controller.CreateBackup();

        // Assert
        var statusResult = result.Should().BeOfType<ObjectResult>().Subject;
        statusResult.StatusCode.Should().Be(500);
        var response = statusResult.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        response.ErrorCode.Should().Be("BackupQueueFailed");
    }

    #endregion

    #region RestoreBackup Tests

    [Fact]
    public async Task RestoreBackup_ShouldReturnAccepted_WhenJobQueued()
    {
        // Arrange
        var request = new RestoreBackupRequest { FilePath = "/path/to/backup.json" };
        _mockPendingJobService
            .Setup(s => s.TryAddPendingJobAsync(It.IsAny<string>(), It.IsAny<string>(), null))
            .ReturnsAsync(true);

        // Act
        var result = await _controller.RestoreBackup(request);

        // Assert
        var acceptedResult = result.Should().BeOfType<AcceptedResult>().Subject;
        var value = acceptedResult.Value;
        var message = (string?)value?.GetType().GetProperty("Message")?.GetValue(value);
        var jobId = (string?)value?.GetType().GetProperty("JobId")?.GetValue(value);

        message.Should().Be("Backup restore queued");
        jobId.Should().NotBeNullOrEmpty();

        _mockPendingJobService.Verify(s => s.TryAddPendingJobAsync("RestoreBackup", jobId!, null), Times.Once);
        _mockPublishEndpoint.Verify(p => p.Publish<IRestoreBackupJob>(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RestoreBackup_ShouldReturn400_WhenFilePathMissing()
    {
        // Arrange
        var request = new RestoreBackupRequest { FilePath = null };

        // Act
        var result = await _controller.RestoreBackup(request);

        // Assert
        var badRequest = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        var response = badRequest.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        response.ErrorCode.Should().Be("InvalidRequest");
    }

    [Fact]
    public async Task RestoreBackup_ShouldReturn500_WhenQueueFails()
    {
        // Arrange
        var request = new RestoreBackupRequest { FilePath = "/path/to/backup.json" };
        _mockPendingJobService
            .Setup(s => s.TryAddPendingJobAsync(It.IsAny<string>(), It.IsAny<string>(), null))
            .ThrowsAsync(new Exception("Queue failed"));

        // Act
        var result = await _controller.RestoreBackup(request);

        // Assert
        var statusResult = result.Should().BeOfType<ObjectResult>().Subject;
        statusResult.StatusCode.Should().Be(500);
        var response = statusResult.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        // The controller wraps exception in ApiErrorResponse with message from exception
        response.Message.Should().Contain("Queue failed");
    }

    #endregion

    #region ImportOldBackup Tests

    [Fact]
    public async Task ImportOldBackup_ShouldReturnAccepted_WhenJobQueued()
    {
        // Arrange
        var request = new RestoreBackupRequest { FilePath = "/path/to/old_backup.json" };
        _mockPendingJobService
            .Setup(s => s.TryAddPendingJobAsync(It.IsAny<string>(), It.IsAny<string>(), null))
            .ReturnsAsync(true);

        // Act
        var result = await _controller.ImportOldBackup(request);

        // Assert
        var acceptedResult = result.Should().BeOfType<AcceptedResult>().Subject;
        var value = acceptedResult.Value;
        var message = (string?)value?.GetType().GetProperty("Message")?.GetValue(value);
        var jobId = (string?)value?.GetType().GetProperty("JobId")?.GetValue(value);

        message.Should().Be("Old backup import queued");
        jobId.Should().NotBeNullOrEmpty();

        _mockPendingJobService.Verify(s => s.TryAddPendingJobAsync("ImportOldBackup", jobId!, null), Times.Once);
        _mockPublishEndpoint.Verify(p => p.Publish<IImportOldBackupJob>(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportOldBackup_ShouldReturn400_WhenFilePathMissing()
    {
        // Arrange
        var request = new RestoreBackupRequest { FilePath = "" };

        // Act
        var result = await _controller.ImportOldBackup(request);

        // Assert
        var badRequest = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        var response = badRequest.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        response.ErrorCode.Should().Be("InvalidRequest");
    }

    [Fact]
    public async Task ImportOldBackup_ShouldReturn500_WhenQueueFails()
    {
        // Arrange
        var request = new RestoreBackupRequest { FilePath = "/path/to/invalid.json" };
        _mockPendingJobService
            .Setup(s => s.TryAddPendingJobAsync(It.IsAny<string>(), It.IsAny<string>(), null))
            .ThrowsAsync(new Exception("Queue failed"));

        // Act
        var result = await _controller.ImportOldBackup(request);

        // Assert
        var statusResult = result.Should().BeOfType<ObjectResult>().Subject;
        statusResult.StatusCode.Should().Be(500);
        var response = statusResult.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        // The controller wraps exception in ApiErrorResponse with message from exception
        response.Message.Should().Contain("Queue failed");
    }

    #endregion

    #region UploadTempBackup Tests

    [Fact]
    public async Task UploadTempBackup_ShouldReturn400_WhenNoFileProvided()
    {
        // Act
        var result = await _controller.UploadTempBackup(null!);

        // Assert
        var badRequest = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        var response = badRequest.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        response.ErrorCode.Should().Be("InvalidFile");
    }

    [Fact]
    public async Task UploadTempBackup_ShouldReturn400_WhenFileNotJson()
    {
        // Arrange
        var mockFile = new Mock<IFormFile>();
        mockFile.Setup(f => f.FileName).Returns("test.txt");
        mockFile.Setup(f => f.Length).Returns(100);

        // Act
        var result = await _controller.UploadTempBackup(mockFile.Object);

        // Assert
        var badRequest = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        var response = badRequest.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        response.ErrorCode.Should().Be("InvalidFileType");
        response.Message.Should().Contain("JSON");
    }

    [Fact]
    public async Task UploadTempBackup_ShouldReturnPath_WhenFileUploaded()
    {
        // Arrange
        var content = "{\"archives\":[]}"u8.ToArray();
        var stream = new MemoryStream(content);

        var mockFile = new Mock<IFormFile>();
        mockFile.Setup(f => f.FileName).Returns("backup.json");
        mockFile.Setup(f => f.Length).Returns(content.Length);
        mockFile.Setup(f => f.OpenReadStream()).Returns(stream);
        mockFile.Setup(f => f.CopyToAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .Callback<Stream, CancellationToken>((s, ct) => stream.CopyTo(s));

        // Act
        var result = await _controller.UploadTempBackup(mockFile.Object);

        // Assert
        var okResult = result.Should().BeOfType<OkObjectResult>().Subject;
        var filePath = okResult.Value.Should().BeOfType<string>().Subject;
        filePath.Should().EndWith(".json");
        filePath.Should().Contain("upload_");
    }

    #endregion

    #region DownloadBackup Tests

    [Fact]
    public void DownloadBackup_ShouldReturn400_WhenFilePathMissing()
    {
        // Act
        var result = _controller.DownloadBackup(null!);

        // Assert
        var badRequest = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        var response = badRequest.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        response.ErrorCode.Should().Be("InvalidRequest");
    }

    [Fact]
    public void DownloadBackup_ShouldReturn400_WhenPathOutsideBackupDir()
    {
        // Act
        var result = _controller.DownloadBackup("/etc/passwd");

        // Assert
        var badRequest = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        var response = badRequest.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        response.ErrorCode.Should().Be("InvalidPath");
    }

    [Fact]
    public void DownloadBackup_ShouldReturn400_WhenPathHasPrefixCollision()
    {
        // Arrange: Simulate sibling directory that shares the same prefix (e.g., Backups vs Backups2)
        var siblingDirectory = _tempBackupDir + "2";
        Directory.CreateDirectory(siblingDirectory);
        var siblingFile = Path.Combine(siblingDirectory, "evil.json");
        File.WriteAllText(siblingFile, "{\"evil\":true}");

        // Act
        var result = _controller.DownloadBackup(siblingFile);

        // Assert
        var badRequest = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        var response = badRequest.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        response.ErrorCode.Should().Be("InvalidPath");
    }

    [Fact]
    public void DownloadBackup_ShouldReturn404_WhenFileNotFound()
    {
        // Arrange
        var missingFile = Path.Combine(_tempBackupDir, "nonexistent.json");

        // Act
        var result = _controller.DownloadBackup(missingFile);

        // Assert
        var notFound = result.Should().BeOfType<NotFoundObjectResult>().Subject;
        var response = notFound.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        response.ErrorCode.Should().Be("FileNotFound");
    }

    [Fact]
    public void DownloadBackup_ShouldReturnFile_WhenFileExists()
    {
        // Arrange
        var testFile = Path.Combine(_tempBackupDir, "test_backup.json");
        File.WriteAllText(testFile, "{\"test\":true}");

        // Act
        var result = _controller.DownloadBackup(testFile);

        // Assert
        var fileResult = result.Should().BeOfType<FileStreamResult>().Subject;
        fileResult.ContentType.Should().Be("application/json");
        fileResult.FileDownloadName.Should().Be("test_backup.json");
        // Ensure stream is readable
        fileResult.FileStream.CanRead.Should().BeTrue();
    }

    #endregion
}
