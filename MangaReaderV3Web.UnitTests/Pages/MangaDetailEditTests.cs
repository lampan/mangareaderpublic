using MangaReaderV3Web.Generated;
using Xunit;

namespace MangaReaderV3Web.UnitTests.Pages
{
    /// <summary>
    /// Unit tests for the MangaDetail edit functionality logic.
    /// Full UI flow is tested via E2E tests (MangaDetailEditTests in E2ETests project).
    /// </summary>
    public class MangaDetailEditLogicTests
    {
        private static MangaDTO CreateTestManga()
        {
            return new MangaDTO
            {
                MangaId = 1,
                Title = "Test Manga",
                Description = "Test Description",
                Status = "completed",
                Language = "english",
                Publisher = "Test Publisher",
                SourceId = "12345",
                TotalPages = 50,
                FileSize = 1024000,
                MangaTags = new List<MangaTagDto>
                {
                    new() { MangaTagId = 1, MangaId = 1, TagId = 1, TagName = "comedy", Prefix = "other" },
                    new() { MangaTagId = 2, MangaId = 1, TagId = 2, TagName = "romance", Prefix = "female" }
                },
                MangaAuthors = new List<MangaAuthorDTO>
                {
                    new() { MangaId = 1, AuthorId = 1, Name = "Test Author" }
                },
                MangaArtists = new List<MangaArtistDTO>
                {
                    new() { MangaId = 1, ArtistId = 1, Name = "Test Artist" }
                },
                MangaSeries = new List<MangaSeriesDTO>
                {
                    new() { MangaId = 1, SeriesId = 1, Name = "Test Series" }
                },
                MangaGroups = new List<MangaGroupDTO>(),
                MangaEvents = new List<MangaEventDTO>(),
                MangaMagazines = new List<MangaMagazineDTO>(),
                Characters = new List<string> { "Character A", "Character B" },
                Parodies = new List<string> { "Parody A" },
                Locations = new List<string>(),
                MangaPages = new List<MangaPageDto>()
            };
        }

        // Simulates the CloneManga logic from MangaDetail.razor
        private static MangaDTO CloneManga(MangaDTO source)
        {
            return new MangaDTO
            {
                MangaId = source.MangaId,
                Title = source.Title,
                Description = source.Description,
                Publisher = source.Publisher,
                Parodies = source.Parodies?.ToList() ?? [],
                Status = source.Status,
                SourceId = source.SourceId,
                Language = source.Language,
                Characters = source.Characters?.ToList() ?? [],
                MangaTags = source.MangaTags?.Select(t => new MangaTagDto
                {
                    MangaTagId = t.MangaTagId,
                    MangaId = t.MangaId,
                    TagId = t.TagId,
                    TagName = t.TagName,
                    Prefix = t.Prefix
                }).ToList(),
                MangaAuthors = source.MangaAuthors?.Select(a => new MangaAuthorDTO
                {
                    MangaId = a.MangaId,
                    AuthorId = a.AuthorId,
                    Name = a.Name,
                    Description = a.Description
                }).ToList(),
                MangaArtists = source.MangaArtists?.Select(a => new MangaArtistDTO
                {
                    MangaId = a.MangaId,
                    ArtistId = a.ArtistId,
                    Name = a.Name,
                    Description = a.Description
                }).ToList(),
                MangaSeries = source.MangaSeries?.Select(s => new MangaSeriesDTO
                {
                    MangaId = s.MangaId,
                    SeriesId = s.SeriesId,
                    Name = s.Name
                }).ToList(),
                MangaGroups = source.MangaGroups?.Select(g => new MangaGroupDTO
                {
                    MangaId = g.MangaId,
                    GroupId = g.GroupId,
                    Name = g.Name
                }).ToList()
            };
        }

