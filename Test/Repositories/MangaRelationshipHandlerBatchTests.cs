using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Services;
using MangaReaderV3API.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Test.Helpers;
using Xunit.Abstractions;

namespace Test.Repositories
{
    [Trait("Category", "Integration")]
    [Collection("PostgreSqlContainer")]
    public class MangaRelationshipHandlerBatchTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private AppDbContext? _context;
        private IDbContextFactory<AppDbContext>? _contextFactory;
        private MangaRelationshipHandler? _handler;
        private readonly ILogger<MangaRelationshipHandler> _logger;
        private readonly ITestOutputHelper _testOutput;

        public MangaRelationshipHandlerBatchTests(PostgreSqlContainerFixture fixture, ITestOutputHelper testOutput)
        {
            _fixture = fixture;
            _fixture.SetLogger(testOutput);
            _testOutput = testOutput;
            var loggerFactory = new LoggerFactory();
            _logger = loggerFactory.CreateLogger<MangaRelationshipHandler>();
        }

        public async Task InitializeAsync()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            _contextFactory = new TestDbContextFactory(options);
            _context = await _contextFactory.CreateDbContextAsync();

            var loggerFactory = new LoggerFactory();

            // Create Real DatabaseQueries for the Handler
            // The handler needs queries for ALL related entities
            var tagQuery = new DatabaseQuery<Tag>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<Tag>>());
            var mangaTagQuery = new DatabaseQuery<MangaTag>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<MangaTag>>());

            var authorQuery = new DatabaseQuery<Author>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<Author>>());
            var mangaAuthorQuery = new DatabaseQuery<MangaAuthor>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<MangaAuthor>>());

            var artistQuery = new DatabaseQuery<Artist>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<Artist>>());
            var mangaArtistQuery = new DatabaseQuery<MangaArtist>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<MangaArtist>>());

            var eventQuery = new DatabaseQuery<Event>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<Event>>());
            var mangaEventQuery = new DatabaseQuery<MangaEvent>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<MangaEvent>>());

            var seriesQuery = new DatabaseQuery<Series>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<Series>>());
            var mangaSeriesQuery = new DatabaseQuery<MangaSeries>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<MangaSeries>>());

            var groupQuery = new DatabaseQuery<MangaReaderAPI.Data.Models.Group>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<MangaReaderAPI.Data.Models.Group>>());
            var mangaGroupQuery = new DatabaseQuery<MangaGroup>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<MangaGroup>>());

            var magazineQuery = new DatabaseQuery<Magazine>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<Magazine>>());
            var mangaMagazineQuery = new DatabaseQuery<MangaMagazine>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<MangaMagazine>>());

            var characterQuery = new DatabaseQuery<Character>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<Character>>());
            var mangaCharacterQuery = new DatabaseQuery<MangaCharacter>(_contextFactory, loggerFactory.CreateLogger<DatabaseQuery<MangaCharacter>>());

            _handler = new MangaRelationshipHandler(
                tagQuery, mangaTagQuery,
                authorQuery, mangaAuthorQuery,
                artistQuery, mangaArtistQuery,
                eventQuery, mangaEventQuery,
                groupQuery, mangaGroupQuery,
                seriesQuery, mangaSeriesQuery,
                magazineQuery, mangaMagazineQuery,
                characterQuery, mangaCharacterQuery,
                _logger
            );

            // Re-use standard seeding
            await _fixture.EnsureBaseSeedAsync(db =>
            {
                new MangaTestDataGenerator().SeedBasicTestData(db);
                return Task.CompletedTask;
            });
        }

        public async Task DisposeAsync()
        {
            if (_context != null) await _context.DisposeAsync();
        }

        [Fact]
        public async Task ProcessAllRelationshipsAsync_ShouldHandleLargeNumberOfTagsAndAuthors_UsingBatching()
        {
            // Arrange
            // Create a manga directly in DB first (so we have an ID)
            var manga = new Manga
            {
                Title = "Batch Test Manga",
                FilePath = "/batch/test.cbz",
                FileHash = "batch_hash_001",
                CreatedAt = System.DateTime.UtcNow,
                LastModified = System.DateTime.UtcNow
            };

            using (var ctx = await _contextFactory!.CreateDbContextAsync())
            {
                ctx.Mangas.Add(manga);
                await ctx.SaveChangesAsync();
            } // manga.MangaId is now populated

            // Create LARGE set of relations
            int tagCount = 50;
            int authorCount = 20;
            int artistCount = 10;

            var relations = new MangaRelations
            {
                MangaTags = Enumerable.Range(0, tagCount).Select(i => new MangaTag
                {
                    Tag = new Tag { TagName = $"BatchTag_{i}", Prefix = "test" }
                }).ToList(),

                MangaAuthors = Enumerable.Range(0, authorCount).Select(i => new MangaAuthor
                {
                    Author = new Author { Name = $"BatchAuthor_{i}" }
                }).ToList(),

                MangaArtists = Enumerable.Range(0, artistCount).Select(i => new MangaArtist
                {
                    Artist = new Artist { Name = $"BatchArtist_{i}" }
                }).ToList()
            };

            // Act
            // This runs the REAL ProcessAllRelationshipsAsync which uses our new batch logic
            await _handler!.ProcessAllRelationshipsAsync(manga, relations);

            // Assert
            using (var ctx = await _contextFactory!.CreateDbContextAsync())
            {
                // Verify Tags
                var dbTags = await ctx.Tags.Where(t => t.TagName.StartsWith("BatchTag_")).ToListAsync();
                dbTags.Should().HaveCount(tagCount);

                var dbMangaTags = await ctx.MangaTags.Where(mt => mt.MangaId == manga.MangaId).ToListAsync();
                dbMangaTags.Should().HaveCount(tagCount);

                // Verify Authors
                var dbAuthors = await ctx.Authors.Where(a => a.Name.StartsWith("BatchAuthor_")).ToListAsync();
                dbAuthors.Should().HaveCount(authorCount);

                var dbMangaAuthors = await ctx.MangaAuthors.Where(ma => ma.MangaId == manga.MangaId).ToListAsync();
                dbMangaAuthors.Should().HaveCount(authorCount);

                // Verify Artists
                var dbArtists = await ctx.Artists.Where(a => a.Name.StartsWith("BatchArtist_")).ToListAsync();
                dbArtists.Should().HaveCount(artistCount);

                var dbMangaArtists = await ctx.MangaArtists.Where(ma => ma.MangaId == manga.MangaId).ToListAsync();
                dbMangaArtists.Should().HaveCount(artistCount);
            }
        }
        [Fact]
        public async Task ProcessBulkRelationshipsAsync_ShouldDeduplicateTags_AcrossMultipleMangas()
        {
            // Arrange
            var manga1 = new Manga
            {
                Title = "Manga 1",
                FilePath = "/manga1.zip",
                FileHash = "hash1",
                CreatedAt = DateTimeOffset.UtcNow,
                LastModified = DateTimeOffset.UtcNow
            };
            var manga2 = new Manga
            {
                Title = "Manga 2",
                FilePath = "/manga2.zip",
                FileHash = "hash2",
                CreatedAt = DateTimeOffset.UtcNow,
                LastModified = DateTimeOffset.UtcNow
            };

            using (var ctx = await _contextFactory!.CreateDbContextAsync())
            {
                ctx.Mangas.AddRange(manga1, manga2);
                await ctx.SaveChangesAsync();
            }

            // Both mangas have "romance" with prefix "other"
            var tag1 = new Tag { TagName = "romance", Prefix = "other" };
            var tag2 = new Tag { TagName = "romance", Prefix = "other" };

            var batch = new List<(Manga Manga, MangaRelations Relations)>
            {
                (manga1, new MangaRelations { MangaTags = [new MangaTag { Tag = tag1 }] }),
                (manga2, new MangaRelations { MangaTags = [new MangaTag { Tag = tag2 }] })
            };

            // Act
            await _handler!.ProcessBulkRelationshipsAsync(batch);

            // Assert
            using (var ctx = await _contextFactory!.CreateDbContextAsync())
            {
                // Should be exactly ONE tag in the database with Name="romance" and Prefix="other"
                var tags = await ctx.Tags.Where(t => t.TagName == "romance" && t.Prefix == "other").ToListAsync();
                tags.Should().HaveCount(1);
                var tagId = tags.First().TagId;

                // Both mangas should be linked to this single tag
                var mt1 = await ctx.MangaTags.FirstOrDefaultAsync(mt => mt.MangaId == manga1.MangaId && mt.TagId == tagId);
                var mt2 = await ctx.MangaTags.FirstOrDefaultAsync(mt => mt.MangaId == manga2.MangaId && mt.TagId == tagId);

                mt1.Should().NotBeNull();
                mt2.Should().NotBeNull();
            }
        }
    }
}
