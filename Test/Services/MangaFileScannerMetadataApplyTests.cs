using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Enums;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerMetadataApplyTests(ITestOutputHelper output) : MangaFileScannerBaseTests(output)
    {
        private async Task InvokeApplyMetadataToMangaAsync(Dictionary<string, object> metadata, Manga manga)
        {
            // Get the private method using reflection
            var methodInfo = Scanner.GetType().GetMethod("ApplyMetadataToMangaAsync",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            if (methodInfo == null)
            {
                throw new InvalidOperationException("ApplyMetadataToMangaAsync method not found");
            }

            // Execute the method
            await (Task)methodInfo.Invoke(Scanner, new object[] { metadata, manga });
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyTitleAsync()
        {
            // Arrange
            var manga = new Manga
            {
                Title = "Original Title"
            };

            var metadata = new Dictionary<string, object>
            {
                { "title", "New Title From Metadata" }
            };

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.Title.Should().Be("New Title From Metadata");

            // Verify log message
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Debug,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString().Contains("Setting title from metadata")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyArtistAsync()
        {
            // Arrange
            var manga = new Manga
            {
                MangaArtists = new List<MangaArtist>()
            };

            var metadata = new Dictionary<string, object>
            {
                { "artist", "Artist1, Artist2" }
            };

            // Setup repository to return null for artists (creating new ones)
            RepositoryMock
                .Setup(r => r.GetArtistByNameAsync(It.IsAny<string>()))
                .ReturnsAsync((string name) => null);

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.MangaArtists.Should().HaveCount(2);
            manga.MangaArtists.Select(a => a.Artist.Name).Should().Contain(["Artist1", "Artist2"]);

            // Verify repository calls
            RepositoryMock.Verify(r => r.GetArtistByNameAsync("Artist1"), Times.Once);
            RepositoryMock.Verify(r => r.GetArtistByNameAsync("Artist2"), Times.Once);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyMagazineAsync()
        {
            // Arrange
            var manga = new Manga
            {
                MangaMagazines = []
            };

            var metadata = new Dictionary<string, object>
            {
                { "magazine", "Monthly Magazine" }
            };

            // Setup repository to return existing magazine
            var existingMagazine = new Magazine
            {
                MagazineId = 1,
                Name = "Monthly Magazine"
            };

            RepositoryMock
                .Setup(r => r.GetMagazineByNameAsync("Monthly Magazine"))
                .ReturnsAsync(existingMagazine);

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.MangaMagazines.Should().HaveCount(1);
            manga.MangaMagazines.First().Magazine.Should().Be(existingMagazine);

            // Verify repository calls
            RepositoryMock.Verify(r => r.GetMagazineByNameAsync("Monthly Magazine"), Times.Once);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplySourceUrlAsync()
        {
            // Arrange
            var manga = new Manga();

            var metadata = new Dictionary<string, object>
            {
                { "source_url", "https://example.com/manga/123" }
            };

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.SourceUrl.Should().Be("https://example.com/manga/123");
            manga.Source.Should().BeNull();
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplySourceAndExtractSiteNameAsync()
        {
            // Arrange
            var manga = new Manga();

            var metadata = new Dictionary<string, object>
            {
                { "source", "https://mangasite.com/title/12345" }
            };

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.SourceUrl.Should().Be("https://mangasite.com/title/12345");
            manga.Source.Should().Be("mangasite");
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyPublisherAsync()
        {
            // Arrange
            var manga = new Manga();

            var metadata = new Dictionary<string, object>
            {
                { "publisher", "Test Publisher" }
            };

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.Publisher.Should().Be("Test Publisher");
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyDescriptionAsync()
        {
            // Arrange
            var manga = new Manga();

            var metadata = new Dictionary<string, object>
            {
                { "description", "This is a test description for the manga." }
            };

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.Description.Should().Be("This is a test description for the manga.");
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyParodiesAsync()
        {
            // Arrange
            var manga = new Manga();

            var metadata = new Dictionary<string, object>
            {
                { "parody", "Series A, Series B" }
            };

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.Parodies.Should().NotBeNull();
            manga.Parodies.Should().HaveCount(2);
            manga.Parodies.Should().Contain(["Series A", "Series B"]);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyAuthorsAsync()
        {
            // Arrange
            var manga = new Manga
            {
                MangaAuthors = []
            };

            var metadata = new Dictionary<string, object>
            {
                { "authors", "Author A, Author B" }
            };

            // Setup repository to return null for authors (creating new ones)
            RepositoryMock
                .Setup(r => r.GetAuthorByNameAsync(It.IsAny<string>()))
                .ReturnsAsync((string name) => null);

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.MangaAuthors.Should().HaveCount(2);
            manga.MangaAuthors.Select(a => a.Author.Name).Should().Contain(["Author A", "Author B"]);

            // Verify repository calls
            RepositoryMock.Verify(r => r.GetAuthorByNameAsync("Author A"), Times.Once);
            RepositoryMock.Verify(r => r.GetAuthorByNameAsync("Author B"), Times.Once);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyCharactersAsync()
        {
            // Arrange
            var manga = new Manga();

            var metadata = new Dictionary<string, object>
            {
                { "characters", "Character A, Character B" }
            };

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.Characters.Should().NotBeNull();
            manga.Characters.Should().HaveCount(2);
            manga.Characters.Should().Contain(["Character A", "Character B"]);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyGroupAsync()
        {
            // Arrange
            var manga = new Manga
            {
                MangaGroups = []
            };

            var metadata = new Dictionary<string, object>
            {
                { "group", "Test Group" }
            };

            // Setup repository to return existing group
            var existingGroup = new MangaReaderAPI.Data.Models.Group
            {
                Name = "Test Group"
            };

            RepositoryMock
                .Setup(r => r.GetGroupByNameAsync("Test Group"))
                .ReturnsAsync(existingGroup);

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.MangaGroups.Should().HaveCount(1);
            manga.MangaGroups.First().Group.Should().Be(existingGroup);

            // Verify repository calls
            RepositoryMock.Verify(r => r.GetGroupByNameAsync("Test Group"), Times.Once);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyEventAsync()
        {
            // Arrange
            var manga = new Manga
            {
                MangaEvents = []
            };

            var metadata = new Dictionary<string, object>
            {
                { "event", "Comic Market 101" }
            };

            // Setup repository to return null for events (creating new ones)
            RepositoryMock
                .Setup(r => r.GetEventByNameAsync(It.IsAny<string>()))
                .ReturnsAsync((string name) => null);

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.MangaEvents.Should().HaveCount(1);
            manga.MangaEvents.First().Event.Name.Should().Be("Comic Market 101");

            // Verify repository calls
            RepositoryMock.Verify(r => r.GetEventByNameAsync("Comic Market 101"), Times.Once);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplySeriesAsync()
        {
            // Arrange
            var manga = new Manga
            {
                MangaSeries = []
            };

            var metadata = new Dictionary<string, object>
            {
                { "series", "Test Series" }
            };

            // Setup repository to return existing series
            var existingSeries = new Series
            {
                SeriesId = 1,
                Name = "Test Series"
            };

            RepositoryMock
                .Setup(r => r.GetSeriesByNameAsync("Test Series"))
                .ReturnsAsync(existingSeries);

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.MangaSeries.Should().HaveCount(1);
            manga.MangaSeries.First().Series.Should().Be(existingSeries);

            // Verify repository calls
            RepositoryMock.Verify(r => r.GetSeriesByNameAsync("Test Series"), Times.Once);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyLanguageAsync()
        {
            // Arrange
            var manga = new Manga();

            var metadata = new Dictionary<string, object>
            {
                { "language", "japanese" }
            };

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.Language.Should().Be("japanese");
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyViewAndSearchCountsAsync()
        {
            // Arrange
            var manga = new Manga();

            var metadata = new Dictionary<string, object>
            {
                { "view_count", 100 },
                { "search_count", 50 }
            };

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.ViewCount.Should().Be(100);
            manga.SearchCount.Should().Be(50);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldApplyDateFieldsAsync()
        {
            // Arrange
            var manga = new Manga();

            var now = DateTimeOffset.Now;
            var metadata = new Dictionary<string, object>
            {
                { "last_viewed", now },
                { "last_searched", now }
            };

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert - dates are now set in the metadata (only verify that they're not default values)
            manga.LastViewed.Should().NotBe(default);
            manga.LastSearched.Should().NotBe(default);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldHandleAllMetadataTypesAsync()
        {
            // Arrange
            var manga = new Manga
            {
                MangaArtists = [],
                MangaAuthors = [],
                MangaGroups = [],
                MangaSeries = []
            };

            var now = DateTime.UtcNow;
            var metadata = new Dictionary<string, object>
            {
                { "title", "Complete Metadata Test" },
                { "artist", "Test Artist" },
                { "source", "https://example.com/manga/123" },
                { "description", "Test description" },
                { "publisher", "Test Publisher" },
                { "language", "english" },
                { "parody", "Test Parody" },
                { "characters", "Character A, Character B" },
                { "group", "Test Group" },
                { "series", "Test Series" },
                { "view_count", 200 },
                { "search_count", 100 },
                { "last_viewed", now },
                { "last_searched", now }
            };

            // Setup repository mocks to return null (creating new entities)
            RepositoryMock.Setup(r => r.GetArtistByNameAsync(It.IsAny<string>())).ReturnsAsync((string name) => null);
            RepositoryMock.Setup(r => r.GetGroupByNameAsync(It.IsAny<string>())).ReturnsAsync((string name) => null);
            RepositoryMock.Setup(r => r.GetSeriesByNameAsync(It.IsAny<string>())).ReturnsAsync((string name) => null);

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.Title.Should().Be("Complete Metadata Test");
            manga.MangaArtists.Should().HaveCount(1);
            manga.MangaArtists.First().Artist.Name.Should().Be("Test Artist");
            manga.SourceUrl.Should().Be("https://example.com/manga/123");
            manga.Source.Should().Be("example");
            manga.Description.Should().Be("Test description");
            manga.Publisher.Should().Be("Test Publisher");
            manga.Language.Should().Be("english");
            manga.Parodies.Should().Contain("Test Parody");
            manga.Characters.Should().Contain(new[] { "Character A", "Character B" });
            manga.MangaGroups.Should().HaveCount(1);
            manga.MangaGroups.First().Group.Name.Should().Be("Test Group");
            manga.MangaSeries.Should().HaveCount(1);
            manga.MangaSeries.First().Series.Name.Should().Be("Test Series");
            manga.ViewCount.Should().Be(200);
            manga.SearchCount.Should().Be(100);
            manga.LastViewed.Should().Be(now);
            manga.LastSearched.Should().Be(now);
        }

        [Fact]
        public async Task ApplyMetadataToMangaAsync_ShouldSkipDuplicatesAsync()
        {
            // Arrange
            var existingArtist = new Artist { Name = "Existing Artist" };
            var manga = new Manga
            {
                MangaArtists = [
                    new MangaArtist { Artist = existingArtist }
                ],
                MangaGroups = [
                    new MangaGroup { Group = new MangaReaderAPI.Data.Models.Group { Name = "Existing Group" } }
                ],
                MangaSeries = [
                    new MangaSeries { Series = new Series { Name = "Existing Series" } }
                ]
            };

            var metadata = new Dictionary<string, object>
            {
                { "artist", "Existing Artist, New Artist" },
                { "group", "Existing Group" },
                { "series", "Existing Series, New Series" }
            };

            // Setup repository mocks
            RepositoryMock.Setup(r => r.GetArtistByNameAsync("New Artist")).ReturnsAsync((string name) => null);
            RepositoryMock.Setup(r => r.GetSeriesByNameAsync("New Series")).ReturnsAsync((string name) => null);

            // Act
            await InvokeApplyMetadataToMangaAsync(metadata, manga);

            // Assert
            manga.MangaArtists.Should().HaveCount(2); // Only added the new artist
            manga.MangaArtists.Select(a => a.Artist.Name).Should().Contain(["Existing Artist", "New Artist"]);

            manga.MangaGroups.Should().HaveCount(1); // Did not duplicate existing group
            manga.MangaGroups.First().Group.Name.Should().Be("Existing Group");

            manga.MangaSeries.Should().HaveCount(2); // Added only the new series
            manga.MangaSeries.Select(s => s.Series.Name).Should().Contain(["Existing Series", "New Series"]);
        }
    }
}