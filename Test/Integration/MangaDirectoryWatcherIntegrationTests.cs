using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Messaging.Consumers;
using MangaReaderV3API.Data.Repositories;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Models;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Serilog;
using Testcontainers.PostgreSql;
using MassTransit;
using MassTransit.Testing;
using Xunit;
using Xunit.Abstractions;
using Test.Helpers;

namespace Test.Integration
{
    [Trait("Category", "Integration")]
    [Collection("PostgreSqlContainer")]
    public class MangaDirectoryWatcherIntegrationTests : IntegrationTestBase
    {
        private string _testDirectory;

        public MangaDirectoryWatcherIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
            // Create a test directory unique for this test class instance
            _testDirectory = Path.Combine(Path.GetTempPath(), "MangaReaderIntegrationTests", Guid.NewGuid().ToString());
            Directory.CreateDirectory(_testDirectory);
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
        }

        public override async Task DisposeAsync()
        {
            await base.DisposeAsync();

            // Clean up test directory
            if (Directory.Exists(_testDirectory))
            {
                try
                {
                    Directory.Delete(_testDirectory, true);
                }
                catch (IOException)
                {
                    // Ignore cleanup errors
                }
            }
        }

        protected override Task SeedDatabase(AppDbContext dbContext)
        {
            // Do not seed any data for these tests as we want to verify the scanner adds it
            return Task.CompletedTask;
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            base.ConfigureServices(services);

            // Re-register MangaDirectoryWatcherService (removed in base)
            services.AddScoped<MangaDirectoryWatcherService>();

            // Remove existing MassTransit services to re-configure with consumers
            var massTransitDescriptors = services.Where(d => d.ServiceType.Namespace?.Contains("MassTransit") == true).ToList();
            foreach (var d in massTransitDescriptors) services.Remove(d);

            services.AddMassTransitTestHarness(x =>
            {
                x.AddConsumer<ScanDirectoryConsumer>();
                x.AddConsumer<ProcessMangaFileConsumer>();

                x.UsingRabbitMq((context, cfg) =>
                {
                    cfg.Host(ContainerFixture.RabbitMqContainer.Hostname, ContainerFixture.RabbitMqContainer.GetMappedPublicPort(5672), "/", h =>
                    {
                        h.Username("mangauser");
                        h.Password("mangapassword");
                    });

                    cfg.ConfigureEndpoints(context);
                });
            });

            // Configure options
            services.Configure<MangaDirectoryWatcherOptions>(options =>
            {
                options.SupportedExtensions = new List<string> { ".zip", ".cbz", ".rar", ".cbr", ".pdf" };
                options.Directories = new List<string> { _testDirectory };
                options.ScanIntervalMinutes = 1;
                options.ScanOnStartup = true;
                options.TestMode = true; // Set to true to prevent auto-start, we will manually call Scan
            });
        }

        [Fact]
        public async Task MangaDirectoryWatcherService_ShouldScanDirectory()
        {
            // Arrange
            var service = Factory!.Services.GetRequiredService<MangaDirectoryWatcherService>();
            var harness = Factory.Services.GetRequiredService<ITestHarness>();
            await harness.Start();

            // Create a test manga file
            var testFilePath = Path.Combine(_testDirectory, "Test Manga v01 (2023).cbz");
            await File.WriteAllTextAsync(testFilePath, "Test content");

            // Act
            await service.ScanDirectoryAsync(_testDirectory);

            // Assert
            // Wait for IScanDirectoryJob to be consumed
            Assert.True(await harness.Consumed.Any<IScanDirectoryJob>(), "ScanDirectoryJob was not consumed");

            // Wait for IProcessMangaFileJob to be consumed
            Assert.True(await harness.Consumed.Any<IProcessMangaFileJob>(), "ProcessMangaFileJob was not consumed");

            // Check for faults
            var faults = await harness.Published.Any<Fault<IProcessMangaFileJob>>();
            Assert.False(faults, "ProcessMangaFileJob failed with an exception");

            // Give a small grace period for DB write after consumption
            await Task.Delay(1000);

            using var scope = Factory.Services.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IMangaRepository>();
            var manga = await repository.GetAllAsync();

            manga.Should().NotBeEmpty();
            manga.Should().Contain(m => m.FilePath == testFilePath);
            manga.First(m => m.FilePath == testFilePath).Title.Should().Be("Test Manga v01 (2023)");
        }

