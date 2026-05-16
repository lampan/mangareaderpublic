using MangaReaderAPI.Extensions;
using Microsoft.Extensions.Configuration;

namespace Test.Extensions
{
    public class CorsSecurityExtensionsTests
    {
        [Fact]
        public void GetAllowedMethods_WithoutConfig_ShouldReturnSecureDefaults()
        {
            // Arrange
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>())
                .Build();

            // Act
            var methods = CorsSecurityExtensions.GetAllowedMethods(configuration);

            // Assert
            Assert.Equal(["GET", "POST", "PUT", "DELETE", "OPTIONS"], methods);
        }

        [Fact]
        public void GetAllowedHeaders_WithConfig_ShouldReturnConfiguredHeaders()
        {
            // Arrange
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["CORS:AllowedHeaders:0"] = "Content-Type",
                    ["CORS:AllowedHeaders:1"] = "Authorization",
                    ["CORS:AllowedHeaders:2"] = "X-Request-ID"
                })
                .Build();

            // Act
            var headers = CorsSecurityExtensions.GetAllowedHeaders(configuration);

            // Assert
            Assert.Equal(["Content-Type", "Authorization", "X-Request-ID"], headers);
        }
    }
}
