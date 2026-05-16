using MangaReaderAPI.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using System.Net;
using System.Security.Claims;

namespace Test.Controllers
{
    public class TypeScriptClientControllerTests
    {
        [Fact]
        public void ResolveTrustedSwaggerUrl_ShouldPreferExplicitSwaggerUrl()
        {
            // Arrange
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["TypeScriptClient:SwaggerUrl"] = "https://api.example.com/api-docs/v1/swagger.json",
                    ["JWT:ValidIssuer"] = "https://issuer.example.com"
                })
                .Build();

            // Act
            var result = TypeScriptClientController.ResolveTrustedSwaggerUrl(config);

            // Assert
            Assert.Equal("https://api.example.com/api-docs/v1/swagger.json", result);
        }

        [Fact]
        public void ResolveTrustedSwaggerUrl_ShouldReturnNull_WhenNoTrustedUrlConfigured()
        {
            // Arrange
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["TypeScriptClient:SwaggerUrl"] = "file:///tmp/swagger.json",
                    ["TypeScriptClient:BaseUrl"] = "javascript:alert(1)"
                })
                .Build();

            // Act
            var result = TypeScriptClientController.ResolveTrustedSwaggerUrl(config);

            // Assert
            Assert.Null(result);
        }

        [Fact]
        public async Task RegenerateTypeScriptClient_FirstCall_ShouldNotBeRateLimited()
        {
            // Arrange
            var cache = new MemoryCache(new MemoryCacheOptions());
            var webRoot = Path.Combine(Path.GetTempPath(), $"ts_client_test_{Guid.NewGuid():N}");
            Directory.CreateDirectory(webRoot);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["TypeScriptClient:SwaggerUrl"] = "http://127.0.0.1:1/api-docs/v1/swagger.json",
                    ["TypeScriptClient:RegenerateCooldownSeconds"] = "60"
                })
                .Build();

            var envMock = new Mock<IWebHostEnvironment>();
            envMock.SetupGet(e => e.WebRootPath).Returns(webRoot);

            var loggerMock = new Mock<ILogger<TypeScriptClientController>>();

            var controller = new TypeScriptClientController(
                envMock.Object,
                loggerMock.Object,
                config,
                cache);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.Name, "admin-user")
                    ], "TestAuth")),
                    Connection = { RemoteIpAddress = IPAddress.Parse("127.0.0.1") }
                }
            };

            // Act
            var result = await controller.RegenerateTypeScriptClient();

            // Assert
            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.NotEqual(StatusCodes.Status429TooManyRequests, objectResult.StatusCode);
        }

        [Fact]
        public async Task RegenerateTypeScriptClient_SecondImmediateCall_ShouldReturnTooManyRequests()
        {
            // Arrange
            var cache = new MemoryCache(new MemoryCacheOptions());
            var webRoot = Path.Combine(Path.GetTempPath(), $"ts_client_test_{Guid.NewGuid():N}");
            Directory.CreateDirectory(webRoot);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["TypeScriptClient:SwaggerUrl"] = "http://127.0.0.1:1/api-docs/v1/swagger.json",
                    ["TypeScriptClient:RegenerateCooldownSeconds"] = "60"
                })
                .Build();

            var envMock = new Mock<IWebHostEnvironment>();
            envMock.SetupGet(e => e.WebRootPath).Returns(webRoot);

            var loggerMock = new Mock<ILogger<TypeScriptClientController>>();

            var controller = new TypeScriptClientController(
                envMock.Object,
                loggerMock.Object,
                config,
                cache);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.Name, "admin-user")
                    ], "TestAuth")),
                    Connection = { RemoteIpAddress = IPAddress.Parse("127.0.0.1") }
                }
            };

            // Act
            _ = await controller.RegenerateTypeScriptClient();
            var second = await controller.RegenerateTypeScriptClient();

            // Assert
            var secondResult = Assert.IsType<ObjectResult>(second);
            Assert.Equal(StatusCodes.Status429TooManyRequests, secondResult.StatusCode);
            Assert.True(controller.Response.Headers.ContainsKey("Retry-After"));
        }
    }
}
