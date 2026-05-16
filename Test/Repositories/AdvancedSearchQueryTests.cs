using Hangfire;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderV3API.Data.Repositories;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Test.Helpers;
using Xunit;

namespace Test.Repositories
{
    [Trait("Category", "MangaRepository")]
    [Collection("PostgreSqlContainer")]
    public class AdvancedSearchQueryTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private AppDbContext _context = null!;
        private MangaRepository _repository = null!;
        private readonly MangaTestDataGenerator _dataGenerator;

        public AdvancedSearchQueryTests(PostgreSqlContainerFixture fixture)
        {
            _fixture = fixture;
            _dataGenerator = new MangaTestDataGenerator();
        }

        public async Task InitializeAsync()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            _context = new AppDbContext(options);
            await _fixture.CleanDatabaseAsync(_context);

            var loggerFactory = new LoggerFactory();
            var repoLogger = loggerFactory.CreateLogger<MangaRepository>();
            var dbQueryLogger = loggerFactory.CreateLogger<DatabaseQuery<Manga>>();

            var contextFactory = new TestDbContextFactory(options);
            var dbQuery = new DatabaseQuery<Manga>(contextFactory, dbQueryLogger);

            _repository = new MangaRepository(
                dbQuery,
                repoLogger,
                new Mock<ICacheService>().Object,
                new Mock<IMangaRelationshipHandler>().Object,
                new Mock<IBackgroundJobClient>().Object);

            await SeedDataAsync();
        }

        public async Task DisposeAsync()
        {
            if (_context != null)
            {
                await _context.DisposeAsync();
            }
        }

        private async Task SeedDataAsync()
        {
            // Use the generator for base properties
            var manga1 = _dataGenerator.GenerateCompleteManga();
            manga1.Title = "Sunrise Beach";
            manga1.Description = "A story about summer";
            manga1.Language = "English";
            manga1.MangaArtists = null; // Clear auto-generated
            manga1.MangaTags = null;

            var artist1 = new Artist { Name = "Akino" };
            var tag1 = new Tag { TagName = "summer" };
            var tag2 = new Tag { TagName = "beach" };
            var tag3 = new Tag { TagName = "swimsuit", Prefix = "female" };

            var manga2 = _dataGenerator.GenerateCompleteManga();
            manga2.Title = "Winter Glow";
            manga2.Description = "Cold days";
            manga2.Language = "Japanese";
            manga2.Parodies = ["Naruto"];
            manga2.MangaArtists = null;
            manga2.MangaTags = null;

            var artist2 = new Artist { Name = "Fuyu" };
            var tag4 = new Tag { TagName = "winter" };
            var tag5 = new Tag { TagName = "bondage", Prefix = "female" };
            var magazine = new Magazine { Name = "Weekly Alpha" };

            _context.Mangas.AddRange(manga1, manga2);
            await _context.SaveChangesAsync();

            // Add relationships manually to bypass repository logic
            _context.MangaArtists.AddRange(
                new MangaArtist { Artist = artist1, MangaId = manga1.MangaId },
                new MangaArtist { Artist = artist2, MangaId = manga2.MangaId }
            );

            _context.MangaTags.AddRange(
                new MangaTag { Tag = tag1, MangaId = manga1.MangaId },
                new MangaTag { Tag = tag2, MangaId = manga1.MangaId },
                new MangaTag { Tag = tag3, MangaId = manga1.MangaId },
                new MangaTag { Tag = tag4, MangaId = manga2.MangaId },
                new MangaTag { Tag = tag5, MangaId = manga2.MangaId }
            );

            _context.MangaMagazines.Add(
                new MangaMagazine { MangaId = manga2.MangaId, Magazine = magazine }
            );

            await _context.SaveChangesAsync();
        }

        [Fact]
        public async Task AdvancedSearch_WithArtistNamespace_ReturnsCorrectManga()
        {
            var request = new AdvancedSearchRequest { Query = "artist:Akino" };
            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            Assert.Single(items);
            Assert.Equal("Sunrise Beach", items[0].Title);
        }

        [Fact]
        public async Task AdvancedSearch_WithExclusion_ReturnsCorrectManga()
        {
            var request = new AdvancedSearchRequest { Query = "-winter" };
            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            Assert.Single(items);
            Assert.Equal("Sunrise Beach", items[0].Title);
        }

        [Fact]
        public async Task AdvancedSearch_WithFemaleNamespace_ReturnsCorrectManga()
        {
            var request = new AdvancedSearchRequest { Query = "f:swimsuit" };
            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            Assert.Single(items);
            Assert.Equal("Sunrise Beach", items[0].Title);
        }

        [Fact]
        public async Task AdvancedSearch_WithLanguage_ReturnsCorrectManga()
        {
            var request = new AdvancedSearchRequest { Query = "l:japanese" };
            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            Assert.Single(items);
            Assert.Equal("Winter Glow", items[0].Title);
        }

        [Fact]
        public async Task AdvancedSearch_CombinedQuery_ReturnsCorrectManga()
        {
            var request = new AdvancedSearchRequest { Query = "beach -f:bondage l:english" };
            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            Assert.Single(items);
            Assert.Equal("Sunrise Beach", items[0].Title);
        }

        [Fact]
        public async Task AdvancedSearch_ExactTagMatch_ReturnsCorrectManga()
        {
            // "beach" matches "beach"
            var request1 = new AdvancedSearchRequest { Query = "tag:beach$" };
            var (items1, _) = await _repository.AdvancedSearchAsync(request1);
            Assert.Single(items1);

            // "beac$" doesn't match "beach"
            var request2 = new AdvancedSearchRequest { Query = "tag:beac$" };
            var (items2, _) = await _repository.AdvancedSearchAsync(request2);
            Assert.Empty(items2);
        }

        [Fact]
        public async Task AdvancedSearch_WildcardMatch_ReturnsCorrectManga()
        {
            var request = new AdvancedSearchRequest { Query = "artist:Aki*" };
            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            Assert.Single(items);
            Assert.Equal("Sunrise Beach", items[0].Title);
        }

        [Fact]
        public async Task AdvancedSearch_OrQuery_ShouldReturnUnionWithoutTranslationErrors()
        {
            var request = new AdvancedSearchRequest { Query = "~sunrise ~winter" };

            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            Assert.Equal(2, totalCount);
            Assert.Contains(items, m => m.Title == "Sunrise Beach");
            Assert.Contains(items, m => m.Title == "Winter Glow");
        }

        [Fact]
        public async Task AdvancedSearch_OrQuery_WithNamespaces_ShouldReturnUnionAcrossNamespaces()
        {
            var request = new AdvancedSearchRequest { Query = "~artist:Akino ~f:bondage" };

            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            Assert.Equal(2, totalCount);
            Assert.Contains(items, m => m.Title == "Sunrise Beach");
            Assert.Contains(items, m => m.Title == "Winter Glow");
        }

        [Fact]
        public async Task AdvancedSearch_ExclusionParodyNamespace_ShouldExcludeParodiesFieldMatches()
        {
            var request = new AdvancedSearchRequest { Query = "-parody:naruto" };

            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            Assert.Single(items);
            Assert.Equal(1, totalCount);
            Assert.Equal("Sunrise Beach", items[0].Title);
        }

        [Fact]
        public async Task AdvancedSearch_ExclusionMagazineNamespace_ShouldExcludeMagazineMatches()
        {
            var request = new AdvancedSearchRequest { Query = "-magazine:\"weekly alpha\"" };

            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            Assert.Single(items);
            Assert.Equal(1, totalCount);
            Assert.Equal("Sunrise Beach", items[0].Title);
        }
    }
}
