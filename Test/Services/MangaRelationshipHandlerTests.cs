using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Npgsql;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaRelationshipHandlerTests
    {
        private readonly Mock<ILogger<MangaRelationshipHandler>> _loggerMock;
        private readonly Mock<IDatabaseQuery<Tag>> _tagQueryMock;
        private readonly Mock<IDatabaseQuery<Author>> _authorQueryMock;
        private readonly Mock<IDatabaseQuery<Artist>> _artistQueryMock;
        private readonly Mock<IDatabaseQuery<Event>> _eventQueryMock;
        private readonly Mock<IDatabaseQuery<Group>> _groupQueryMock;
        private readonly Mock<IDatabaseQuery<Series>> _seriesQueryMock;
        private readonly Mock<IDatabaseQuery<Magazine>> _magazineQueryMock;
        private readonly Mock<IDatabaseQuery<Character>> _characterQueryMock;
        private readonly Mock<IDatabaseQuery<MangaTag>> _mangaTagQueryMock;
        private readonly Mock<IDatabaseQuery<MangaAuthor>> _mangaAuthorQueryMock;
        private readonly Mock<IDatabaseQuery<MangaArtist>> _mangaArtistQueryMock;
        private readonly Mock<IDatabaseQuery<MangaEvent>> _mangaEventQueryMock;
        private readonly Mock<IDatabaseQuery<MangaGroup>> _mangaGroupQueryMock;
        private readonly Mock<IDatabaseQuery<MangaSeries>> _mangaSeriesQueryMock;
        private readonly Mock<IDatabaseQuery<MangaMagazine>> _mangaMagazineQueryMock;
        private readonly Mock<IDatabaseQuery<MangaCharacter>> _mangaCharacterQueryMock;
        private readonly MangaRelationshipHandler _handler;
        private readonly ITestOutputHelper _output;

        public MangaRelationshipHandlerTests(ITestOutputHelper output)
        {
            _output = output;
            _loggerMock = new Mock<ILogger<MangaRelationshipHandler>>();
            _tagQueryMock = new Mock<IDatabaseQuery<Tag>>();
            _authorQueryMock = new Mock<IDatabaseQuery<Author>>();
            _artistQueryMock = new Mock<IDatabaseQuery<Artist>>();
            _eventQueryMock = new Mock<IDatabaseQuery<Event>>();
            _groupQueryMock = new Mock<IDatabaseQuery<Group>>();
            _seriesQueryMock = new Mock<IDatabaseQuery<Series>>();
            _magazineQueryMock = new Mock<IDatabaseQuery<Magazine>>();
            _characterQueryMock = new Mock<IDatabaseQuery<Character>>();
            _mangaTagQueryMock = new Mock<IDatabaseQuery<MangaTag>>();
            _mangaAuthorQueryMock = new Mock<IDatabaseQuery<MangaAuthor>>();
            _mangaArtistQueryMock = new Mock<IDatabaseQuery<MangaArtist>>();
            _mangaEventQueryMock = new Mock<IDatabaseQuery<MangaEvent>>();
            _mangaGroupQueryMock = new Mock<IDatabaseQuery<MangaGroup>>();
            _mangaSeriesQueryMock = new Mock<IDatabaseQuery<MangaSeries>>();
            _mangaMagazineQueryMock = new Mock<IDatabaseQuery<MangaMagazine>>();
            _mangaCharacterQueryMock = new Mock<IDatabaseQuery<MangaCharacter>>();

            // Setup the FirstOrDefaultAsync method to work with any expression
            _tagQueryMock
                .Setup(q => q.FirstOrDefaultAsync(
                    It.IsAny<IQueryable<Tag>>(),
                    It.IsAny<Expression<Func<Tag, bool>>>()))
                .ReturnsAsync((IQueryable<Tag> query, Expression<Func<Tag, bool>> predicate) =>
                    query.FirstOrDefault(predicate.Compile()));

            _authorQueryMock
                .Setup(q => q.FirstOrDefaultAsync(
                    It.IsAny<IQueryable<Author>>(),
                    It.IsAny<Expression<Func<Author, bool>>>()))
                .ReturnsAsync((IQueryable<Author> query, Expression<Func<Author, bool>> predicate) =>
                    query.FirstOrDefault(predicate.Compile()));

            _artistQueryMock
                .Setup(q => q.FirstOrDefaultAsync(
                    It.IsAny<IQueryable<Artist>>(),
                    It.IsAny<Expression<Func<Artist, bool>>>()))
                .ReturnsAsync((IQueryable<Artist> query, Expression<Func<Artist, bool>> predicate) =>
                    query.FirstOrDefault(predicate.Compile()));

            _eventQueryMock
                .Setup(q => q.FirstOrDefaultAsync(
                    It.IsAny<IQueryable<Event>>(),
                    It.IsAny<Expression<Func<Event, bool>>>()))
                .ReturnsAsync((IQueryable<Event> query, Expression<Func<Event, bool>> predicate) =>
                    query.FirstOrDefault(predicate.Compile()));

            _groupQueryMock
                .Setup(q => q.FirstOrDefaultAsync(
                    It.IsAny<IQueryable<Group>>(),
                    It.IsAny<Expression<Func<Group, bool>>>()))
                .ReturnsAsync((IQueryable<Group> query, Expression<Func<Group, bool>> predicate) =>
                    query.FirstOrDefault(predicate.Compile()));

            _seriesQueryMock
                .Setup(q => q.FirstOrDefaultAsync(
                    It.IsAny<IQueryable<Series>>(),
                    It.IsAny<Expression<Func<Series, bool>>>()))
                .ReturnsAsync((IQueryable<Series> query, Expression<Func<Series, bool>> predicate) =>
                    query.FirstOrDefault(predicate.Compile()));

            _magazineQueryMock
                .Setup(q => q.FirstOrDefaultAsync(
                    It.IsAny<IQueryable<Magazine>>(),
                    It.IsAny<Expression<Func<Magazine, bool>>>()))
                .ReturnsAsync((IQueryable<Magazine> query, Expression<Func<Magazine, bool>> predicate) =>
                    query.FirstOrDefault(predicate.Compile()));

            _characterQueryMock
                .Setup(q => q.FirstOrDefaultAsync(
                    It.IsAny<IQueryable<Character>>(),
                    It.IsAny<Expression<Func<Character, bool>>>()))
                .ReturnsAsync((IQueryable<Character> query, Expression<Func<Character, bool>> predicate) =>
                    query.FirstOrDefault(predicate.Compile()));

            _handler = new MangaRelationshipHandler(
                _tagQueryMock.Object,
                _mangaTagQueryMock.Object,
                _authorQueryMock.Object,
                _mangaAuthorQueryMock.Object,
                _artistQueryMock.Object,
                _mangaArtistQueryMock.Object,
                _eventQueryMock.Object,
                _mangaEventQueryMock.Object,
                _groupQueryMock.Object,
                _mangaGroupQueryMock.Object,
                _seriesQueryMock.Object,
                _mangaSeriesQueryMock.Object,
                _magazineQueryMock.Object,
                _mangaMagazineQueryMock.Object,
                _characterQueryMock.Object,
                _mangaCharacterQueryMock.Object,
                _loggerMock.Object
            );
        }

        [Fact]
        public async Task ProcessAllRelationshipsAsync_ShouldHandleTagsAsync()
        {
            // Arrange
            var manga = new Manga { MangaId = 1, Title = "Test Manga" };
            var relations = new MangaRelations
            {
                MangaTags =
                [
                    new() { Tag = new Tag { TagName = "Tag1" } },
                    new() { Tag = new Tag { TagName = "Tag2" } }
                ]
            };

            // Setup tag query to return existing tag for Tag1
            var existingTag = new Tag { TagId = 10, TagName = "Tag1" };
            var tagQueryable = new List<Tag> { existingTag }.AsQueryable();

            // Setup FromSqlRawAsync to return a queryable with the existing tag
            _tagQueryMock.Setup(q => q.FromSqlRawAsync<Tag>(
                It.IsAny<string>(),
                It.Is<object[]>(p => p.Any(param => param is NpgsqlParameter && ((NpgsqlParameter)param).ParameterName == "@TagName" && object.Equals(((NpgsqlParameter)param).Value, "Tag1")))))
                .ReturnsAsync(tagQueryable);

            // Setup ExecuteSqlRawAsync for MangaTag
            _mangaTagQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(
                It.IsAny<string>(),
                It.Is<object[]>(p => p.Length == 2)))
                .ReturnsAsync(1);

            // Act
            await _handler.ProcessAllRelationshipsAsync(manga, relations);

            // Assert - we're now verifying the ExecuteSqlRawAsync was called instead of AddAsync
            _mangaTagQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(
                It.IsAny<string>(),
                It.Is<object[]>(p => p.Length == 2 &&
                                    p[0] is NpgsqlParameter && object.Equals(((NpgsqlParameter)p[0]).Value, 1) &&
                                    p[1] is NpgsqlParameter && object.Equals(((NpgsqlParameter)p[1]).Value, 10))),
                Times.Once);
        }

        [Fact]
        public async Task ProcessAllRelationshipsAsync_ShouldHandleAuthorsAsync()
        {
            // Arrange
            var manga = new Manga { MangaId = 1, Title = "Test Manga" };
            var relations = new MangaRelations
            {
                MangaAuthors =
                [
                    new() { Author = new Author { Name = "Author1" } }
                ]
            };

            // Setup author query to return existing author
            var existingAuthor = new Author { AuthorId = 5, Name = "Author1" };
            var authorQueryable = new List<Author> { existingAuthor }.AsQueryable();

            // Setup FromSqlRawAsync to return a queryable with the existing author
            _authorQueryMock.Setup(q => q.FromSqlRawAsync<Author>(
                It.IsAny<string>(),
                It.Is<object[]>(p => p.Any(param => param is NpgsqlParameter && ((NpgsqlParameter)param).ParameterName == "@Name" && object.Equals(((NpgsqlParameter)param).Value, "Author1")))))
                .ReturnsAsync(authorQueryable);

            // Setup ExecuteSqlRawAsync for MangaAuthor
            _mangaAuthorQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(
                It.IsAny<string>(),
                It.Is<object[]>(p => p.Length == 2)))
                .ReturnsAsync(1);

            // Act
            await _handler.ProcessAllRelationshipsAsync(manga, relations);

            // Assert - we're now verifying the ExecuteSqlRawAsync was called instead of AddAsync
            _mangaAuthorQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(
                It.IsAny<string>(),
                It.Is<object[]>(p => p.Length == 2 &&
                           p[0] is NpgsqlParameter && object.Equals(((NpgsqlParameter)p[0]).Value, 1) &&
                           p[1] is NpgsqlParameter && object.Equals(((NpgsqlParameter)p[1]).Value, 5))),
                Times.Once);
        }

        [Fact]
        public async Task ProcessAllRelationshipsAsync_ShouldHandleArtistsAsync()
        {
            // Arrange
            var manga = new Manga { MangaId = 1, Title = "Test Manga" };
            var relations = new MangaRelations
            {
                MangaArtists =
                [
                    new() { Artist = new Artist { Name = "Artist1" } }
                ]
            };

            // Setup artist query to return a new artist with ID
            var newArtist = new Artist { ArtistId = 7, Name = "Artist1" };
            var artistQueryable = new List<Artist> { newArtist }.AsQueryable();

            // Setup FromSqlRawAsync to return a queryable with the new artist
            _artistQueryMock.Setup(q => q.FromSqlRawAsync<Artist>(
                It.IsAny<string>(),
                It.Is<object[]>(p => p.Any(param => param is NpgsqlParameter && ((NpgsqlParameter)param).ParameterName == "@Name" && object.Equals(((NpgsqlParameter)param).Value, "Artist1")))))
                .ReturnsAsync(artistQueryable);

            // Setup ExecuteSqlRawAsync for MangaArtist
            _mangaArtistQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(
                It.IsAny<string>(),
                It.Is<object[]>(p => p.Length == 2)))
                .ReturnsAsync(1);

            // Act
            await _handler.ProcessAllRelationshipsAsync(manga, relations);

            // Assert - we're now verifying the ExecuteSqlRawAsync was called instead of AddAsync
            _mangaArtistQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(
                It.IsAny<string>(),
                It.Is<object[]>(p => p.Length == 2 &&
                           p[0] is NpgsqlParameter && object.Equals(((NpgsqlParameter)p[0]).Value, 1) &&
                           p[1] is NpgsqlParameter && object.Equals(((NpgsqlParameter)p[1]).Value, 7))),
                Times.Once);
        }

        [Fact]
        public async Task ProcessAllRelationshipsAsync_ShouldHandleAllRelationshipTypesAsync()
        {
            // Arrange
            var manga = new Manga { MangaId = 1, Title = "Test Manga" };
            var relations = new MangaRelations
            {
                MangaTags = [new() { Tag = new Tag { TagName = "Tag1" } }],
                MangaAuthors = [new() { Author = new Author { Name = "Author1" } }],
                MangaArtists = [new() { Artist = new Artist { Name = "Artist1" } }],
                MangaEvents = [new() { Event = new Event { Name = "Event1" } }],
                MangaGroups = [new() { Group = new Group { Name = "Group1" } }],
                MangaSeries = [new() { Series = new Series { Name = "Series1" } }],
                MangaMagazines = [new() { Magazine = new Magazine { Name = "Magazine1" } }]
            };

            // Setup all the FromSqlRawAsync methods to return queryables with entities
            var tag = new Tag { TagId = 1, TagName = "Tag1" };
            var author = new Author { AuthorId = 2, Name = "Author1" };
            var artist = new Artist { ArtistId = 3, Name = "Artist1" };
            var eventEntity = new Event { EventId = 4, Name = "Event1" };
            var group = new Group { Id = 5, Name = "Group1" };
            var series = new Series { SeriesId = 6, Name = "Series1" };
            var magazine = new Magazine { MagazineId = 7, Name = "Magazine1" };

            _tagQueryMock.Setup(q => q.FromSqlRawAsync<Tag>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(new List<Tag> { tag }.AsQueryable());
            _authorQueryMock.Setup(q => q.FromSqlRawAsync<Author>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(new List<Author> { author }.AsQueryable());
            _artistQueryMock.Setup(q => q.FromSqlRawAsync<Artist>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(new List<Artist> { artist }.AsQueryable());
            _eventQueryMock.Setup(q => q.FromSqlRawAsync<Event>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(new List<Event> { eventEntity }.AsQueryable());
            _groupQueryMock.Setup(q => q.FromSqlRawAsync<Group>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(new List<Group> { group }.AsQueryable());
            _seriesQueryMock.Setup(q => q.FromSqlRawAsync<Series>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(new List<Series> { series }.AsQueryable());
            _magazineQueryMock.Setup(q => q.FromSqlRawAsync<Magazine>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(new List<Magazine> { magazine }.AsQueryable());

            // Setup all the ExecuteSqlRawAsync methods
            _mangaTagQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(1);
            _mangaAuthorQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(1);
            _mangaArtistQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(1);
            _mangaEventQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(1);
            _mangaGroupQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(1);
            _mangaSeriesQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(1);
            _mangaMagazineQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()))
                .ReturnsAsync(1);

            // Act
            await _handler.ProcessAllRelationshipsAsync(manga, relations);

            // Assert - verify all ExecuteSqlRawAsync methods were called
            _mangaTagQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
            _mangaAuthorQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
            _mangaArtistQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
            _mangaEventQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
            _mangaGroupQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
            _mangaSeriesQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
            _mangaMagazineQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
        }

        [Fact]
        public async Task ProcessAllRelationshipsAsync_ShouldHandleNullRelationsAsync()
        {
            // Arrange
            var manga = new Manga { MangaId = 1, Title = "Test Manga" };
            var relations = new MangaRelations
            {
                MangaTags = null,
                MangaAuthors = null,
                MangaArtists = null,
                MangaEvents = null,
                MangaGroups = null,
                MangaSeries = null,
                MangaMagazines = null
            };

            // Act
            await _handler.ProcessAllRelationshipsAsync(manga, relations);

            // Assert - No exceptions should be thrown
            _mangaTagQueryMock.Verify(q => q.AddAsync(It.IsAny<MangaTag>()), Times.Never);
            _mangaAuthorQueryMock.Verify(q => q.AddAsync(It.IsAny<MangaAuthor>()), Times.Never);
            _mangaArtistQueryMock.Verify(q => q.AddAsync(It.IsAny<MangaArtist>()), Times.Never);
            _mangaEventQueryMock.Verify(q => q.AddAsync(It.IsAny<MangaEvent>()), Times.Never);
            _mangaGroupQueryMock.Verify(q => q.AddAsync(It.IsAny<MangaGroup>()), Times.Never);
            _mangaSeriesQueryMock.Verify(q => q.AddAsync(It.IsAny<MangaSeries>()), Times.Never);
            _mangaMagazineQueryMock.Verify(q => q.AddAsync(It.IsAny<MangaMagazine>()), Times.Never);
        }
    }
}