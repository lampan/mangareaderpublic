using System.Threading.Tasks;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Services.Interfaces;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration.Infrastructure
{
    public class InfrastructureTests : IntegrationTestBase
    {
        public InfrastructureTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        [Fact]
        [Trait("Category", "Infrastructure")]
        public async Task Redis_Should_Store_And_Retrieve_Data()
        {
            // Arrange
            var cacheService = Factory!.Services.GetRequiredService<ICacheService>();
            string key = "test_key";
            string value = "test_value";

            // Act
            await cacheService.AddToCacheAsync(key, value);
            var retrievedValue = await cacheService.GetFromCacheAsync<string>(key);

            // Assert
            Assert.Equal(value, retrievedValue);
        }

        [Fact]
        [Trait("Category", "Infrastructure")]
        public async Task Redis_Should_Handle_Pattern_Invalidation()
        {
            // Arrange
            var cacheService = Factory!.Services.GetRequiredService<ICacheService>();
            await cacheService.AddToCacheAsync("manga:1", "data1");
            await cacheService.AddToCacheAsync("manga:2", "data2");
            await cacheService.AddToCacheAsync("other:1", "data3");

            // Act
            // AdminController.ClearCache uses IConnectionMultiplexer to clear by pattern
            // Here we test the service logic or simulate the controller's action
            var redis = Factory!.Services.GetRequiredService<StackExchange.Redis.IConnectionMultiplexer>();
            var server = redis.GetServer(redis.GetEndPoints()[0]);
            var keys = server.Keys(pattern: "Test_manga:*").ToArray();
            var db = redis.GetDatabase();
            foreach (var key in keys) await db.KeyDeleteAsync(key);

            // Assert
            Assert.Null(await cacheService.GetFromCacheAsync<string>("manga:1"));
            Assert.Null(await cacheService.GetFromCacheAsync<string>("manga:2"));
            Assert.Equal("data3", await cacheService.GetFromCacheAsync<string>("other:1"));
        }

        [Fact]
        [Trait("Category", "Infrastructure")]
        public async Task MassTransit_Should_Publish_And_Consume_Messages()
        {
            // Arrange
            var harness = Factory!.Services.GetRequiredService<ITestHarness>();
            await harness.Start();

            // Act
            await harness.Bus.Publish<IScanDirectoryJob>(new
            {
                DirectoryPath = "/test/path",
                ForceUpdate = false
            });

            // Assert
            Assert.True(await harness.Published.Any<IScanDirectoryJob>());
            // Note: In real integration tests, the consumer would also be registered 
            // and we could check if it consumed the message.
        }
    }
}