        [Fact]
        public void CloneManga_ShouldCreateDeepCopy()
        {
            // Arrange
            var original = CreateTestManga();

            // Act
            var clone = CloneManga(original);

            // Assert - Basic properties
            Assert.Equal(original.MangaId, clone.MangaId);
            Assert.Equal(original.Title, clone.Title);
            Assert.Equal(original.Description, clone.Description);
            Assert.Equal(original.Status, clone.Status);
            Assert.Equal(original.Language, clone.Language);
        }

        [Fact]
        public void CloneManga_ShouldCreateIndependentTagsList()
        {
            // Arrange
            var original = CreateTestManga();

            // Act
            var clone = CloneManga(original);

            // Modify clone's tags
            clone.MangaTags!.Add(new MangaTagDto { TagName = "new tag", Prefix = "other" });

            // Assert - Original should not be affected
            Assert.Equal(2, original.MangaTags!.Count);
            Assert.Equal(3, clone.MangaTags.Count);
        }

        [Fact]
        public void CloneManga_ShouldCreateIndependentAuthorsList()
        {
            // Arrange
            var original = CreateTestManga();

            // Act
            var clone = CloneManga(original);

            // Modify clone's authors
            clone.MangaAuthors!.Add(new MangaAuthorDTO { Name = "New Author" });

            // Assert - Original should not be affected
            Assert.Single(original.MangaAuthors!);
            Assert.Equal(2, clone.MangaAuthors.Count);
        }

        [Fact]
        public void CloneManga_ShouldCreateIndependentCharactersList()
        {
            // Arrange
            var original = CreateTestManga();

            // Act
            var clone = CloneManga(original);

            // Modify clone's characters
            clone.Characters!.Add("New Character");

            // Assert - Original should not be affected
            Assert.Equal(2, original.Characters!.Count);
            Assert.Equal(3, clone.Characters.Count);
        }

        [Fact]
        public void CloneManga_ShouldCreateIndependentParodiesList()
        {
            // Arrange
            var original = CreateTestManga();

            // Act
            var clone = CloneManga(original);

            // Modify clone's parodies
            clone.Parodies!.Add("New Parody");

            // Assert - Original should not be affected
            Assert.Single(original.Parodies!);
            Assert.Equal(2, clone.Parodies.Count);
        }

        [Fact]
        public void AddTag_ShouldAddNewTagToList()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            var initialCount = manga.MangaTags!.Count;

            // Act - Simulate AddTag logic
            manga.MangaTags.Add(new MangaTagDto
            {
                MangaId = manga.MangaId,
                TagId = 0,
                TagName = "new tag",
                Prefix = "male"
            });

            // Assert
            Assert.Equal(initialCount + 1, manga.MangaTags.Count);
            Assert.Contains(manga.MangaTags, t => t.TagName == "new tag" && t.Prefix == "male");
        }

        [Fact]
        public void RemoveTag_ShouldRemoveTagFromList()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            var tagToRemove = manga.MangaTags!.First();
            var initialCount = manga.MangaTags.Count;

            // Act - Simulate RemoveTag logic
            manga.MangaTags.Remove(tagToRemove);

