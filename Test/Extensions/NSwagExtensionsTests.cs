using MangaReaderAPI.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Moq;

namespace Test.Extensions
{
    public class NSwagExtensionsTests
    {
        [Fact]
        public void ShouldExposeApiDocs_InDevelopment_ShouldReturnTrue()
        {
            // Arrange
            var environment = new Mock<IHostEnvironment>();
            environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Development);

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>())
                .Build();

            // Act
            var result = NSwagExtensions.ShouldExposeApiDocs(environment.Object, configuration);

            // Assert
            Assert.True(result);
        }

        [Fact]
        public void ShouldExposeApiDocs_InNonDevelopmentWithoutFlag_ShouldReturnFalse()
        {
            // Arrange
            var environment = new Mock<IHostEnvironment>();
            environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AppSettings:ExposeApiDocs"] = "false"
                })
                .Build();

            // Act
            var result = NSwagExtensions.ShouldExposeApiDocs(environment.Object, configuration);

            // Assert
            Assert.False(result);
        }

        [Fact]
        public void ShouldExposeApiDocs_InNonDevelopmentWithFlag_ShouldReturnTrue()
        {
            // Arrange
            var environment = new Mock<IHostEnvironment>();
            environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AppSettings:ExposeApiDocs"] = "true"
                })
                .Build();

            // Act
            var result = NSwagExtensions.ShouldExposeApiDocs(environment.Object, configuration);

            // Assert
            Assert.True(result);
        }
    }
}
