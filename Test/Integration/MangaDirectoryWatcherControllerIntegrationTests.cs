using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Controllers;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Models;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Test.Helpers;
using MassTransit;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Integration")]
    public class MangaDirectoryWatcherControllerIntegrationTests : IntegrationTestBase
    {
        private readonly string _testDirectory;
        private HttpClient? _adminClient;

        public MangaDirectoryWatcherControllerIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
            // Create a test directory
            _testDirectory = Path.Combine(Path.GetTempPath(), "MangaReaderIntegrationTests", Guid.NewGuid().ToString());
            Directory.CreateDirectory(_testDirectory);
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            // Create an admin-authenticated client for this test class
            _adminClient = CreateAdminClient();
        }

        protected override void ConfigureAppConfiguration(IConfigurationBuilder config)
        {
            base.ConfigureAppConfiguration(config);

            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MangaDirectoryWatcher:ScanIntervalMinutes"] = "1",
                ["MangaDirectoryWatcher:ScanOnStartup"] = "true",
                ["MangaDirectoryWatcher:SupportedExtensions:0"] = ".cbz",
                ["MangaDirectoryWatcher:SupportedExtensions:1"] = ".zip",
                ["MangaDirectoryWatcher:SupportedExtensions:2"] = ".rar",
                ["MangaDirectoryWatcher:SupportedExtensions:3"] = ".cbr",
                ["MangaDirectoryWatcher:SupportedExtensions:4"] = ".pdf"
            });
        }

        protected override Task SeedDatabase(AppDbContext dbContext)
        {
            // Override the base implementation to not seed any data
            // This ensures we start with a clean database for directory watcher tests
            Output.WriteLine("Skipping database seeding for MangaDirectoryWatcherControllerIntegrationTests");
            return Task.CompletedTask;
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            base.ConfigureServices(services);

            // Remove the real MangaDirectoryWatcherService
            var descriptor = services.FirstOrDefault(d => d.ServiceType == typeof(MangaDirectoryWatcherService));
            if (descriptor != null)
            {
                services.Remove(descriptor);
            }

            // Add a mock MangaDirectoryWatcherService that returns an empty list of directories
            services.AddSingleton<MangaDirectoryWatcherService>(sp =>
            {
                var logger = sp.GetRequiredService<ILogger<MangaDirectoryWatcherService>>();
                var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();
                var options = sp.GetRequiredService<IOptions<MangaDirectoryWatcherOptions>>();
                var bus = new Mock<IBus>().Object;
                var scanStateServiceMock = new Mock<IScanStateService>();
                scanStateServiceMock.Setup(x => x.TryStartScan(It.IsAny<string>())).Returns(true);

                // Create a clean instance for tests
                var service = new MangaDirectoryWatcherService(logger, scopeFactory, options, bus, scanStateServiceMock.Object);

                // Clear any directories that might have been loaded from configuration
                foreach (var dir in service.GetWatchedDirectories().ToList())
                {
                    service.RemoveDirectory(dir);
                }

                return service;
            });
        }

        public override async Task DisposeAsync()
        {
            await base.DisposeAsync();

            // Clean up test directory
            if (Directory.Exists(_testDirectory))
            {
                Directory.Delete(_testDirectory, true);
            }
        }

        [Fact]
        public async Task GetWatchedDirectories_ShouldReturnDirectoriesAsync()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await _adminClient!.GetAsync("/api/MangaDirectoryWatcher/directories");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var directories = await response.Content.ReadFromJsonAsync<List<string>>();
            directories.Should().NotBeNull();
            // The service may have directories from configuration
            directories!.Should().NotBeNull();
        }

        [Fact]
        public async Task AddDirectory_ShouldAddDirectory_WhenDirectoryExistsAsync()
        {
            // Arrange
            Client.Should().NotBeNull();
            var request = new DirectoryRequest { DirectoryPath = _testDirectory };
            var content = new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json");

            // Get initial directories count
            var initialResponse = await _adminClient!.GetAsync("/api/MangaDirectoryWatcher/directories");
            var initialDirectories = await initialResponse.Content.ReadFromJsonAsync<List<string>>();
            var initialCount = initialDirectories!.Count;

            // Act
            var response = await _adminClient!.PostAsync("/api/MangaDirectoryWatcher/directories", content);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify directory was added
            var getResponse = await _adminClient!.GetAsync("/api/MangaDirectoryWatcher/directories");
            var directories = await getResponse.Content.ReadFromJsonAsync<List<string>>();
            directories.Should().NotBeNull();
            directories!.Count.Should().Be(initialCount + 1);
            directories.Should().Contain(_testDirectory);
        }

        [Fact]
        public async Task AddDirectory_ShouldReturnNotFound_WhenDirectoryDoesNotExistAsync()
        {
            // Arrange
            Client.Should().NotBeNull();
            var nonExistentPath = Path.Combine(Path.GetTempPath(), "NonExistentDirectory" + Guid.NewGuid());
            var request = new DirectoryRequest { DirectoryPath = nonExistentPath };
            var content = new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json");

            // Act
            var response = await _adminClient!.PostAsync("/api/MangaDirectoryWatcher/directories", content);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task RemoveDirectory_ShouldRemoveDirectory_WhenDirectoryExistsAsync()
        {
            // Arrange
            // Create test directory
            Directory.CreateDirectory(_testDirectory);

            // Add directory to watch
            var addRequest = new DirectoryRequest { DirectoryPath = _testDirectory };
            var addContent = new StringContent(JsonSerializer.Serialize(addRequest), Encoding.UTF8, "application/json");
            await _adminClient!.PostAsync("/api/MangaDirectoryWatcher/directories", addContent);

            // Get directories after adding
            var afterAddResponse = await _adminClient!.GetAsync("/api/MangaDirectoryWatcher/directories");
            var afterAddDirectories = await afterAddResponse.Content.ReadFromJsonAsync<List<string>>();
            var afterAddCount = afterAddDirectories!.Count;

            // Verify the directory was added
            afterAddDirectories.Should().Contain(_testDirectory);

            // Create remove request
            var removeRequest = new DirectoryRequest { DirectoryPath = _testDirectory };
            var removeContent = new StringContent(JsonSerializer.Serialize(removeRequest), Encoding.UTF8, "application/json");

            // Act
            // Create a DELETE request with content
            var request = new HttpRequestMessage(HttpMethod.Delete, "/api/MangaDirectoryWatcher/directories")
            {
                Content = removeContent
            };
            var response = await _adminClient!.SendAsync(request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify directory was removed
            var getResponse = await _adminClient!.GetAsync("/api/MangaDirectoryWatcher/directories");
            var directories = await getResponse.Content.ReadFromJsonAsync<List<string>>();
            directories.Should().NotBeNull();
            directories!.Count.Should().Be(afterAddCount - 1);
            directories.Should().NotContain(_testDirectory);
        }

        [Fact]
        public async Task ScanDirectories_ShouldReturnOkAsync()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await _adminClient!.PostAsync("/api/MangaDirectoryWatcher/scan", null);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Fact]
        public async Task GetScanInterval_ShouldReturnConfiguredIntervalAsync()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await _adminClient!.GetAsync("/api/MangaDirectoryWatcher/interval");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var interval = await response.Content.ReadFromJsonAsync<int>();
            interval.Should().Be(1); // The value we set in the configuration
        }

        [Fact]
        public async Task SetScanInterval_ShouldUpdateIntervalAsync()
        {
            // Arrange
            Client.Should().NotBeNull();
            var request = new IntervalRequest { IntervalMinutes = 5 };
            var content = new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json");

            // Act
            var response = await _adminClient!.PostAsync("/api/MangaDirectoryWatcher/interval", content);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify interval was updated
            var getResponse = await _adminClient!.GetAsync("/api/MangaDirectoryWatcher/interval");
            getResponse.StatusCode.Should().Be(HttpStatusCode.OK);

            var interval = await getResponse.Content.ReadFromJsonAsync<int>();
            interval.Should().Be(5);
        }

        [Fact]
        public async Task GetConfiguration_ShouldReturnFullConfigurationAsync()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await _adminClient!.GetAsync("/api/MangaDirectoryWatcher/config");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var config = await response.Content.ReadFromJsonAsync<MangaDirectoryWatcherOptions>();
            config.Should().NotBeNull();
            config!.ScanIntervalMinutes.Should().Be(1);
            config.ScanOnStartup.Should().BeTrue();
            config.SupportedExtensions.Should().Contain(".cbz");
            config.SupportedExtensions.Should().Contain(".zip");
            config.SupportedExtensions.Should().Contain(".rar");
            config.SupportedExtensions.Should().Contain(".cbr");
            config.SupportedExtensions.Should().Contain(".pdf");
        }
    }
}