            // Assert
            Assert.Equal(initialCount - 1, manga.MangaTags.Count);
            Assert.DoesNotContain(manga.MangaTags, t => t.TagName == tagToRemove.TagName);
        }

        [Fact]
        public void AddAuthor_ShouldAddNewAuthorToList()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            var initialCount = manga.MangaAuthors!.Count;

            // Act
            manga.MangaAuthors.Add(new MangaAuthorDTO
            {
                MangaId = manga.MangaId,
                AuthorId = 0,
                Name = "New Author"
            });

            // Assert
            Assert.Equal(initialCount + 1, manga.MangaAuthors.Count);
            Assert.Contains(manga.MangaAuthors, a => a.Name == "New Author");
        }

        [Fact]
        public void RemoveAuthor_ShouldRemoveAuthorFromList()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            var authorToRemove = manga.MangaAuthors!.First();
            var initialCount = manga.MangaAuthors.Count;

            // Act
            manga.MangaAuthors.Remove(authorToRemove);

            // Assert
            Assert.Equal(initialCount - 1, manga.MangaAuthors.Count);
        }

        [Fact]
        public void AddCharacter_ShouldAddNewCharacterToList()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            var initialCount = manga.Characters!.Count;

            // Act
            if (!manga.Characters.Contains("New Character"))
            {
                manga.Characters.Add("New Character");
            }

            // Assert
            Assert.Equal(initialCount + 1, manga.Characters.Count);
            Assert.Contains("New Character", manga.Characters);
        }

        [Fact]
        public void AddCharacter_ShouldNotAddDuplicate()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            var existingCharacter = manga.Characters!.First();
            var initialCount = manga.Characters.Count;

            // Act - Try to add existing character
            if (!manga.Characters.Contains(existingCharacter))
            {
                manga.Characters.Add(existingCharacter);
            }

            // Assert - Count should remain same
            Assert.Equal(initialCount, manga.Characters.Count);
        }

        [Fact]
        public void RemoveCharacter_ShouldRemoveCharacterFromList()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            var charToRemove = manga.Characters!.First();
            var initialCount = manga.Characters.Count;

            // Act
            manga.Characters.Remove(charToRemove);

            // Assert
            Assert.Equal(initialCount - 1, manga.Characters.Count);
            Assert.DoesNotContain(charToRemove, manga.Characters);
        }

        [Fact]
        public void AddParody_ShouldAddNewParodyToList()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            var initialCount = manga.Parodies!.Count;

            // Act
            if (!manga.Parodies.Contains("New Parody"))
            {
                manga.Parodies.Add("New Parody");
            }

            // Assert
            Assert.Equal(initialCount + 1, manga.Parodies.Count);
            Assert.Contains("New Parody", manga.Parodies);
        }

        [Fact]
        public void AddSeries_ShouldAddNewSeriesToList()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            var initialCount = manga.MangaSeries!.Count;

            // Act
            manga.MangaSeries.Add(new MangaSeriesDTO
            {
                MangaId = manga.MangaId,
                SeriesId = 0,
                Name = "New Series"
            });

            // Assert
            Assert.Equal(initialCount + 1, manga.MangaSeries.Count);
            Assert.Contains(manga.MangaSeries, s => s.Name == "New Series");
        }

        [Fact]
        public void AddGroup_ShouldAddNewGroupToList()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            manga.MangaGroups ??= new List<MangaGroupDTO>();
            var initialCount = manga.MangaGroups.Count;

            // Act
            manga.MangaGroups.Add(new MangaGroupDTO
            {
                MangaId = manga.MangaId,
                GroupId = 0,
                Name = "New Group"
            });

            // Assert
            Assert.Equal(initialCount + 1, manga.MangaGroups.Count);
            Assert.Contains(manga.MangaGroups, g => g.Name == "New Group");
        }

        [Fact]
        public void EditTitle_ShouldUpdateTitle()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            var newTitle = "Updated Title";

            // Act
            manga.Title = newTitle;

            // Assert
            Assert.Equal(newTitle, manga.Title);
        }

        [Fact]
        public void EditDescription_ShouldUpdateDescription()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());
            var newDescription = "Updated Description";

            // Act
            manga.Description = newDescription;

            // Assert
            Assert.Equal(newDescription, manga.Description);
        }

        [Fact]
        public void EditStatus_ShouldUpdateStatus()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());

            // Act
            manga.Status = "ongoing";

            // Assert
            Assert.Equal("ongoing", manga.Status);
        }

        [Fact]
        public void EditLanguage_ShouldUpdateLanguage()
        {
            // Arrange
            var manga = CloneManga(CreateTestManga());

            // Act
            manga.Language = "japanese";

            // Assert
            Assert.Equal("japanese", manga.Language);
        }
    }
}
