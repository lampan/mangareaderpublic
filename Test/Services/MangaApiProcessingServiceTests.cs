using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaApiProcessingServiceTests
    {
        private readonly Mock<IServiceProvider> _serviceProviderMock;
        private readonly Mock<IServiceScopeFactory> _scopeFactoryMock;
        private readonly Mock<IServiceScope> _scopeMock;
        private readonly Mock<ILogger<MangaApiProcessingService>> _loggerMock;
        private readonly Mock<IMangaApiMetadataService> _metadataServiceMock;
        private readonly MangaApiProcessingService _processingService;

        public MangaApiProcessingServiceTests()
        {
            _serviceProviderMock = new Mock<IServiceProvider>();
            _scopeFactoryMock = new Mock<IServiceScopeFactory>();
            _scopeMock = new Mock<IServiceScope>();
            _loggerMock = new Mock<ILogger<MangaApiProcessingService>>();
            _metadataServiceMock = new Mock<IMangaApiMetadataService>();

            // Setup Service Scope
            _scopeMock.Setup(s => s.ServiceProvider).Returns(_serviceProviderMock.Object);
            _scopeFactoryMock.Setup(f => f.CreateScope()).Returns(_scopeMock.Object);

            _serviceProviderMock
                .Setup(sp => sp.GetService(typeof(IServiceScopeFactory)))
                .Returns(_scopeFactoryMock.Object);

            _serviceProviderMock
                .Setup(sp => sp.GetService(typeof(IMangaApiMetadataService)))
                .Returns(_metadataServiceMock.Object);

            _processingService = new MangaApiProcessingService(
                _serviceProviderMock.Object,
                _loggerMock.Object);
        }

        [Fact]
        public async Task ProcessUnprocessedMangaAsync_ShouldBeDisabled_AndDoNothing()
        {
            // Act
            await _processingService.ProcessUnprocessedMangaAsync(CancellationToken.None);

            // Assert
            // It should NOT try to get unprocessed manga
            _metadataServiceMock.Verify(s => s.GetUnprocessedMangaAsync(It.IsAny<int>()), Times.Never);
            
            // It should NOT try to fetch metadata
            _metadataServiceMock.Verify(s => s.FetchApiMetadataAsync(It.IsAny<Manga>()), Times.Never);
        }
    }
}