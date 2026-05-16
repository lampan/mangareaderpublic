using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Integration")]
    public class ThumbnailEndpointIntegrationTests : IntegrationTestBase
    {
        private readonly string _testThumbnailDirectory;

        public ThumbnailEndpointIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
            _testThumbnailDirectory = Path.Combine(Path.GetTempPath(), "MangaReaderTests", "Thumbnails", Guid.NewGuid().ToString());
            Directory.CreateDirectory(_testThumbnailDirectory);
        }

        protected override void ConfigureAppConfiguration(IConfigurationBuilder config)
        {
            base.ConfigureAppConfiguration(config);

            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JWT:Secret"] = "JWTAuthenticationSecuredMangaReaderV3SecretKeyForTesting",
                ["JWT:ValidIssuer"] = "http://localhost:5000",
                ["JWT:ValidAudience"] = "http://localhost:4200",
                ["JWT:TokenValidityInMinutes"] = "60",
                ["JWT:RefreshTokenValidityInDays"] = "7",
                ["FileProcessingService:ThumbnailDirectory"] = _testThumbnailDirectory,
                ["FileProcessingService:MangaFolderDirectory"] = Path.Combine(Path.GetTempPath(), "MangaReaderTests", "Manga")
            });
        }

        public override async Task DisposeAsync()
        {
            // Clean up test thumbnail directory
            if (Directory.Exists(_testThumbnailDirectory))
            {
                try
                {
                    Directory.Delete(_testThumbnailDirectory, true);
                }
                catch (Exception ex)
                {
                    Output.WriteLine($"Warning: Could not delete test thumbnail directory: {ex.Message}");
                }
            }

            await base.DisposeAsync();
        }

        #region Helper Methods

        /// <summary>
        /// Creates a test thumbnail file and returns the path
        /// </summary>
        private string CreateTestThumbnail(string filename = "test_thumbnail.webp")
        {
            var thumbnailPath = Path.Combine(_testThumbnailDirectory, filename);

            // Create a minimal valid WebP file (just the header for testing)
            // This is a 1x1 pixel WebP image
            var webpBytes = new byte[] {
                0x52, 0x49, 0x46, 0x46, // RIFF
                0x1A, 0x00, 0x00, 0x00, // File size - 8
                0x57, 0x45, 0x42, 0x50, // WEBP
                0x56, 0x50, 0x38, 0x4C, // VP8L
                0x0D, 0x00, 0x00, 0x00, // Chunk size
                0x2F, 0x00, 0x00, 0x00, // Signature
                0x00, 0x00, 0x00, 0x00, // Width/Height
                0x00, 0x00, 0x00, 0x00, // Data
                0x00, 0x00              // Padding
            };

            File.WriteAllBytes(thumbnailPath, webpBytes);
            return thumbnailPath;
        }

        /// <summary>
        /// Creates a manga in the database with a thumbnail
        /// </summary>
        private async Task<Manga> CreateMangaWithThumbnailAsync()
        {
            var thumbnailPath = CreateTestThumbnail($"manga_thumb_{Guid.NewGuid()}.webp");

            var manga = new Manga
            {
                Title = "Test Manga With Thumbnail",
                FilePath = "/path/to/test.cbz",
                FileHash = $"test_hash_{Guid.NewGuid()}",
                ThumbnailPath = thumbnailPath,
                ThumbnailLastModified = DateTimeOffset.UtcNow,
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };

            DbContext!.Mangas.Add(manga);
            await DbContext.SaveChangesAsync();

            Output.WriteLine($"Created manga with ID {manga.MangaId} and thumbnail at {thumbnailPath}");

            return manga;
        }

        #endregion

        [Fact]
        public async Task GetThumbnail_WithValidMangaId_ShouldReturnThumbnailImage()
        {
            // Arrange
            Client.Should().NotBeNull();
            var manga = await CreateMangaWithThumbnailAsync();

            // Act
            var response = await Client!.GetAsync($"api/Manga/thumbnail/{manga.MangaId}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            response.Content.Headers.ContentType?.MediaType.Should().Be("image/webp");

            var content = await response.Content.ReadAsByteArrayAsync();
            content.Should().NotBeEmpty();

            // Verify caching headers are present
            response.Headers.Should().ContainKey("ETag");
            response.Content.Headers.LastModified.Should().NotBeNull();
        }

        [Fact]
        public async Task GetThumbnail_WithNonExistentMangaId_ShouldReturnNotFound()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await Client!.GetAsync("api/Manga/thumbnail/999999");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task GetThumbnail_WithMangaWithoutThumbnail_ShouldReturnNotFound()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Create a manga without a thumbnail
            var manga = new Manga
            {
                Title = "Test Manga Without Thumbnail",
                FilePath = "/path/to/no_thumb.cbz",
                FileHash = $"no_thumb_hash_{Guid.NewGuid()}",
                ThumbnailPath = null,
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };

            DbContext!.Mangas.Add(manga);
            await DbContext.SaveChangesAsync();

            // Act
            var response = await Client!.GetAsync($"api/Manga/thumbnail/{manga.MangaId}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task GetThumbnail_WithConditionalRequest_ShouldReturn304WhenNotModified()
        {
            // Arrange
            Client.Should().NotBeNull();
            var manga = await CreateMangaWithThumbnailAsync();

            // First request to get ETag and Last-Modified
            var firstResponse = await Client!.GetAsync($"api/Manga/thumbnail/{manga.MangaId}");
            firstResponse.StatusCode.Should().Be(HttpStatusCode.OK);

            var etag = firstResponse.Headers.ETag?.Tag;
            var lastModified = firstResponse.Content.Headers.LastModified;

            etag.Should().NotBeNullOrEmpty();
            lastModified.Should().NotBeNull();

            // Act - Second request with conditional headers
            var request = new HttpRequestMessage(HttpMethod.Get, $"api/Manga/thumbnail/{manga.MangaId}");
            request.Headers.Add("If-None-Match", etag);
            request.Headers.Add("If-Modified-Since", lastModified!.Value.ToString("R"));

            var response = await Client.SendAsync(request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotModified);
        }

        [Fact]
        public async Task GetThumbnail_ShouldReturnCorrectCacheHeaders()
        {
            // Arrange
            Client.Should().NotBeNull();
            var manga = await CreateMangaWithThumbnailAsync();

            // Act
            var response = await Client!.GetAsync($"api/Manga/thumbnail/{manga.MangaId}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            // Check cache control headers
            response.Headers.CacheControl.Should().NotBeNull();
            response.Headers.Should().ContainKey("ETag");

            // Verify ETag format
            var etag = response.Headers.ETag?.Tag;
            etag.Should().NotBeNullOrEmpty();
            etag.Should().StartWith("\"");
            etag.Should().EndWith("\"");
        }

        [Fact]
        public async Task GetThumbnail_WithMissingThumbnailFile_ShouldReturnNotFound()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Create a manga with a thumbnail path that doesn't exist on disk
            var manga = new Manga
            {
                Title = "Test Manga With Missing Thumbnail File",
                FilePath = "/path/to/missing_thumb.cbz",
                FileHash = $"missing_hash_{Guid.NewGuid()}",
                ThumbnailPath = "/nonexistent/path/to/thumbnail.webp",
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };

            DbContext!.Mangas.Add(manga);
            await DbContext.SaveChangesAsync();

            // Act
            var response = await Client!.GetAsync($"api/Manga/thumbnail/{manga.MangaId}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task GetThumbnail_ShouldReturnExactBytesFromFile()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Create a thumbnail with known, unique content
            var uniqueContent = new byte[64];
            new Random().NextBytes(uniqueContent);

            var thumbnailPath = Path.Combine(_testThumbnailDirectory, $"exact_bytes_{Guid.NewGuid()}.webp");
            await File.WriteAllBytesAsync(thumbnailPath, uniqueContent);

            var manga = new Manga
            {
                Title = "Exact Bytes Test Manga",
                FilePath = "/path/to/exact_bytes.cbz",
                FileHash = $"exact_bytes_hash_{Guid.NewGuid()}",
                ThumbnailPath = thumbnailPath,
                ThumbnailLastModified = DateTimeOffset.UtcNow,
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };

            DbContext!.Mangas.Add(manga);
            await DbContext.SaveChangesAsync();

            // Act
            var response = await Client!.GetAsync($"api/Manga/thumbnail/{manga.MangaId}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var returnedBytes = await response.Content.ReadAsByteArrayAsync();
            returnedBytes.Should().BeEquivalentTo(uniqueContent, "returned bytes should exactly match the file on disk");
        }

        [Fact]
        public async Task GetThumbnail_MultipleManga_ShouldReturnCorrectThumbnailForEach()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Create two manga with distinctly different thumbnail content
            var content1 = new byte[32];
            var content2 = new byte[32];
            Array.Fill(content1, (byte)0xAA);  // All 0xAA bytes
            Array.Fill(content2, (byte)0xBB);  // All 0xBB bytes

            var thumbnailPath1 = Path.Combine(_testThumbnailDirectory, $"manga1_{Guid.NewGuid()}.webp");
            var thumbnailPath2 = Path.Combine(_testThumbnailDirectory, $"manga2_{Guid.NewGuid()}.webp");

            await File.WriteAllBytesAsync(thumbnailPath1, content1);
            await File.WriteAllBytesAsync(thumbnailPath2, content2);

            var manga1 = new Manga
            {
                Title = "First Manga",
                FilePath = "/path/to/first.cbz",
                FileHash = $"first_hash_{Guid.NewGuid()}",
                ThumbnailPath = thumbnailPath1,
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };

            var manga2 = new Manga
            {
                Title = "Second Manga",
                FilePath = "/path/to/second.cbz",
                FileHash = $"second_hash_{Guid.NewGuid()}",
                ThumbnailPath = thumbnailPath2,
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };

            DbContext!.Mangas.Add(manga1);
            DbContext.Mangas.Add(manga2);
            await DbContext.SaveChangesAsync();

            Output.WriteLine($"Manga1 ID: {manga1.MangaId}, Thumbnail: {thumbnailPath1}");
            Output.WriteLine($"Manga2 ID: {manga2.MangaId}, Thumbnail: {thumbnailPath2}");

            // Act
            var response1 = await Client!.GetAsync($"api/Manga/thumbnail/{manga1.MangaId}");
            var response2 = await Client!.GetAsync($"api/Manga/thumbnail/{manga2.MangaId}");

            // Assert
            response1.StatusCode.Should().Be(HttpStatusCode.OK);
            response2.StatusCode.Should().Be(HttpStatusCode.OK);

            var returnedBytes1 = await response1.Content.ReadAsByteArrayAsync();
            var returnedBytes2 = await response2.Content.ReadAsByteArrayAsync();

            // Each manga should return its own thumbnail, not the other's
            returnedBytes1.Should().BeEquivalentTo(content1, "Manga1 should return its own thumbnail (0xAA bytes)");
            returnedBytes2.Should().BeEquivalentTo(content2, "Manga2 should return its own thumbnail (0xBB bytes)");

            // Additionally verify they're different from each other
            returnedBytes1.Should().NotBeEquivalentTo(returnedBytes2, "Different manga should return different thumbnails");
        }

        [Fact]
        public async Task GetThumbnail_ETagShouldChangeWhenFileChanges()
        {
            // Arrange
            Client.Should().NotBeNull();

            var thumbnailPath = Path.Combine(_testThumbnailDirectory, $"etag_test_{Guid.NewGuid()}.webp");
            var originalContent = new byte[] { 0x01, 0x02, 0x03, 0x04 };
            await File.WriteAllBytesAsync(thumbnailPath, originalContent);

            var manga = new Manga
            {
                Title = "ETag Change Test Manga",
                FilePath = "/path/to/etag_test.cbz",
                FileHash = $"etag_hash_{Guid.NewGuid()}",
                ThumbnailPath = thumbnailPath,
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };

            DbContext!.Mangas.Add(manga);
            await DbContext.SaveChangesAsync();

            // Act - First request to get original ETag
            var response1 = await Client!.GetAsync($"api/Manga/thumbnail/{manga.MangaId}");
            response1.StatusCode.Should().Be(HttpStatusCode.OK);
            var originalETag = response1.Headers.ETag?.Tag;

            Output.WriteLine($"Original ETag: {originalETag}");

            // Modify the file (change size to affect ETag)
            var modifiedContent = new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08 };
            await Task.Delay(100); // Small delay to ensure file system timestamp changes
            await File.WriteAllBytesAsync(thumbnailPath, modifiedContent);

            // Act - Second request after file modification
            var response2 = await Client!.GetAsync($"api/Manga/thumbnail/{manga.MangaId}");
            response2.StatusCode.Should().Be(HttpStatusCode.OK);
            var newETag = response2.Headers.ETag?.Tag;

            Output.WriteLine($"New ETag: {newETag}");

            // Assert
            originalETag.Should().NotBeNullOrEmpty();
            newETag.Should().NotBeNullOrEmpty();
            newETag.Should().NotBe(originalETag, "ETag should change when file is modified");

            // Also verify the new content is returned
            var returnedBytes = await response2.Content.ReadAsByteArrayAsync();
            returnedBytes.Should().BeEquivalentTo(modifiedContent);
        }

        [Fact]
        public async Task GetThumbnail_ThumbnailPathInMangaDTO_ShouldMatchStoredPath()
        {
            // Arrange
            Client.Should().NotBeNull();
            var manga = await CreateMangaWithThumbnailAsync();

            // Act - Get manga details
            var mangaResponse = await Client!.GetAsync($"api/Manga/{manga.MangaId}");
            mangaResponse.StatusCode.Should().Be(HttpStatusCode.OK);

            var mangaDto = await mangaResponse.Content.ReadFromJsonAsync<MangaDTO>();

            // Assert - The DTO should have the thumbnail path we set
            mangaDto.Should().NotBeNull();
            mangaDto!.ThumbnailPath.Should().Be(manga.ThumbnailPath);

            // And the thumbnail endpoint should work with this manga
            var thumbnailResponse = await Client!.GetAsync($"api/Manga/thumbnail/{manga.MangaId}");
            thumbnailResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }
}