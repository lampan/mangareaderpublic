using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Integration")]
    [Trait("Category", "SearchSuggestions")]
    public class SearchSuggestionsTests : IntegrationTestBase
    {
        public SearchSuggestionsTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        protected override bool ResetDatabaseBeforeTest => true;

        protected override async Task SeedDatabase(AppDbContext dbContext)
        {
            // Use unique suffixes to avoid conflicts with base seed data
            var suffix = Guid.NewGuid().ToString()[..6];

            // Create test tags with different prefixes
            var tags = new[]
            {
                new Tag { TagName = $"schoolgirl_{suffix}", Prefix = "female" },
                new Tag { TagName = $"teacher_{suffix}", Prefix = "female" },
                new Tag { TagName = $"school uniform_{suffix}", Prefix = "female" },
                new Tag { TagName = $"shota_{suffix}", Prefix = "male" },
                new Tag { TagName = $"glasses_{suffix}", Prefix = "other" }
            };
            dbContext.Tags.AddRange(tags);

            // Create test artists
            var artists = new[]
            {
                new Artist { Name = $"Tomoe_{suffix}" },
                new Artist { Name = $"Tommy_{suffix}" },
                new Artist { Name = $"Sakura_{suffix}" }
            };
            dbContext.Artists.AddRange(artists);

            // Create test authors
            var authors = new[]
            {
                new Author { Name = $"Tomoyuki_{suffix}" },
                new Author { Name = $"Tanaka_{suffix}" }
            };
            dbContext.Authors.AddRange(authors);

            // Create test series
            var series = new[]
            {
                new Series { Name = $"Tokyo Ghoul_{suffix}" },
                new Series { Name = $"Toradora_{suffix}" }
            };
            dbContext.Series.AddRange(series);

            // Create test groups
            var groups = new[]
            {
                new Group { Name = $"Team Tomato_{suffix}" },
                new Group { Name = $"Golden Apple_{suffix}" }
            };
            dbContext.Groups.AddRange(groups);

            // Create test characters
            var characters = new[]
            {
                new Character { Name = $"Tomoko_{suffix}" },
                new Character { Name = $"Tomo-chan_{suffix}" }
            };
            dbContext.Characters.AddRange(characters);

            await dbContext.SaveChangesAsync();

            // Create a test manga with parodies and link entities
            var manga = new Manga
            {
                Title = $"Test Manga_{suffix}",
                FilePath = $"/test/path_{suffix}.zip",
                Parodies = new List<string> { $"Touhou_{suffix}", $"Toriko_{suffix}" }
            };
            dbContext.Mangas.Add(manga);
            await dbContext.SaveChangesAsync();

            // Link manga to tags, artists, etc. for count testing
            dbContext.MangaTags.Add(new MangaTag { MangaId = manga.MangaId, TagId = tags[0].TagId });
            dbContext.MangaTags.Add(new MangaTag { MangaId = manga.MangaId, TagId = tags[1].TagId });
            dbContext.MangaArtists.Add(new MangaArtist { MangaId = manga.MangaId, ArtistId = artists[0].ArtistId });
            dbContext.MangaAuthors.Add(new MangaAuthor { MangaId = manga.MangaId, AuthorId = authors[0].AuthorId });
            dbContext.MangaSeries.Add(new MangaSeries { MangaId = manga.MangaId, SeriesId = series[0].SeriesId });
            dbContext.MangaGroups.Add(new MangaGroup { MangaId = manga.MangaId, GroupId = groups[0].Id });
            dbContext.MangaCharacters.Add(new MangaCharacter { MangaId = manga.MangaId, CharacterId = characters[0].CharacterId });

            await dbContext.SaveChangesAsync();

            // Store suffix for use in tests
            _testSuffix = suffix;
        }

        private string _testSuffix = string.Empty;

        [Fact]
        public async Task GetSearchSuggestions_WithEmptyQuery_ReturnsEmptyList()
        {
            // Act
            var response = await Client.GetAsync("/api/Manga/search/suggestions?query=");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var suggestions = await response.Content.ReadFromJsonAsync<List<SearchSuggestionDTO>>();
            suggestions.Should().NotBeNull();
            suggestions.Should().BeEmpty();
        }

        [Fact]
        public async Task GetSearchSuggestions_WithValidQuery_ReturnsSuggestions()
        {
            // Act - search using our unique suffix which matches test data
            var response = await Client.GetAsync($"/api/Manga/search/suggestions?query={_testSuffix}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var suggestions = await response.Content.ReadFromJsonAsync<List<SearchSuggestionDTO>>();
            suggestions.Should().NotBeNull();
            suggestions.Should().NotBeEmpty();

            // Should have suggestions from multiple types (all our test data has the suffix)
            var types = suggestions!.Select(s => s.Type).Distinct().ToList();
            types.Should().Contain("artist");
            types.Should().Contain("author");
            types.Should().Contain("series");
            types.Should().Contain("group");
            types.Should().Contain("character");
            types.Should().Contain("parody");
        }

        [Fact]
        public async Task GetSearchSuggestions_ForTags_ReturnsCorrectPrefix()
        {
            // Act - search for tags with our suffix
            var response = await Client.GetAsync($"/api/Manga/search/suggestions?query=schoolgirl_{_testSuffix}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var suggestions = await response.Content.ReadFromJsonAsync<List<SearchSuggestionDTO>>();
            suggestions.Should().NotBeNull();

            var tagSuggestions = suggestions!.Where(s => s.Type == "tag").ToList();
            tagSuggestions.Should().NotBeEmpty();

            // Verify tags have the correct prefix in SearchTerm
            var schoolgirlSuggestion = tagSuggestions.FirstOrDefault(s => s.Value.StartsWith("schoolgirl_"));
            schoolgirlSuggestion.Should().NotBeNull();
            schoolgirlSuggestion!.Prefix.Should().Be("female");
            schoolgirlSuggestion.SearchTerm.Should().StartWith("female:schoolgirl_");
        }

        [Fact]
        public async Task GetSearchSuggestions_ForArtist_ReturnsCorrectSearchTerm()
        {
            // Act - search for artist with suffix
            var response = await Client.GetAsync($"/api/Manga/search/suggestions?query=Tomoe_{_testSuffix}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var suggestions = await response.Content.ReadFromJsonAsync<List<SearchSuggestionDTO>>();
            suggestions.Should().NotBeNull();

            var artistSuggestion = suggestions!.FirstOrDefault(s => s.Type == "artist" && s.Value.StartsWith("Tomoe_"));
            artistSuggestion.Should().NotBeNull();
            artistSuggestion!.SearchTerm.Should().StartWith("artist:Tomoe_");
        }

        [Fact]
        public async Task GetSearchSuggestions_IncludesMangaCount()
        {
            // Act - search for artist with suffix
            var response = await Client.GetAsync($"/api/Manga/search/suggestions?query=Tomoe_{_testSuffix}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var suggestions = await response.Content.ReadFromJsonAsync<List<SearchSuggestionDTO>>();
            suggestions.Should().NotBeNull();

            var artistSuggestion = suggestions!.FirstOrDefault(s => s.Type == "artist" && s.Value.StartsWith("Tomoe_"));
            artistSuggestion.Should().NotBeNull();
            artistSuggestion!.Count.Should().Be(1); // We linked 1 manga to Tomoe
        }

        [Fact]
        public async Task GetSearchSuggestions_RespectsLimitPerType()
        {
            // Act - request only 2 per type using suffix
            var response = await Client.GetAsync($"/api/Manga/search/suggestions?query={_testSuffix}&limitPerType=2");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var suggestions = await response.Content.ReadFromJsonAsync<List<SearchSuggestionDTO>>();
            suggestions.Should().NotBeNull();

            // Each type should have at most 2 results
            var groupedByType = suggestions!.GroupBy(s => s.Type);
            foreach (var group in groupedByType)
            {
                group.Count().Should().BeLessThanOrEqualTo(2, $"Type '{group.Key}' should have at most 2 results");
            }
        }

        [Fact]
        public async Task GetSearchSuggestions_IsCaseInsensitive()
        {
            // Act - search with uppercase suffix
            var response = await Client.GetAsync($"/api/Manga/search/suggestions?query={_testSuffix.ToUpper()}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var suggestions = await response.Content.ReadFromJsonAsync<List<SearchSuggestionDTO>>();
            suggestions.Should().NotBeNull();
            suggestions.Should().NotBeEmpty(); // Should find our test data despite case difference
        }

        [Fact]
        public async Task GetSearchSuggestions_ForParody_ReturnsCorrectSearchTerm()
        {
            // Act - search for parody with suffix
            var response = await Client.GetAsync($"/api/Manga/search/suggestions?query=Touhou_{_testSuffix}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var suggestions = await response.Content.ReadFromJsonAsync<List<SearchSuggestionDTO>>();
            suggestions.Should().NotBeNull();

            var parodySuggestion = suggestions!.FirstOrDefault(s => s.Type == "parody" && s.Value.StartsWith("Touhou_"));
            parodySuggestion.Should().NotBeNull();
            parodySuggestion!.SearchTerm.Should().StartWith("parody:Touhou_");
            parodySuggestion.Count.Should().Be(1);
        }

        [Fact]
        public async Task GetSearchSuggestions_StartsWithMatchesFirst()
        {
            // Act - search for "Tom" which should match Tomoe and Tommy with suffix
            var response = await Client.GetAsync($"/api/Manga/search/suggestions?query=Tom");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var suggestions = await response.Content.ReadFromJsonAsync<List<SearchSuggestionDTO>>();
            suggestions.Should().NotBeNull();

            // Artist suggestions should include our test artists
            var artistSuggestions = suggestions!.Where(s => s.Type == "artist").ToList();
            artistSuggestions.Should().NotBeEmpty();

            // First artist should start with "Tom"
            var firstArtist = artistSuggestions.First();
            firstArtist.Value.ToLower().Should().StartWith("tom");
        }
    }
}
