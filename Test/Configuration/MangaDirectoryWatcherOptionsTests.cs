using System.Text.Json;
using FluentAssertions;
using MangaReaderAPI.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace Test.Configuration
{
    public class MangaDirectoryWatcherOptionsTests
    {
        private readonly ITestOutputHelper _output;

        public MangaDirectoryWatcherOptionsTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Options_ShouldHaveDefaultValues_WhenNotConfigured()
        {
            // Arrange
            var options = new MangaDirectoryWatcherOptions();

            // Assert
            options.Directories.Should().BeEmpty();
            options.ScanIntervalMinutes.Should().Be(60);
            options.ScanOnStartup.Should().BeTrue();
            options.SupportedExtensions.Should().Contain(new[] { ".zip", ".cbz", ".rar", ".cbr" });
        }

        [Fact]
        public void Options_ShouldBeConfiguredFromJson()
        {
            // Arrange
            var json = @"{
                ""MangaDirectoryWatcher"": {
                    ""Directories"": [""/path/to/manga1"", ""/path/to/manga2""],
                    ""ScanIntervalMinutes"": 30,
                    ""ScanOnStartup"": false,
                    ""SupportedExtensions"": ["".zip"", "".cbz""]
                }
            }";

            var configuration = new ConfigurationBuilder()
                .AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)))
                .Build();

            var services = new ServiceCollection();
            services.Configure<MangaDirectoryWatcherOptions>(configuration.GetSection("MangaDirectoryWatcher"));
            var serviceProvider = services.BuildServiceProvider();

            // Act
            var options = serviceProvider.GetRequiredService<IOptions<MangaDirectoryWatcherOptions>>().Value;

            // Assert
            options.Directories.Should().Contain(new[] { "/path/to/manga1", "/path/to/manga2" });
            options.ScanIntervalMinutes.Should().Be(30);
            options.ScanOnStartup.Should().BeFalse();
            options.SupportedExtensions.Should().Contain(new[] { ".zip", ".cbz" });
        }

        [Fact]
        public void Options_ShouldUseDefaultValues_WhenJsonIsPartial()
        {
            // Arrange
            var json = @"{
                ""MangaDirectoryWatcher"": {
                    ""Directories"": [""/path/to/manga""],
                    ""ScanIntervalMinutes"": 15
                }
            }";

            var configuration = new ConfigurationBuilder()
                .AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)))
                .Build();

            var services = new ServiceCollection();
            services.Configure<MangaDirectoryWatcherOptions>(configuration.GetSection("MangaDirectoryWatcher"));
            var serviceProvider = services.BuildServiceProvider();

            // Act
            var options = serviceProvider.GetRequiredService<IOptions<MangaDirectoryWatcherOptions>>().Value;

            // Assert
            options.Directories.Should().Contain("/path/to/manga");
            options.ScanIntervalMinutes.Should().Be(15);
            options.ScanOnStartup.Should().BeTrue(); // Default value
            options.SupportedExtensions.Should().Contain(new[] { ".zip", ".cbz", ".rar", ".cbr" }); // Default values
        }

        [Fact]
        public void Options_ShouldBeSerializable()
        {
            // Arrange
            var options = new MangaDirectoryWatcherOptions
            {
                Directories = new List<string> { "/path/to/manga" },
                ScanIntervalMinutes = 45,
                ScanOnStartup = false,
                SupportedExtensions = new List<string> { ".zip", ".cbz" }
            };

            // Act
            var json = JsonSerializer.Serialize(options);
            var deserializedOptions = JsonSerializer.Deserialize<MangaDirectoryWatcherOptions>(json);

            // Assert
            deserializedOptions.Should().NotBeNull();
            deserializedOptions!.Directories.Should().Contain("/path/to/manga");
            deserializedOptions.ScanIntervalMinutes.Should().Be(45);
            deserializedOptions.ScanOnStartup.Should().BeFalse();
            deserializedOptions.SupportedExtensions.Should().Contain(new[] { ".zip", ".cbz" });
        }

        [Fact]
        public void Options_ShouldBeConfiguredFromMultipleSources()
        {
            // Arrange
            var defaultJson = @"{
                ""MangaDirectoryWatcher"": {
                    ""Directories"": [""/path/to/default""],
                    ""ScanIntervalMinutes"": 60,
                    ""ScanOnStartup"": true,
                    ""SupportedExtensions"": ["".zip"", "".cbz"", "".rar"", "".cbr"", "".pdf""]
                }
            }";

            var developmentJson = @"{
                ""MangaDirectoryWatcher"": {
                    ""Directories"": [""/path/to/development""],
                    ""ScanIntervalMinutes"": 5
                }
            }";

            var configuration = new ConfigurationBuilder()
                .AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(defaultJson)))
                .AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(developmentJson)))
                .Build();

            var services = new ServiceCollection();
            services.Configure<MangaDirectoryWatcherOptions>(configuration.GetSection("MangaDirectoryWatcher"));
            var serviceProvider = services.BuildServiceProvider();

            // Act
            var options = serviceProvider.GetRequiredService<IOptions<MangaDirectoryWatcherOptions>>().Value;

            // Assert - development values should override default values
            options.Directories.Should().Contain("/path/to/development");
            options.ScanIntervalMinutes.Should().Be(5);
            options.ScanOnStartup.Should().BeTrue(); // Unchanged from default
            options.SupportedExtensions.Should().Contain(new[] { ".zip", ".cbz", ".rar", ".cbr" }); // Unchanged from default
        }
    }
}