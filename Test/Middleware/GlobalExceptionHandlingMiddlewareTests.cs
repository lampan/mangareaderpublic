using MangaReaderAPI.Middleware;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;

namespace Test.Middleware
{
    public class GlobalExceptionHandlingMiddlewareTests
    {
        [Fact]
        public async Task InvokeAsync_WhenUnhandledExceptionAndResponseNotStarted_WritesJsonError()
        {
            // Arrange
            var logger = new Mock<ILogger<GlobalExceptionHandlingMiddleware>>();
            var env = new Mock<IWebHostEnvironment>();
            env.SetupGet(e => e.EnvironmentName).Returns("Production");

            var middleware = new GlobalExceptionHandlingMiddleware(
                _ => throw new InvalidOperationException("boom"),
                logger.Object,
                env.Object);

            var context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();

            // Act
            await middleware.InvokeAsync(context);

            // Assert
            Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
            Assert.Equal("application/json", context.Response.ContentType);
        }

        [Fact]
        public async Task InvokeAsync_WhenExceptionAfterResponseStarted_ShouldNotThrow()
        {
            // Arrange
            var logger = new Mock<ILogger<GlobalExceptionHandlingMiddleware>>();
            var env = new Mock<IWebHostEnvironment>();
            env.SetupGet(e => e.EnvironmentName).Returns("Production");

            var response = new Mock<HttpResponse>();
            response.SetupGet(r => r.HasStarted).Returns(true);

            var context = new Mock<HttpContext>();
            context.SetupGet(c => c.Response).Returns(response.Object);
            context.SetupGet(c => c.TraceIdentifier).Returns("trace-id");

            var middleware = new GlobalExceptionHandlingMiddleware(
                _ => throw new Exception("boom"),
                logger.Object,
                env.Object);

            // Act
            var exception = await Record.ExceptionAsync(() => middleware.InvokeAsync(context.Object));

            // Assert
            Assert.Null(exception);
            response.VerifySet(r => r.ContentType = It.IsAny<string>(), Times.Never);
            response.VerifySet(r => r.StatusCode = It.IsAny<int>(), Times.Never);
        }
    }
}
