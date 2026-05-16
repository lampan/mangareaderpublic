using FluentAssertions;
using MangaReaderAPI.Utils;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Test.Utils;

/// <summary>
/// Unit tests for TaskExtensions fire-and-forget functionality.
/// </summary>
[Trait("Category", "Unit")]
public class TaskExtensionsTests
{
    [Fact]
    public async Task FireAndForget_WithSuccessfulTask_ShouldComplete()
    {
        // Arrange
        var completed = false;
        var task = Task.Run(() => completed = true);

        // Act
        task.FireAndForget();
        await Task.Delay(100); // Give time for task to complete

        // Assert
        completed.Should().BeTrue();
    }

    [Fact]
    public async Task FireAndForget_WithFailingTask_ShouldNotThrow()
    {
        // Arrange
        var task = Task.Run(() => throw new InvalidOperationException("Test exception"));
        var loggerMock = new Mock<ILogger>();

        // Act - Should not throw
        var exception = Record.Exception(() => task.FireAndForget(loggerMock.Object, "Test context"));

        // Assert
        exception.Should().BeNull();
        await Task.Delay(100); // Give time for task to fail and be caught
    }

    [Fact]
    public async Task FireAndForget_WithFailingTask_ShouldLogWarning()
    {
        // Arrange
        var task = Task.Run(() => throw new InvalidOperationException("Test exception"));
        var loggerMock = new Mock<ILogger>();
        loggerMock.Setup(l => l.IsEnabled(LogLevel.Warning)).Returns(true);

        // Act
        task.FireAndForget(loggerMock.Object, "Test operation");
        await Task.Delay(100); // Give time for task to fail and log

        // Assert - Verify logger was called (LogWarning extension eventually calls Log)
        loggerMock.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => true),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task FireAndForget_WithNullLogger_ShouldNotThrow()
    {
        // Arrange
        var task = Task.Run(() => throw new InvalidOperationException("Test exception"));

        // Act - Should not throw even with null logger
        var exception = Record.Exception(() => task.FireAndForget(null, "Test context"));

        // Assert
        exception.Should().BeNull();
        await Task.Delay(100);
    }

    [Fact]
    public async Task FireAndForget_WithErrorHandler_ShouldInvokeOnFailure()
    {
        // Arrange
        Exception? capturedEx = null;
        var task = Task.Run(() => throw new InvalidOperationException("Test exception"));

        // Act
        task.FireAndForget(ex => capturedEx = ex);
        await Task.Delay(100);

        // Assert
        capturedEx.Should().NotBeNull();
        capturedEx.Should().BeOfType<InvalidOperationException>();
        capturedEx!.Message.Should().Be("Test exception");
    }

    [Fact]
    public async Task FireAndForget_WithErrorHandler_ShouldNotInvokeOnSuccess()
    {
        // Arrange
        Exception? capturedEx = null;
        var task = Task.Run(() => { /* success */ });

        // Act
        task.FireAndForget(ex => capturedEx = ex);
        await Task.Delay(100);

        // Assert
        capturedEx.Should().BeNull();
    }

    [Fact]
    public async Task FireAndForget_WithDelayedTask_ShouldEventuallyComplete()
    {
        // Arrange
        var completed = false;
        var task = Task.Run(async () =>
        {
            await Task.Delay(50);
            completed = true;
        });

        // Act
        task.FireAndForget();

        // Assert - Should not be completed immediately
        completed.Should().BeFalse();

        // Wait and verify it eventually completes
        await Task.Delay(150);
        completed.Should().BeTrue();
    }
}
