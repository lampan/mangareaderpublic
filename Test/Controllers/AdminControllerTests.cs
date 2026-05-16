using MangaReaderAPI.Controllers;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MassTransit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using StackExchange.Redis;
using System.Net;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Xunit;

namespace MangaReaderV3.Tests.Controllers
{
    public class AdminControllerTests : IDisposable
    {
        private readonly Mock<IConnectionMultiplexer> _mockRedis;
        private readonly Mock<IServer> _mockServer;
        private readonly Mock<IDatabase> _mockRedisDb;
        private readonly Mock<IBusControl> _mockBus;
        private readonly Mock<ILogger<AdminController>> _mockLogger;
        private readonly Mock<IRabbitMQService> _mockRabbitMQService;
        private readonly AppDbContext _dbContext;
        private readonly AdminController _controller;

        public AdminControllerTests()
        {
            _mockRedis = new Mock<IConnectionMultiplexer>();
            _mockServer = new Mock<IServer>();
            _mockRedisDb = new Mock<IDatabase>();
            _mockBus = new Mock<IBusControl>();
            _mockLogger = new Mock<ILogger<AdminController>>();
            _mockRabbitMQService = new Mock<IRabbitMQService>();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;
            _dbContext = new AppDbContext(options);

            var endPoint = new DnsEndPoint("localhost", 6379);
            _mockRedis.Setup(r => r.GetEndPoints(It.IsAny<bool>())).Returns(new EndPoint[] { endPoint });
            _mockRedis.Setup(r => r.GetServer(It.IsAny<EndPoint>(), It.IsAny<object>())).Returns(_mockServer.Object);
            _mockRedis.Setup(r => r.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(_mockRedisDb.Object);
            _mockRedis.Setup(r => r.IsConnected).Returns(true);

            _controller = new AdminController(
                _mockRedis.Object,
                _mockBus.Object,
                _dbContext,
                _mockRabbitMQService.Object,
                _mockLogger.Object);
        }

        [Fact]
        public async Task GetSystemHealth_ShouldReturnOk_WithHealthyStatus()
        {
            var memoryInfo = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("used_memory_human", "1.5M")
            };
            var grouping = new Mock<IGrouping<string, KeyValuePair<string, string>>>();
            grouping.Setup(g => g.Key).Returns("Memory");
            grouping.Setup(g => g.GetEnumerator()).Returns(memoryInfo.GetEnumerator());

            _mockServer.Setup(s => s.Info("Memory", It.IsAny<CommandFlags>()))
                .Returns(new IGrouping<string, KeyValuePair<string, string>>[] { grouping.Object });

            _mockRabbitMQService.Setup(s => s.GetNodesAsync()).ReturnsAsync(new List<NodeInfo>
            {
                new NodeInfo { Name = "node1", Running = true }
            });

            var result = await _controller.GetSystemHealth();

            Assert.IsType<OkObjectResult>(result);
        }

        [Fact]
        public async Task GetQueueMetrics_ShouldReturnMetricsFromService()
        {
            var queues = new List<QueueInfo>
            {
                new QueueInfo { Name = "test-queue", Messages = 5, Consumers = 1 }
            };
            _mockRabbitMQService.Setup(s => s.GetQueuesAsync()).ReturnsAsync(queues);

            var result = await _controller.GetQueueMetrics();

            var okResult = Assert.IsType<OkObjectResult>(result);
            var returnedQueues = Assert.IsType<List<QueueInfo>>(okResult.Value);
            Assert.Single(returnedQueues);
            Assert.Equal("test-queue", returnedQueues[0].Name);
        }

        [Fact]
        public void GetCacheKeys_ShouldReturnKeysMatchingPattern()
        {
            var redisKey = new RedisKey("test:key");
            _mockServer.Setup(s => s.Keys(It.IsAny<int>(), "test*", It.IsAny<int>(), It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CommandFlags>()))
                .Returns(new[] { redisKey });

            var result = _controller.GetCacheKeys("test*");

            var okResult = Assert.IsType<OkObjectResult>(result);
            var keys = Assert.IsAssignableFrom<IEnumerable<string>>(okResult.Value);
            Assert.Contains("test:key", keys);
        }

        [Fact]
        public async Task ClearCache_ShouldDeleteKeysMatchingPattern()
        {
            var redisKey = new RedisKey("test:key");
            _mockServer.Setup(s => s.Keys(It.IsAny<int>(), "test*", It.IsAny<int>(), It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CommandFlags>()))
                .Returns(new[] { redisKey });
            _mockRedisDb.Setup(d => d.KeyDeleteAsync(redisKey, It.IsAny<CommandFlags>())).ReturnsAsync(true);

            var result = await _controller.ClearCache("test*");

            Assert.IsType<OkObjectResult>(result);
            _mockRedisDb.Verify(d => d.KeyDeleteAsync(redisKey, It.IsAny<CommandFlags>()), Times.Once);
        }

        [Fact]
        public async Task StopBus_ShouldCallBusStop()
        {
            var result = await _controller.StopBus();

            Assert.IsType<OkObjectResult>(result);
            _mockBus.Verify(b => b.StopAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task StartBus_ShouldCallBusStart()
        {
            var result = await _controller.StartBus();

            Assert.IsType<OkObjectResult>(result);
            _mockBus.Verify(b => b.StartAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        public void Dispose()
        {
            _dbContext.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
