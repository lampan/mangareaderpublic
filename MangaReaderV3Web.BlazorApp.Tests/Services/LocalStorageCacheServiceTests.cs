using System.Text.Json;
using MangaReaderV3Web.BlazorApp.Client.Services;
using Microsoft.JSInterop;
using Moq;
using Xunit;

namespace MangaReaderV3Web.BlazorApp.Tests.Services;

/// <summary>
/// Tests for LocalStorageCacheService.
/// Note: The BlazorApp version has OperatingSystem.IsBrowser() guards that return early
/// when not running in WASM. These tests verify the non-browser fallback behavior
/// (returns null/empty, doesn't throw) and test the interface contract.
/// </summary>
public class LocalStorageCacheServiceTests
{
    private readonly Mock<IJSRuntime> _mockJsRuntime;
    private readonly LocalStorageCacheService _service;

    public LocalStorageCacheServiceTests()
    {
        _mockJsRuntime = new Mock<IJSRuntime>();
        _service = new LocalStorageCacheService(_mockJsRuntime.Object);
    }

    #region GetAsync Tests (non-browser returns null)

    [Fact]
    public async Task GetAsync_WhenKeyNotFound_ReturnsNull()
    {
        // Act - in non-browser env, returns null immediately
        var result = await _service.GetAsync<TestData>("nonexistent");

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetAsync_WhenNotBrowser_ReturnsNull()
    {
        // Act - OperatingSystem.IsBrowser() is false in tests
        var result = await _service.GetAsync<TestData>("testkey");

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetAsync_DoesNotCallJsRuntime_WhenNotBrowser()
    {
        // Act
        await _service.GetAsync<TestData>("testkey");

        // Assert - JS should never be called since we're not in browser
        _mockJsRuntime.Verify(
            x => x.InvokeAsync<string>("localStorage.getItem", It.IsAny<object[]>()),
            Times.Never);
    }

    #endregion

    #region SetAsync Tests (non-browser is no-op)

    [Fact]
    public async Task SetAsync_DoesNotThrow_WhenNotBrowser()
    {
        // Arrange
        var testData = new TestData { Name = "Test", Value = 42 };

        // Act & Assert - should not throw
        var exception = await Record.ExceptionAsync(() => _service.SetAsync("testkey", testData));
        Assert.Null(exception);
    }

    [Fact]
    public async Task SetAsync_WithExpiry_DoesNotThrow_WhenNotBrowser()
    {
        // Arrange
        var testData = new TestData { Name = "Test", Value = 42 };

        // Act & Assert - should not throw
        var exception = await Record.ExceptionAsync(() => _service.SetAsync("testkey", testData, TimeSpan.FromMinutes(5)));
        Assert.Null(exception);
    }

    [Fact]
    public async Task SetAsync_DoesNotCallJsRuntime_WhenNotBrowser()
    {
        // Arrange
        var testData = new TestData { Name = "Test", Value = 42 };

        // Act
        await _service.SetAsync("testkey", testData);

        // Assert - JS should never be called since we're not in browser
        _mockJsRuntime.Verify(
            x => x.InvokeAsync<object>("localStorage.setItem", It.IsAny<object[]>()),
            Times.Never);
    }

    #endregion

    #region RemoveAsync Tests (non-browser is no-op)

    [Fact]
    public async Task RemoveAsync_DoesNotThrow_WhenNotBrowser()
    {
        // Act & Assert - should not throw
        var exception = await Record.ExceptionAsync(() => _service.RemoveAsync("testkey"));
        Assert.Null(exception);
    }

    [Fact]
    public async Task RemoveAsync_DoesNotCallJsRuntime_WhenNotBrowser()
    {
        // Act
        await _service.RemoveAsync("testkey");

        // Assert - JS should never be called since we're not in browser
        _mockJsRuntime.Verify(
            x => x.InvokeAsync<object>("localStorage.removeItem", It.IsAny<object[]>()),
            Times.Never);
    }

    #endregion

    #region GetKeysAsync Tests (non-browser returns empty)

    [Fact]
    public async Task GetKeysAsync_ReturnsEmptyList_WhenNotBrowser()
    {
        // Act
        var result = await _service.GetKeysAsync("prefix_");

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetKeysAsync_DoesNotCallJsRuntime_WhenNotBrowser()
    {
        // Act
        await _service.GetKeysAsync("prefix_");

        // Assert - JS should never be called since we're not in browser
        _mockJsRuntime.Verify(
            x => x.InvokeAsync<List<string>>("eval", It.IsAny<object[]>()),
            Times.Never);
    }

    #endregion

    #region TrimKeysAsync Tests (non-browser is no-op)

    [Fact]
    public async Task TrimKeysAsync_DoesNotThrow_WhenNotBrowser()
    {
        // Act & Assert - should not throw
        var exception = await Record.ExceptionAsync(() => _service.TrimKeysAsync("prefix_", 5));
        Assert.Null(exception);
    }

    #endregion

    #region Interface Contract Tests

    [Fact]
    public void Service_ImplementsILocalStorageCacheService()
    {
        // Assert
        Assert.IsAssignableFrom<ILocalStorageCacheService>(_service);
    }

    [Fact]
    public void Service_CanBeConstructed()
    {
        // Assert
        Assert.NotNull(_service);
    }

    #endregion

    private sealed class TestData
    {
        public string Name { get; set; } = "";
        public int Value { get; set; }
    }
}
