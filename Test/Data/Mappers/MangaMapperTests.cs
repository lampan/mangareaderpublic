using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using MangaReaderAPI.Data.Mappers;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Xunit;

namespace Test.Data.Mappers
{
    public class MangaMapperTests
    {
        [Fact]
        public void ToDto_WithNullManga_ShouldThrowArgumentNullException()
        {
            // Arrange
            Manga? manga = null;

            // Act
            Action act = () => manga!.ToDto();

            // Assert
            act.Should().Throw<ArgumentNullException>();
        }

        [Fact]
        public void ToDto_WithValidManga_ShouldMapPropertiesCorrectly()
        {
            // Arrange
            var manga = new Manga
            {
                MangaId = 1,
                Title = "Test Manga",
                Description = "Test Description",
                Publisher = "Test Publisher",
                Parodies = new List<string> { "Parody1" },
                PublicationDate = DateTimeOffset.Now,
                ThumbnailPath = "/path/to/thumb",
                FilePath = "/path/to/file",
                FileHash = "hash123",
                FileSize = 1024,
                Rating = 5,
                Status = "Ongoing",
                Source = "Test Source",
                SourceId = "source123",
                SourceUrl = "http://source.com",
                URL = "http://manga.com",
                TotalPages = 100,
                ExternalUrl = "http://example.com",
                Language = "English",
                Characters = new List<string> { "Character1" },
                ThumbnailLastModified = DateTimeOffset.Now,
                Locations = new List<string> { "Location1" },
                ViewCount = 10,
                SearchCount = 5
            };

            // Act
            var dto = manga.ToDto();

            // Assert
            dto.Should().NotBeNull();
            dto.MangaId.Should().Be(manga.MangaId);
            dto.Title.Should().Be(manga.Title);
            dto.Description.Should().Be(manga.Description);
            dto.Rating.Should().Be(manga.Rating);
            dto.ViewCount.Should().Be(manga.ViewCount);
            // Verify collections are initialized but empty if null in entity
            dto.MangaAuthors.Should().NotBeNull();
            dto.MangaTags.Should().NotBeNull();
        }

        [Fact]
        public void ToDto_WithNavigationProperties_ShouldMapComplexTypes()
        {
            // Arrange
            var manga = new Manga
            {
                MangaId = 1,
                Title = "Complex Manga",
                MangaAuthors = new List<MangaAuthor>
                {
                    new MangaAuthor
                    {
                        MangaId = 1,
                        AuthorId = 10,
                        Author = new Author { AuthorId = 10, Name = "Author One" }
                    }
                },
                MangaTags = new List<MangaTag>
                {
                    new MangaTag
                    {
                        MangaId = 1,
                        TagId = 20,
                        Tag = new Tag { TagId = 20, TagName = "Tag One", Prefix = "Prefix" }
                    }
                },
                MangaPages = new List<MangaPage>
                {
                    new MangaPage
                    {
                        MangaId = 1,
                        PageNumber = 1,
                        PageImagePath = "/page/1.jpg"
                    }
                }
            };

            // Act
            var dto = manga.ToDto(includeNavigationProperties: true);

            // Assert
            dto.MangaAuthors.Should().HaveCount(1);
            dto.MangaAuthors[0].Name.Should().Be("Author One");

            dto.MangaTags.Should().HaveCount(1);
            dto.MangaTags[0].TagName.Should().Be("Tag One");
            dto.MangaTags[0].Prefix.Should().Be("Prefix");

            dto.MangaPages.Should().HaveCount(1);
            dto.MangaPages[0].PageImagePath.Should().Be("/page/1.jpg");
        }

        [Fact]
        public void ToDto_WithExcludeNavigationProperties_ShouldNotMapComplexTypes()
        {
            // Arrange
            var manga = new Manga
            {
                MangaId = 1,
                MangaAuthors = new List<MangaAuthor> { new MangaAuthor() } // Would fail if mapped without inner author
            };

            // Act
            var dto = manga.ToDto(includeNavigationProperties: false);

            // Assert
            dto.MangaAuthors.Should().BeEmpty();
        }

        [Fact]
        public void ToDto_ShouldMapApiProcessingFields()
        {
            // Arrange
            var expectedProcessedAt = DateTimeOffset.UtcNow.AddMinutes(-30);
            var manga = new Manga
            {
                MangaId = 99,
                Title = "API Metadata Manga",
                IsApiProcessed = true,
                LastApiProcessed = expectedProcessedAt,
                ApiSource = "AniList",
                ApiProcessingFailed = false,
                ApiProcessingError = null
            };

            // Act
            var dto = manga.ToDto();

            // Assert
            dto.IsApiProcessed.Should().BeTrue();
            dto.LastApiProcessed.Should().Be(expectedProcessedAt);
            dto.ApiSource.Should().Be("AniList");
            dto.ApiProcessingFailed.Should().BeFalse();
            dto.ApiProcessingError.Should().BeNull();
        }

        [Fact]
        public void ToEntity_WithValidDto_ShouldMapBackCorrectly()
        {
            // Arrange
            var dto = new MangaDTO
            {
                MangaId = 1,
                Title = "DTO Title",
                Rating = 4,
                MangaAuthors = new List<MangaAuthorDTO>
                {
                    new MangaAuthorDTO { AuthorId = 5, Name = "Author DTO" }
                },
                MangaTags = new List<MangaTagDto>
                {
                    new MangaTagDto { TagId = 6, TagName = "Tag DTO" }
                }
            };

            // Act
            var entity = dto.ToEntity();

            // Assert
            entity.Should().NotBeNull();
            entity.MangaId.Should().Be(1);
            entity.Title.Should().Be("DTO Title");

            entity.MangaAuthors.Should().HaveCount(1);
            entity.MangaAuthors.First().Author!.Name.Should().Be("Author DTO");

            entity.MangaTags.Should().HaveCount(1);
            entity.MangaTags.First().Tag!.TagName.Should().Be("Tag DTO");
        }

        [Fact]
        public void ToEntity_WithEmptyNavigationDto_ShouldInitializeEmptyCollections()
        {
            // Arrange
            var dto = new MangaDTO { MangaId = 1 };

            // Act
            var entity = dto.ToEntity();

            // Assert
            entity.MangaAuthors.Should().NotBeNull().And.BeEmpty();
            entity.MangaArtists.Should().NotBeNull().And.BeEmpty();
            entity.MangaTags.Should().NotBeNull().And.BeEmpty();
        }

        [Fact]
        public void ToEntity_ShouldMapApiProcessingFailureFields()
        {
            // Arrange
            var expectedProcessedAt = DateTimeOffset.UtcNow.AddMinutes(-10);
            var dto = new MangaDTO
            {
                MangaId = 100,
                Title = "Failed API Metadata Manga",
                IsApiProcessed = false,
                LastApiProcessed = expectedProcessedAt,
                ApiSource = "mangadex",
                ApiProcessingFailed = true,
                ApiProcessingError = "Request timed out"
            };

            // Act
            var entity = dto.ToEntity();

            // Assert
            entity.IsApiProcessed.Should().BeFalse();
            entity.LastApiProcessed.Should().Be(expectedProcessedAt);
            entity.ApiSource.Should().Be("mangadex");
            entity.ApiProcessingFailed.Should().BeTrue();
            entity.ApiProcessingError.Should().Be("Request timed out");
        }
    }
}