        [Fact]
        public async Task ShouldScanDirectoryAndAddMangaToDatabase()
        {
            // Arrange
            var harness = Factory!.Services.GetRequiredService<ITestHarness>();
            await harness.Start();

            // Create a test manga file
            var testFilePath = Path.Combine(_testDirectory, "[Test Author] Test Manga (Test Series) {Test Tag}.cbz");
            using (var fileStream = File.Create(testFilePath))
            {
                // Create a simple file
                var content = System.Text.Encoding.UTF8.GetBytes("Test content");
                await fileStream.WriteAsync(content, 0, content.Length);
            }

            // Get services
            var watcherService = Factory.Services.GetRequiredService<MangaDirectoryWatcherService>();

            // Act
            // Scan the directory
            await watcherService.ScanDirectoryAsync(_testDirectory);

            // Assert
            Assert.True(await harness.Consumed.Any<IScanDirectoryJob>(), "ScanDirectoryJob was not consumed");
            Assert.True(await harness.Consumed.Any<IProcessMangaFileJob>(), "ProcessMangaFileJob was not consumed");
            Assert.False(await harness.Published.Any<Fault<IProcessMangaFileJob>>(), "ProcessMangaFileJob failed");

            // Wait for DB consistency
            await Task.Delay(1000);

            using var scope = Factory.Services.CreateScope();
            var mangaRepository = scope.ServiceProvider.GetRequiredService<IMangaRepository>();

            // Check that the manga was added to the database
            var manga = await mangaRepository.GetAllAsync();
            manga.Should().NotBeEmpty();
            manga.Should().Contain(m => m.FilePath.Contains("[Test Author] Test Manga (Test Series) {Test Tag}.cbz"));
            var testManga = manga.First(m => m.FilePath.Contains("[Test Author] Test Manga (Test Series) {Test Tag}.cbz"));
            testManga.Title.Should().Be("[Test Author] Test Manga (Test Series) {Test Tag}");
        }

        [Fact]
        public async Task ShouldNotAddDuplicateMangaToDatabase()
        {
            // Arrange
            var service = Factory!.Services.GetRequiredService<MangaDirectoryWatcherService>();
            // Use GetRequiredService<ITestHarness>() to ensure we get the hosted runner
            var harness = Factory.Services.GetRequiredService<ITestHarness>();
            await harness.Start();

            // Create a unique test file name
            var uniqueId = Guid.NewGuid().ToString("N");
            var testFilePath = Path.Combine(_testDirectory, $"duplicate_test_{uniqueId}.cbz");
            var content = System.Text.Encoding.UTF8.GetBytes("Test content with consistent hash");
            await File.WriteAllBytesAsync(testFilePath, content);

            // Act - First scan
            await service.ScanDirectoryAsync(_testDirectory);

            // Wait for processing
            Assert.True(await harness.Consumed.Any<IProcessMangaFileJob>());
            Assert.False(await harness.Published.Any<Fault<IProcessMangaFileJob>>(), "First scan failed");

            // Small delay for DB commit
            await Task.Delay(1000);

            // Get manga after first scan
            using (var scope1 = Factory.Services.CreateScope())
            {
                var mangaRepository = scope1.ServiceProvider.GetRequiredService<IMangaRepository>();
                var firstScanManga = await mangaRepository.GetAllAsync();

                // Verify we have exactly one manga
                firstScanManga.Count.Should().Be(1, "Exactly one manga should be added in the first scan");
                firstScanManga.First().FilePath.Should().Be(testFilePath);
            }

            // Act - Second scan (should not add duplicates)
            await service.ScanDirectoryAsync(_testDirectory);

            // We wait to ensure any potential processing WOULD have happened
            // Since duplicate check happens in Consumer, it consumes but Logic handles duplicate.
            // We can just wait a bit or verify no NEW Faults/Issues.
            // But since TestHarness tracks *total* consumed, we'd expect count to increase.

            // We can check if *count* of ProcessMangaFileJob consumed increased.
            // But checking DB state is the ultimate truth.

            await Task.Delay(2000);

            // Assert
            using (var scope2 = Factory.Services.CreateScope())
            {
                var mangaRepository = scope2.ServiceProvider.GetRequiredService<IMangaRepository>();
                var secondScanManga = await mangaRepository.GetAllAsync();

                // The count should remain the same after the second scan
                secondScanManga.Count.Should().Be(1, "No new manga should be added in the second scan");
            }
        }
    }
}