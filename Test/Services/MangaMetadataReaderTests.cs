using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Logging;
using Moq;
using SharpCompress.Archives;
using SharpCompress.Archives.Zip;
using SharpCompress.Common;
using SharpCompress.Writers;
using Test.Helpers;
using Xunit;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaMetadataReaderTests
    {
        private readonly Mock<ILogger<MangaMetadataReader>> _loggerMock;
        private readonly IMangaMetadataReader _metadataReader;
        private readonly MangaTestDataGenerator _dataGenerator;

        public MangaMetadataReaderTests()
        {
            _loggerMock = new Mock<ILogger<MangaMetadataReader>>();
            _metadataReader = new MangaMetadataReader(_loggerMock.Object);
            _dataGenerator = new MangaTestDataGenerator();
        }

        [Fact]
        public async Task ReadMetadataAsync_ShouldReadJsonMetadata()
        {
            // Arrange
            // Create JSON metadata based on a standard sample manga
            var manga = _dataGenerator.GenerateCompleteManga();
            var artists = _dataGenerator.GenerateArtists(2);
            var tags = _dataGenerator.GenerateTags(5);
            var series = _dataGenerator.GenerateSeries();
            var group = _dataGenerator.GenerateGroup();
            var eventData = _dataGenerator.GenerateEvent();

            var json = @"{
                ""title"": """ + manga.Title + @""",
                ""artist"": """ + artists[0].Name + @""",
                ""circle"": """ + group.Name + @""",
                ""event"": """ + eventData.Name + @""",
                ""series"": """ + series.Name + @""",
                ""description"": """ + manga.Description.Replace("\r", "").Replace("\n", " ") + @""",
                ""language"": """ + manga.Language + @""",
                ""publisher"": """ + manga.Publisher + @""",
                ""sourceUrl"": """ + manga.SourceUrl + @""",
                ""viewCount"": " + manga.ViewCount + @",
                ""searchCount"": " + manga.SearchCount + @",
                ""lastViewed"": """ + manga.LastViewed.ToString("o") + @""",
                ""tags"": [""" + string.Join(@""", """, tags.Select(t => t.TagName)) + @"""]
            }";
            var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

            // Act
            var result = await _metadataReader.ReadMetadataAsync(stream, ".json");

            // Assert
            Assert.NotNull(result);
            Assert.True(result.Count >= 10, $"Expected at least 10 metadata items, got {result.Count}");
            Assert.True(result.ContainsKey("title"));
            Assert.True(result.ContainsKey("artist"));
            Assert.True(result.ContainsKey("circle"));
            Assert.True(result.ContainsKey("event"));
            Assert.True(result.ContainsKey("series"));
            Assert.True(result.ContainsKey("tags"));
            Assert.Equal(manga.Title, result["title"].ToString());
            Assert.Equal(artists[0].Name, result["artist"].ToString());
        }

        [Fact]
        public async Task ReadMetadataAsync_ShouldReadYamlMetadata()
        {
            // Arrange
            // Create YAML metadata based on a Japanese manga
            var manga = _dataGenerator.GenerateCompleteManga();
            var artists = _dataGenerator.GenerateArtists(2);
            var tags = _dataGenerator.GenerateTags(5);
            var series = _dataGenerator.GenerateSeries();
            var groupName = _dataGenerator.GenerateGroup().Name;

            // YAML is sensitive to formatting, so we need to be careful with indentation
            var yaml = @"
title: """ + manga.Title.Replace("\"", "\\\"") + @"""
artist: """ + artists[0].Name.Replace("\"", "\\\"") + @"""
circle: """ + groupName.Replace("\"", "\\\"") + @"""
series: """ + series.Name.Replace("\"", "\\\"") + @"""
description: """ + manga.Description.Replace("\r", "").Replace("\n", " ").Replace("\"", "\\\"") + @"""
language: """ + manga.Language + @"""
publisher: """ + manga.Publisher.Replace("\"", "\\\"") + @"""
viewcount: " + manga.ViewCount + @"
searchcount: " + manga.SearchCount + @"
tags:
";
            // Add tags with proper indentation
            foreach (var tag in tags)
            {
                yaml += "  - " + tag.TagName + "\n";
            }

            var stream = new MemoryStream(Encoding.UTF8.GetBytes(yaml));

            // Act
            var result = await _metadataReader.ReadMetadataAsync(stream, ".yaml");

            // Assert
            Assert.NotNull(result);
            Assert.True(result.Count >= 8, $"Expected at least 8 metadata items, got {result.Count}");
            Assert.True(result.ContainsKey("title"));
            Assert.True(result.ContainsKey("artist"));
            Assert.True(result.ContainsKey("circle"));
            Assert.True(result.ContainsKey("series"));
            Assert.True(result.ContainsKey("tags"));
            Assert.Equal(manga.Title, result["title"]);
            Assert.Equal(artists[0].Name, result["artist"]);
        }

        [Fact]
        public void ProcessMetadataData_ShouldProcessJsonElementTags()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            var artist = _dataGenerator.GenerateArtist();
            var tags = _dataGenerator.GenerateTags(5);
            var series = _dataGenerator.GenerateSeries();
            var circle = _dataGenerator.GenerateGroup();

            var jsonObj = new
            {
                title = manga.Title,
                artist = artist.Name,
                circle = circle.Name,
                series = series.Name,
                tags = tags.Select(t => t.TagName).ToArray()
            };

            var json = JsonSerializer.Serialize(jsonObj);
            var data = JsonSerializer.Deserialize<Dictionary<string, object>>(json);

            // Act
            var (metadata, extractedTags) = _metadataReader.ProcessMetadataData(data);

            // Assert
            Assert.NotNull(metadata);
            Assert.True(metadata.Count >= 4, $"Expected at least 4 metadata items, got {metadata.Count}");
            Assert.Equal(manga.Title, metadata["title"]);
            Assert.Contains("artist", metadata.Keys);
            Assert.Contains("circle", metadata.Keys);
            Assert.Contains("series", metadata.Keys);

            Assert.NotNull(extractedTags);
            Assert.Equal(tags.Count, extractedTags.Count);
            foreach (var tag in tags)
            {
                Assert.Contains(tag.TagName, extractedTags);
            }
        }

        [Fact]
        public void ProcessMetadataData_ShouldProcessStringTags()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            var tags = _dataGenerator.GenerateTags(5);
            var tagString = string.Join(", ", tags.Select(t => t.TagName));

            var data = new Dictionary<string, object>
            {
                { "title", manga.Title },
                { "artist", _dataGenerator.GenerateArtist().Name },
                { "circle", _dataGenerator.GenerateGroup().Name },
                { "series", _dataGenerator.GenerateSeries().Name },
                { "tags", tagString }
            };

            // Act
            var (metadata, extractedTags) = _metadataReader.ProcessMetadataData(data);

            // Assert
            Assert.NotNull(metadata);
            Assert.True(metadata.Count >= 4, $"Expected at least 4 metadata items, got {metadata.Count}");
            Assert.Equal(manga.Title, metadata["title"]);
            Assert.Contains("artist", metadata.Keys);
            Assert.Contains("circle", metadata.Keys);
            Assert.Contains("series", metadata.Keys);

            Assert.NotNull(extractedTags);
            Assert.Equal(tags.Count, extractedTags.Count);
            foreach (var tag in tags)
            {
                Assert.Contains(tag.TagName, extractedTags);
            }
        }

        [Fact]
        public void ProcessMetadataData_ShouldHandleSpecialMetadataFields()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();

            // Convert DateTimeOffset to DateTime for the test
            var lastViewed = manga.LastViewed.DateTime;
            var lastSearched = manga.LastSearched.DateTime;

            var data = new Dictionary<string, object>
            {
                { "title", manga.Title },
                { "artist", _dataGenerator.GenerateArtist().Name },
                { "authors", string.Join(", ", _dataGenerator.GenerateAuthors(3).Select(a => a.Name)) },
                { "series", _dataGenerator.GenerateSeries().Name },
                { "magazine", _dataGenerator.GenerateMagazine().Name },
                { "publisher", manga.Publisher },
                { "description", manga.Description },
                { "language", manga.Language },
                { "viewcount", manga.ViewCount },
                { "searchcount", manga.SearchCount },
                { "lastviewed", lastViewed },
                { "lastsearched", lastSearched },
                { "characters", string.Join(", ", manga.Characters) },
                { "group", _dataGenerator.GenerateGroup().Name },
                { "event", _dataGenerator.GenerateEvent().Name },
                { "parody", _dataGenerator.GenerateSeries().Name },
                { "sourceurl", manga.SourceUrl },
                { "url", manga.URL }
            };

            // Act
            var (metadata, tags) = _metadataReader.ProcessMetadataData(data);

            // Assert
            Assert.NotNull(metadata);
            Assert.True(metadata.Count >= 15, $"Expected at least 15 metadata items, got {metadata.Count}");

            // Check that all keys were properly processed
            Assert.Equal(manga.Title, metadata["title"]);
            Assert.Contains("artist", metadata.Keys);
            Assert.Contains("authors", metadata.Keys);
            Assert.Contains("series", metadata.Keys);
            Assert.Contains("magazine", metadata.Keys);
            Assert.Equal(manga.Publisher, metadata["publisher"]);
            Assert.Equal(manga.Description, metadata["description"]);
            Assert.Equal(manga.Language, metadata["language"]);
            Assert.Equal(manga.ViewCount, metadata["viewcount"]);
            Assert.Equal(manga.SearchCount, metadata["searchcount"]);

            // Check that date fields were properly processed
            Assert.Contains("lastviewed", metadata.Keys);
            Assert.Contains("lastsearched", metadata.Keys);

            Assert.Empty(tags);
        }

        [Fact]
        public void ProcessMetadataData_ShouldHandleMultipleDataTypes()
        {
            // Arrange - Test with various data types and formats
            var manga = _dataGenerator.GenerateCompleteManga();
            var jsonObj = new
            {
                title = manga.Title,
                artist = new[] { "Artist1", "Artist2", "Artist3" },
                circle = new[] { "Circle1", "Circle2" },
                viewcount = "12345", // String that should be parsed as int
                searchcount = 6789,  // Direct int
                lastviewed = DateTime.UtcNow.ToString("o"),
                tags = new[] { "tag1", "tag2", "tag3", "tag4", "tag5" }
            };

            var json = JsonSerializer.Serialize(jsonObj);
            var data = JsonSerializer.Deserialize<Dictionary<string, object>>(json);

            // Act
            var (metadata, extractedTags) = _metadataReader.ProcessMetadataData(data);

            // Assert
            Assert.NotNull(metadata);
            Assert.True(metadata.Count >= 6, $"Expected at least 6 metadata items, got {metadata.Count}");

            // Check array fields were joined with commas
            Assert.Contains("artist", metadata.Keys);
            Assert.Contains("Artist1", metadata["artist"].ToString());
            Assert.Contains("Artist2", metadata["artist"].ToString());
            Assert.Contains("Artist3", metadata["artist"].ToString());

            Assert.Contains("circle", metadata.Keys);
            Assert.Contains("Circle1", metadata["circle"].ToString());
            Assert.Contains("Circle2", metadata["circle"].ToString());

            // Check numeric fields were parsed correctly
            Assert.Equal(12345, metadata["viewcount"]);
            Assert.Equal(6789, metadata["searchcount"]);

            // Check date field was parsed correctly
            Assert.Contains("lastviewed", metadata.Keys);

            // Check tags were extracted correctly
            Assert.NotNull(extractedTags);
            Assert.Equal(5, extractedTags.Count);
            Assert.Contains("tag1", extractedTags);
            Assert.Contains("tag2", extractedTags);
            Assert.Contains("tag3", extractedTags);
            Assert.Contains("tag4", extractedTags);
            Assert.Contains("tag5", extractedTags);
        }

        [Fact]
        public void ProcessMetadataData_ShouldHandleEnumKeys()
        {
            // Arrange - Test with keys that match our enum values
            var data = new Dictionary<string, object>
            {
                { "Artist", "Test Artist" },
                { "Title", "Test Title" },
                { "SourceUrl", "https://example.com" },
                { "ViewCount", 100 },
                { "Tags", new[] { "tag1", "tag2", "tag3" } }
            };

            // Convert the dictionary to JSON and back to ensure proper JsonElement handling
            var json = JsonSerializer.Serialize(data);
            var jsonData = JsonSerializer.Deserialize<Dictionary<string, object>>(json);

            // Act
            var (metadata, extractedTags) = _metadataReader.ProcessMetadataData(jsonData);

            // Assert
            Assert.NotNull(metadata);
            Assert.Equal(4, metadata.Count);

            // Check that enum keys were properly processed (case-insensitive)
            Assert.Equal("Test Artist", metadata["artist"]);
            Assert.Equal("Test Title", metadata["title"]);
            Assert.Equal("https://example.com", metadata["sourceurl"]);
            Assert.Equal(100, metadata["viewcount"]);

            // Check tags were extracted correctly
            Assert.NotNull(extractedTags);
            Assert.Equal(3, extractedTags.Count);
            Assert.Contains("tag1", extractedTags);
            Assert.Contains("tag2", extractedTags);
            Assert.Contains("tag3", extractedTags);
        }

        [Fact]
        public void ProcessMetadataData_ShouldHandleUnknownKeys()
        {
            // Arrange - Test with keys that don't match our enum values
            var data = new Dictionary<string, object>
            {
                { "Title", "Test Title" },
                { "UnknownKey1", "Unknown Value 1" },
                { "UnknownKey2", 123 },
                { "CustomMetadata", new[] { "value1", "value2" } }
            };

            // Convert the dictionary to JSON and back to ensure proper JsonElement handling
            var json = JsonSerializer.Serialize(data);
            var jsonData = JsonSerializer.Deserialize<Dictionary<string, object>>(json);

            // Act
            var (metadata, extractedTags) = _metadataReader.ProcessMetadataData(jsonData);

            // Assert
            Assert.NotNull(metadata);
            Assert.Equal(4, metadata.Count);

            // Check that known keys were processed
            Assert.Equal("Test Title", metadata["title"]);



            // Find the key that should match "unknownkey1" (case-insensitive)
            var unknownKey1 = metadata.Keys.FirstOrDefault(k => string.Equals(k, "unknownkey1", StringComparison.OrdinalIgnoreCase));
            var unknownKey2 = metadata.Keys.FirstOrDefault(k => string.Equals(k, "unknownkey2", StringComparison.OrdinalIgnoreCase));
            var customMetadataKey = metadata.Keys.FirstOrDefault(k => string.Equals(k, "custommetadata", StringComparison.OrdinalIgnoreCase));

            Assert.NotNull(unknownKey1);
            Assert.NotNull(unknownKey2);
            Assert.NotNull(customMetadataKey);

            // Check that unknown keys were preserved as-is
            // Since the values are JsonElement objects, we need to compare their string representations
            Assert.Equal("Unknown Value 1", metadata[unknownKey1].ToString());

            // For numeric values, we need to parse the string representation
            var unknownKey2Value = metadata[unknownKey2].ToString();
            Assert.Equal(123, int.Parse(unknownKey2Value));

            // No tags should be extracted
            Assert.Empty(extractedTags);
        }

        [Fact]
        public async Task ExtractMetadataAsync_ShouldExtractJsonMetadata()
        {
            // Arrange
            var tempFilePath = Path.GetTempFileName() + ".cbz";
            try
            {
                // Create a test manga with realistic data
                var manga = _dataGenerator.GenerateCompleteManga();
                var artists = _dataGenerator.GenerateArtists(2);
                var tags = _dataGenerator.GenerateTags(8);
                var series = _dataGenerator.GenerateSeries();
                var group = _dataGenerator.GenerateGroup();
                var eventData = _dataGenerator.GenerateEvent();

                // Create JSON metadata
                var jsonObj = new
                {
                    title = manga.Title,
                    artist = artists[0].Name,
                    circle = group.Name,
                    event_ = eventData.Name,
                    series = series.Name,
                    description = manga.Description.Replace("\r", "").Replace("\n", " "),
                    language = manga.Language,
                    publisher = manga.Publisher,
                    sourceUrl = manga.SourceUrl,
                    viewCount = manga.ViewCount,
                    searchCount = manga.SearchCount,
                    lastViewed = manga.LastViewed.ToString("o"),
                    tags = tags.Select(t => t.TagName).ToArray()
                };

                var json = JsonSerializer.Serialize(jsonObj, new JsonSerializerOptions { WriteIndented = true });

                // Create a test archive with metadata
                using (var archive = ZipArchive.Create())
                {
                    // Add metadata file
                    archive.AddEntry("metadata.json", new MemoryStream(Encoding.UTF8.GetBytes(json)));

                    // Add some dummy image files
                    for (int i = 1; i <= 5; i++)
                    {
                        var dummyImage = new byte[100]; // Just a dummy byte array
                        archive.AddEntry($"page{i:000}.jpg", new MemoryStream(dummyImage));
                    }

                    // Save the archive
                    archive.SaveTo(tempFilePath, CompressionType.Deflate);
                }

                // Act
                var result = await _metadataReader.ExtractMetadataAsync(tempFilePath);

                // Assert
                Assert.NotNull(result);
                Assert.True(result.Count >= 10, $"Expected at least 10 metadata items, got {result.Count}");
                Assert.Equal(manga.Title, result["title"]);
                Assert.Equal(artists[0].Name, result["artist"]);
                Assert.Equal(group.Name, result["circle"]);
                Assert.Equal(series.Name, result["series"]);

                // Check that tags were extracted
                Assert.True(result.ContainsKey("tags"));
                var extractedTags = result["tags"] as List<string>;
                Assert.NotNull(extractedTags);
                Assert.Equal(tags.Count, extractedTags.Count);
                foreach (var tag in tags)
                {
                    Assert.Contains(tag.TagName, extractedTags);
                }
            }
            finally
            {
                // Clean up
                if (File.Exists(tempFilePath))
                {
                    File.Delete(tempFilePath);
                }
            }
        }

        [Fact]
        public async Task ExtractMetadataAsync_ShouldExtractYamlMetadata()
        {
            // Arrange
            var tempFilePath = Path.GetTempFileName() + ".cbz";
            try
            {
                // Create a test manga with realistic data
                var manga = _dataGenerator.GenerateCompleteManga();
                var artists = _dataGenerator.GenerateArtists(3);
                var tags = _dataGenerator.GenerateTags(10);
                var series = _dataGenerator.GenerateSeries();
                var groupName = _dataGenerator.GenerateGroup().Name;

                // Create YAML metadata with proper formatting
                var yaml = "title: \"" + manga.Title.Replace("\"", "\\\"") + "\"\n" +
                           "artist: \"" + artists[0].Name.Replace("\"", "\\\"") + "\"\n" +
                           "circle: \"" + groupName.Replace("\"", "\\\"") + "\"\n" +
                           "series: \"" + series.Name.Replace("\"", "\\\"") + "\"\n" +
                           "description: \"" + manga.Description.Replace("\r", "").Replace("\n", " ").Replace("\"", "\\\"") + "\"\n" +
                           "language: \"" + manga.Language + "\"\n" +
                           "publisher: \"" + manga.Publisher.Replace("\"", "\\\"") + "\"\n" +
                           "viewcount: " + manga.ViewCount + "\n" +
                           "searchcount: " + manga.SearchCount + "\n" +
                           "tags:\n";

                // Add tags with proper indentation
                foreach (var tag in tags)
                {
                    yaml += "  - " + tag.TagName + "\n";
                }

                // Create a test archive with metadata
                using (var archive = ZipArchive.Create())
                {
                    // Add metadata file
                    archive.AddEntry("info.yaml", new MemoryStream(Encoding.UTF8.GetBytes(yaml)));

                    // Add some dummy image files
                    for (int i = 1; i <= 10; i++)
                    {
                        var dummyImage = new byte[100]; // Just a dummy byte array
                        archive.AddEntry($"page{i:000}.jpg", new MemoryStream(dummyImage));
                    }

                    // Save the archive
                    archive.SaveTo(tempFilePath, CompressionType.Deflate);
                }

                // Act
                var result = await _metadataReader.ExtractMetadataAsync(tempFilePath);

                // Assert
                Assert.NotNull(result);
                Assert.True(result.Count >= 8, $"Expected at least 8 metadata items, got {result.Count}");
                Assert.Equal(manga.Title, result["title"]);
                Assert.Contains("artist", result.Keys);
                Assert.Contains("circle", result.Keys);
                Assert.Contains("series", result.Keys);

                // Check that tags were extracted
                Assert.True(result.ContainsKey("tags"));
                var extractedTags = result["tags"] as List<string>;
                Assert.NotNull(extractedTags);
                Assert.Equal(tags.Count, extractedTags.Count);
                foreach (var tag in tags)
                {
                    Assert.Contains(tag.TagName, extractedTags);
                }
            }
            finally
            {
                // Clean up
                if (File.Exists(tempFilePath))
                {
                    File.Delete(tempFilePath);
                }
            }
        }

        [Fact]
        public async Task ExtractMetadataAsync_ShouldHandleNoMetadataFile()
        {
            // Arrange
            var tempFilePath = Path.GetTempFileName() + ".cbz";
            try
            {
                // Create a test manga with realistic data
                var manga = _dataGenerator.GenerateCompleteManga();

                // Create a test archive without metadata
                using (var archive = ZipArchive.Create())
                {
                    // Add some dummy image files
                    for (int i = 1; i <= 5; i++)
                    {
                        var dummyImage = new byte[100]; // Just a dummy byte array
                        archive.AddEntry($"page{i:000}.jpg", new MemoryStream(dummyImage));
                    }

                    // Save the archive
                    archive.SaveTo(tempFilePath, CompressionType.Deflate);
                }

                // Act
                var result = await _metadataReader.ExtractMetadataAsync(tempFilePath);

                // Assert
                Assert.NotNull(result);
                Assert.Empty(result);
            }
            finally
            {
                // Clean up
                if (File.Exists(tempFilePath))
                {
                    File.Delete(tempFilePath);
                }
            }
        }

        [Fact]
        public async Task ExtractMetadataAsync_ShouldHandleInvalidFile()
        {
            // Arrange - Test with a non-existent file
            var nonExistentFilePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + ".cbz");

            // Act
            var result = await _metadataReader.ExtractMetadataAsync(nonExistentFilePath);

            // Assert
            Assert.NotNull(result);
            Assert.Empty(result);
        }

        [Fact]
        public async Task ExtractMetadataAsync_ShouldHandleUnsupportedFileFormat()
        {
            // Arrange - Test with an unsupported file format
            var tempFilePath = Path.GetTempFileName() + ".txt";
            try
            {
                // Create a dummy text file
                File.WriteAllText(tempFilePath, "This is not an archive file");

                // Act
                var result = await _metadataReader.ExtractMetadataAsync(tempFilePath);

                // Assert
                Assert.NotNull(result);
                Assert.Empty(result);
            }
            finally
            {
                // Clean up
                if (File.Exists(tempFilePath))
                {
                    File.Delete(tempFilePath);
                }
            }
        }
    }
}