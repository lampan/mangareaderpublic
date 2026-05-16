using FluentAssertions;
using MangaReaderAPI.Services;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Test.Services;

public class FileProcessingHelperTests
{
    private readonly FileProcessingHelper _helper;

    public FileProcessingHelperTests()
    {
        var logger = new Mock<ILogger<FileProcessingHelper>>();
        _helper = new FileProcessingHelper(logger.Object);
    }

    [Fact]
    public void NormalizePath_ShouldConvertRelativePathToAbsolutePath()
    {
        // Arrange
        var relative = "ExternalManga/misc/test.zip";

        // Act
        var normalized = _helper.NormalizePath(relative);

        // Assert
        Path.IsPathRooted(normalized).Should().BeTrue();
        normalized.Should().EndWith(Path.Combine("ExternalManga", "misc", "test.zip"));
    }

    [Fact]
    public void NormalizePath_ShouldKeepHttpUrlUnchanged()
    {
        // Arrange
        const string url = "https://example.com/manga/test.zip";

        // Act
        var normalized = _helper.NormalizePath(url);

        // Assert
        normalized.Should().Be(url);
    }
}
