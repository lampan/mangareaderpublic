using System.Text.Json;
using MangaReaderV3Web.Services;
using Microsoft.JSInterop;
using Moq;
using Xunit;

namespace MangaReaderV3Web.UnitTests.Services;

public class LocalStorageCacheServiceTests
{
    private readonly Mock<IJSRuntime> _mockJsRuntime;
    private readonly LocalStorageCacheService _service;

    public LocalStorageCacheServiceTests()
    {
        _mockJsRuntime = new Mock<IJSRuntime>();
        _service = new LocalStorageCacheService(_mockJsRuntime.Object);
    }

    #region GetAsync Tests

    [Fact]
    public async Task GetAsync_WhenKeyNotFound_ReturnsNull()
    {
        // Arrange
        _mockJsRuntime
            .Setup(x => x.InvokeAsync<string>("localStorage.getItem", It.IsAny<object[]>()))
            .ReturnsAsync((string?)null);

        // Act
        var result = await _service.GetAsync<TestData>("nonexistent");

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetAsync_WhenValidData_ReturnsData()
    {
        // Arrange
        var testData = new TestData { Name = "Test", Value = 42 };
        var wrapper = new { data = testData, cachedAt = DateTime.UtcNow, expiresAt = (DateTime?)null };
        var json = JsonSerializer.Serialize(wrapper, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        _mockJsRuntime
            .Setup(x => x.InvokeAsync<string>("localStorage.getItem", It.IsAny<object[]>()))
            .ReturnsAsync(json);

        // Act
        var result = await _service.GetAsync<TestData>("testkey");

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Test", result.Name);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public async Task GetAsync_WhenExpired_ReturnsNullAndRemoves()
    {
        // Arrange
        var testData = new TestData { Name = "Test", Value = 42 };
        var wrapper = new { data = testData, cachedAt = DateTime.UtcNow.AddMinutes(-10), expiresAt = DateTime.UtcNow.AddMinutes(-5) };
        var json = JsonSerializer.Serialize(wrapper, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        _mockJsRuntime
            .Setup(x => x.InvokeAsync<string>("localStorage.getItem", It.IsAny<object[]>()))
            .ReturnsAsync(json);

        // Act
        var result = await _service.GetAsync<TestData>("testkey");

        // Assert
        Assert.Null(result);
        _mockJsRuntime.Verify(
            x => x.InvokeAsync<object>("localStorage.removeItem", It.Is<object[]>(args => args[0].ToString() == "testkey")),
            Times.Once);
    }

    [Fact]
    public async Task GetAsync_WhenJsException_ReturnsNull()
    {
        // Arrange
        _mockJsRuntime
            .Setup(x => x.InvokeAsync<string>("localStorage.getItem", It.IsAny<object[]>()))
            .ThrowsAsync(new JSException("JS error"));

        // Act
        var result = await _service.GetAsync<TestData>("testkey");

        // Assert
        Assert.Null(result);
    }

    #endregion

    #region SetAsync Tests

    [Fact]
    public async Task SetAsync_CallsLocalStorageSetItem()
    {
        // Arrange
        var testData = new TestData { Name = "Test", Value = 42 };

        // Act
        await _service.SetAsync("testkey", testData);

        // Assert
        _mockJsRuntime.Verify(
            x => x.InvokeAsync<object>("localStorage.setItem", It.Is<object[]>(args =>
                args[0].ToString() == "testkey" &&
                args[1].ToString()!.Contains("\"name\":\"Test\""))),
            Times.Once);
    }

    [Fact]
    public async Task SetAsync_WithExpiry_IncludesExpiryInWrapper()
    {
        // Arrange
        var testData = new TestData { Name = "Test", Value = 42 };
        string? savedJson = null;

        _mockJsRuntime
            .Setup(x => x.InvokeAsync<object>("localStorage.setItem", It.IsAny<object[]>()))
            .Callback<string, object[]>((method, args) => savedJson = args[1].ToString())
            .ReturnsAsync((object?)null);

        // Act
        await _service.SetAsync("testkey", testData, TimeSpan.FromMinutes(5));

        // Assert
        Assert.NotNull(savedJson);
        Assert.Contains("expiresAt", savedJson);
    }

    [Fact]
    public async Task SetAsync_WhenJsException_DoesNotThrow()
    {
        // Arrange
        var testData = new TestData { Name = "Test", Value = 42 };
        _mockJsRuntime
            .Setup(x => x.InvokeAsync<object>("localStorage.setItem", It.IsAny<object[]>()))
            .ThrowsAsync(new JSException("JS error"));

        // Act & Assert - should not throw
        var exception = await Record.ExceptionAsync(() => _service.SetAsync("testkey", testData));
        Assert.Null(exception);
    }

    #endregion

    #region RemoveAsync Tests

    [Fact]
    public async Task RemoveAsync_CallsLocalStorageRemoveItem()
    {
        // Act
        await _service.RemoveAsync("testkey");

        // Assert
        _mockJsRuntime.Verify(
            x => x.InvokeAsync<object>("localStorage.removeItem", It.Is<object[]>(args => args[0].ToString() == "testkey")),
            Times.Once);
    }

    [Fact]
    public async Task RemoveAsync_WhenJsException_DoesNotThrow()
    {
        // Arrange
        _mockJsRuntime
            .Setup(x => x.InvokeAsync<object>("localStorage.removeItem", It.IsAny<object[]>()))
            .ThrowsAsync(new JSException("JS error"));

        // Act & Assert - should not throw
        var exception = await Record.ExceptionAsync(() => _service.RemoveAsync("testkey"));
        Assert.Null(exception);
    }

    #endregion

    #region GetKeysAsync Tests

    [Fact]
    public async Task GetKeysAsync_ReturnsKeysWithPrefix()
    {
        // Arrange
        var keys = new List<string> { "prefix_key1", "prefix_key2" };
        _mockJsRuntime
            .Setup(x => x.InvokeAsync<List<string>>("eval", It.IsAny<object[]>()))
            .ReturnsAsync(keys);

        // Act
        var result = await _service.GetKeysAsync("prefix_");

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Contains("prefix_key1", result);
        Assert.Contains("prefix_key2", result);
    }

    [Fact]
    public async Task GetKeysAsync_WhenJsException_ReturnsEmptyList()
    {
        // Arrange
        _mockJsRuntime
            .Setup(x => x.InvokeAsync<List<string>>("eval", It.IsAny<object[]>()))
            .ThrowsAsync(new JSException("JS error"));

        // Act
        var result = await _service.GetKeysAsync("prefix_");

        // Assert
        Assert.Empty(result);
    }

    #endregion

    private class TestData
    {
        public string Name { get; set; } = "";
        public int Value { get; set; }
    }
}
