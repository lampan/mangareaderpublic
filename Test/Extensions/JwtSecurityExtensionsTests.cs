using MangaReaderAPI.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;

namespace Test.Extensions
{
    public class JwtSecurityExtensionsTests
    {
        [Fact]
        public void ShouldRequireHttpsMetadata_InProductionNonTest_ShouldReturnTrue()
        {
            // Arrange
            var environment = new Mock<IHostEnvironment>();
            environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

            // Act
            var result = JwtSecurityExtensions.ShouldRequireHttpsMetadata(environment.Object, isTestEnvironment: false);

            // Assert
            Assert.True(result);
        }

        [Fact]
        public void ShouldRequireHttpsMetadata_InDevelopmentOrTest_ShouldReturnFalse()
        {
            // Arrange
            var developmentEnvironment = new Mock<IHostEnvironment>();
            developmentEnvironment.SetupGet(e => e.EnvironmentName).Returns(Environments.Development);

            var productionEnvironment = new Mock<IHostEnvironment>();
            productionEnvironment.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

            // Act
            var devResult = JwtSecurityExtensions.ShouldRequireHttpsMetadata(developmentEnvironment.Object, isTestEnvironment: false);
            var testResult = JwtSecurityExtensions.ShouldRequireHttpsMetadata(productionEnvironment.Object, isTestEnvironment: true);

            // Assert
            Assert.False(devResult);
            Assert.False(testResult);
        }
    }
}
