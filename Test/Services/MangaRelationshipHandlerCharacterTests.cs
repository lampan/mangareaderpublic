using System.Linq.Expressions;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Services;
using Microsoft.Extensions.Logging;
using Moq;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services;

/// <summary>
/// Tests for Character relationship handling in MangaRelationshipHandler.
/// Verifies the newly added Character and MangaCharacter entity support.
/// </summary>
[Trait("Category", "Services")]
public class MangaRelationshipHandlerCharacterTests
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

    public MangaRelationshipHandlerCharacterTests(ITestOutputHelper output)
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
    public async Task ProcessCharactersAsync_WithNewCharacters_ShouldCreateRelationships()
    {
        // Arrange
        var manga = new Manga { MangaId = 1, Title = "Test Manga" };
        var mangaCharacters = new List<MangaCharacter>
        {
            new() { Character = new Character { Name = "Character1", Description = "Main character" } },
            new() { Character = new Character { Name = "Character2", Description = "Side character" } }
        };

        // Setup character query to return characters with IDs
        _characterQueryMock.Setup(q => q.FromSqlRawAsync<Character>(
            It.IsAny<string>(),
            It.IsAny<object[]>()))
            .ReturnsAsync(new List<Character> { new() { CharacterId = 10, Name = "Character1" } }.AsQueryable());

        _mangaCharacterQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(
            It.IsAny<string>(),
            It.IsAny<object[]>()))
            .ReturnsAsync(1);

        // Act
        await _handler.ProcessCharactersAsync(manga, mangaCharacters);

        // Assert - Verify ExecuteSqlRawAsync was called for both characters
        _mangaCharacterQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(
            It.IsAny<string>(),
            It.IsAny<object[]>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task ProcessCharactersAsync_WithExistingCharacters_ShouldReuseEntities()
    {
        // Arrange
        var manga = new Manga { MangaId = 5, Title = "Test Manga" };
        var mangaCharacters = new List<MangaCharacter>
        {
            new() { Character = new Character { Name = "ExistingCharacter" } }
        };

        // Setup character query to return existing character with ID
        var existingCharacter = new Character { CharacterId = 99, Name = "ExistingCharacter" };

        _characterQueryMock.Setup(q => q.FromSqlRawAsync<Character>(
            It.IsAny<string>(),
            It.IsAny<object[]>()))
            .ReturnsAsync(new List<Character> { existingCharacter }.AsQueryable());

        _mangaCharacterQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(
            It.IsAny<string>(),
            It.IsAny<object[]>()))
            .ReturnsAsync(1);

        // Act
        await _handler.ProcessCharactersAsync(manga, mangaCharacters);

        // Assert - Verify the join table insert was called
        _mangaCharacterQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(
            It.IsAny<string>(),
            It.IsAny<object[]>()),
            Times.Once);
    }

    [Fact]
    public async Task ProcessCharactersAsync_WithNullCollection_ShouldNotThrow()
    {
        // Arrange
        var manga = new Manga { MangaId = 1, Title = "Test Manga" };

        // Act
        await _handler.ProcessCharactersAsync(manga, null);

        // Assert - No exceptions should be thrown, no calls made
        _characterQueryMock.Verify(q => q.FromSqlRawAsync<Character>(
            It.IsAny<string>(),
            It.IsAny<object[]>()),
            Times.Never);
    }

    [Fact]
    public async Task ProcessCharactersAsync_WithEmptyCollection_ShouldNotThrow()
    {
        // Arrange
        var manga = new Manga { MangaId = 1, Title = "Test Manga" };
        var emptyCharacters = new List<MangaCharacter>();

        // Act
        await _handler.ProcessCharactersAsync(manga, emptyCharacters);

        // Assert - No exceptions should be thrown, no calls made
        _characterQueryMock.Verify(q => q.FromSqlRawAsync<Character>(
            It.IsAny<string>(),
            It.IsAny<object[]>()),
            Times.Never);
    }

    [Fact]
    public async Task ProcessCharactersAsync_WithNullCharacterEntity_ShouldSkip()
    {
        // Arrange
        var manga = new Manga { MangaId = 1, Title = "Test Manga" };
        var mangaCharacters = new List<MangaCharacter>
        {
            new() { Character = null },
            new() { Character = new Character { Name = "ValidCharacter" } }
        };

        var validCharacter = new Character { CharacterId = 5, Name = "ValidCharacter" };

        _characterQueryMock.Setup(q => q.FromSqlRawAsync<Character>(
            It.IsAny<string>(),
            It.IsAny<object[]>()))
            .ReturnsAsync(new List<Character> { validCharacter }.AsQueryable());

        _mangaCharacterQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(
            It.IsAny<string>(),
            It.IsAny<object[]>()))
            .ReturnsAsync(1);

        // Act
        await _handler.ProcessCharactersAsync(manga, mangaCharacters);

        // Assert - Only one call should be made (for the valid character)
        _mangaCharacterQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(
            It.IsAny<string>(),
            It.IsAny<object[]>()),
            Times.Once);
    }

    [Fact]
    public async Task ProcessAllRelationshipsAsync_WithCharacters_ShouldProcessCorrectly()
    {
        // Arrange
        var manga = new Manga { MangaId = 1, Title = "Test Manga" };
        var relations = new MangaRelations
        {
            MangaCharacters =
            [
                new MangaCharacter { Character = new Character { Name = "Hero" } },
                new MangaCharacter { Character = new Character { Name = "Villain" } }
            ]
        };

        _characterQueryMock.Setup(q => q.FromSqlRawAsync<Character>(
            It.IsAny<string>(),
            It.IsAny<object[]>()))
            .ReturnsAsync(new List<Character> { new() { CharacterId = 1, Name = "Hero" } }.AsQueryable());

        _mangaCharacterQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(
            It.IsAny<string>(),
            It.IsAny<object[]>()))
            .ReturnsAsync(1);

        // Act
        await _handler.ProcessAllRelationshipsAsync(manga, relations);

        // Assert - Verify both characters were processed
        _mangaCharacterQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(
            It.IsAny<string>(),
            It.IsAny<object[]>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task ProcessAllRelationshipsAsync_WithAllRelationshipTypesIncludingCharacters_ShouldProcessAll()
    {
        // Arrange
        var manga = new Manga { MangaId = 1, Title = "Test Manga" };
        var relations = new MangaRelations
        {
            MangaTags = [new MangaTag { Tag = new Tag { TagName = "Tag1" } }],
            MangaAuthors = [new MangaAuthor { Author = new Author { Name = "Author1" } }],
            MangaArtists = [new MangaArtist { Artist = new Artist { Name = "Artist1" } }],
            MangaEvents = [new MangaEvent { Event = new Event { Name = "Event1" } }],
            MangaGroups = [new MangaGroup { Group = new Group { Name = "Group1" } }],
            MangaSeries = [new MangaSeries { Series = new Series { Name = "Series1" } }],
            MangaMagazines = [new MangaMagazine { Magazine = new Magazine { Name = "Magazine1" } }],
            MangaCharacters = [new MangaCharacter { Character = new Character { Name = "Character1" } }]
        };

        // Setup all entity queries to return valid entities
        _tagQueryMock.Setup(q => q.FromSqlRawAsync<Tag>(It.IsAny<string>(), It.IsAny<object[]>()))
            .ReturnsAsync(new List<Tag> { new() { TagId = 1, TagName = "Tag1" } }.AsQueryable());
        _authorQueryMock.Setup(q => q.FromSqlRawAsync<Author>(It.IsAny<string>(), It.IsAny<object[]>()))
            .ReturnsAsync(new List<Author> { new() { AuthorId = 1, Name = "Author1" } }.AsQueryable());
        _artistQueryMock.Setup(q => q.FromSqlRawAsync<Artist>(It.IsAny<string>(), It.IsAny<object[]>()))
            .ReturnsAsync(new List<Artist> { new() { ArtistId = 1, Name = "Artist1" } }.AsQueryable());
        _eventQueryMock.Setup(q => q.FromSqlRawAsync<Event>(It.IsAny<string>(), It.IsAny<object[]>()))
            .ReturnsAsync(new List<Event> { new() { EventId = 1, Name = "Event1" } }.AsQueryable());
        _groupQueryMock.Setup(q => q.FromSqlRawAsync<Group>(It.IsAny<string>(), It.IsAny<object[]>()))
            .ReturnsAsync(new List<Group> { new() { Id = 1, Name = "Group1" } }.AsQueryable());
        _seriesQueryMock.Setup(q => q.FromSqlRawAsync<Series>(It.IsAny<string>(), It.IsAny<object[]>()))
            .ReturnsAsync(new List<Series> { new() { SeriesId = 1, Name = "Series1" } }.AsQueryable());
        _magazineQueryMock.Setup(q => q.FromSqlRawAsync<Magazine>(It.IsAny<string>(), It.IsAny<object[]>()))
            .ReturnsAsync(new List<Magazine> { new() { MagazineId = 1, Name = "Magazine1" } }.AsQueryable());
        _characterQueryMock.Setup(q => q.FromSqlRawAsync<Character>(It.IsAny<string>(), It.IsAny<object[]>()))
            .ReturnsAsync(new List<Character> { new() { CharacterId = 1, Name = "Character1" } }.AsQueryable());

        // Setup all ExecuteSqlRawAsync methods
        _mangaTagQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>())).ReturnsAsync(1);
        _mangaAuthorQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>())).ReturnsAsync(1);
        _mangaArtistQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>())).ReturnsAsync(1);
        _mangaEventQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>())).ReturnsAsync(1);
        _mangaGroupQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>())).ReturnsAsync(1);
        _mangaSeriesQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>())).ReturnsAsync(1);
        _mangaMagazineQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>())).ReturnsAsync(1);
        _mangaCharacterQueryMock.Setup(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>())).ReturnsAsync(1);

        // Act
        await _handler.ProcessAllRelationshipsAsync(manga, relations);

        // Assert - Verify all relationship types were processed including characters
        _mangaTagQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
        _mangaAuthorQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
        _mangaArtistQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
        _mangaEventQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
        _mangaGroupQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
        _mangaSeriesQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
        _mangaMagazineQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
        _mangaCharacterQueryMock.Verify(q => q.ExecuteSqlRawAsync<int>(It.IsAny<string>(), It.IsAny<object[]>()), Times.Once);
    }
}
