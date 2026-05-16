using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration.Services
{
    [Trait("Category", "Integration")]
    public class MangaRelationshipHandlerIntegrationTests : IntegrationTestBase
    {
        private MangaRelationshipHandler _handler = null!;
        private IServiceScope _scope = null!;

        public MangaRelationshipHandlerIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture fixture)
            : base(output, fixture)
        {
        }

        protected override Task SeedDatabase(AppDbContext dbContext)
        {
            // Do not seed any data, start with an empty database
            return Task.CompletedTask;
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();

            _scope = Factory!.Services.CreateScope();
            _handler = _scope.ServiceProvider.GetRequiredService<MangaRelationshipHandler>();
        }

        public override async Task DisposeAsync()
        {
            _scope?.Dispose();
            await base.DisposeAsync();
        }

        [Fact]
        public async Task ProcessBulkRelationshipsAsync_ShouldInsertAndLinkAllEntities()
        {
            // Arrange
            // Create a batch of Mangas with various relationships
            var batch = new List<(Manga Manga, MangaRelations Relations)>();

            for (int i = 0; i < 5; i++)
            {
                var manga = new Manga
                {
                    Title = $"Test Manga {i}",
                    FilePath = $"/test/path/{i}.zip",
                    Status = "Active"
                };

                // Save manga first so it has an ID
                DbContext!.Mangas.Add(manga);
                await DbContext.SaveChangesAsync();

                var relations = new MangaRelations
                {
                    MangaTags = new List<MangaTag>
                    {
                        new MangaTag { Tag = new Tag { TagName = $"Tag_{i}_A", Prefix = "genre", Description = "Desc A" } },
                        new MangaTag { Tag = new Tag { TagName = "SharedTag", Prefix = "genre", Description = "Shared Desc" } }
                    },
                    MangaAuthors = new List<MangaAuthor>
                    {
                        new MangaAuthor { Author = new Author { Name = $"Author_{i}", Description = "Author Desc" } }
                    },
                    MangaArtists = new List<MangaArtist>
                    {
                        new MangaArtist { Artist = new Artist { Name = $"Artist_{i}", Description = "Artist Desc" } }
                    },
                    MangaEvents = new List<MangaEvent>
                    {
                        new MangaEvent { Event = new Event { Name = $"Event_{i}", Description = "Event Desc" } }
                    },
                    MangaGroups = new List<MangaGroup>
                    {
                        new MangaGroup { Group = new Group { Name = $"Group_{i}" } } // Group has no description
                    },
                    MangaSeries = new List<MangaSeries>
                    {
                        new MangaSeries { Series = new Series { Name = $"Series_{i}" } } // Series has no description
                    },
                    MangaMagazines = new List<MangaMagazine>
                    {
                        new MangaMagazine { Magazine = new Magazine { Name = $"Magazine_{i}", Description = "Mag Desc" } }
                    },
                    MangaCharacters = new List<MangaCharacter>
                    {
                        new MangaCharacter { Character = new Character { Name = $"Character_{i}", Description = "Char Desc" } }
                    }
                };

                batch.Add((manga, relations));
            }

            // Act
            // This method executes the raw SQL queries that were previously failing
            await _handler.ProcessBulkRelationshipsAsync(batch);

            // Assert
            // Verify entities and links were created
            await using var verifyContext = Factory!.Services.CreateScope().ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext();

            // Check Tags
            var tags = await verifyContext.Tags.ToListAsync();
            tags.Should().Contain(t => t.TagName == "SharedTag");
            tags.Count.Should().BeGreaterThan(5); // 5 unique + 1 shared

            // Check Links for Manga 0
            var manga0Id = batch[0].Manga.MangaId;
            var manga0Tags = await verifyContext.MangaTags.Where(mt => mt.MangaId == manga0Id).Include(mt => mt.Tag).ToListAsync();
            manga0Tags.Should().HaveCount(2);
            manga0Tags.Should().Contain(mt => mt.Tag!.TagName == "Tag_0_A");
            manga0Tags.Should().Contain(mt => mt.Tag!.TagName == "SharedTag");

            // Check Artists
            var artists = await verifyContext.Artists.ToListAsync();
            artists.Should().HaveCount(5);
            var manga0Artists = await verifyContext.MangaArtists.Where(ma => ma.MangaId == manga0Id).Include(ma => ma.Artist).ToListAsync();
            manga0Artists.Should().HaveCount(1);
            manga0Artists[0].Artist!.Name.Should().Be("Artist_0");

            // Check Events
            var events = await verifyContext.Events.ToListAsync();
            events.Should().HaveCount(5);
            var manga0Events = await verifyContext.MangaEvents.Where(me => me.MangaId == manga0Id).Include(me => me.Event).ToListAsync();
            manga0Events.Should().HaveCount(1);
            manga0Events[0].Event!.Name.Should().Be("Event_0");

            // Check Characters
            var characters = await verifyContext.Characters.ToListAsync();
            characters.Should().HaveCount(5);
            var manga0Characters = await verifyContext.MangaCharacters.Where(mc => mc.MangaId == manga0Id).Include(mc => mc.Character).ToListAsync();
            manga0Characters.Should().HaveCount(1);
            manga0Characters[0].Character!.Name.Should().Be("Character_0");
            // Check that Description was persisted
            manga0Characters[0].Character!.Description.Should().Be("Char Desc");
        }
    }
}
