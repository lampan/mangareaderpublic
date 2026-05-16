using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Diagnostics;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using System.Globalization;

namespace MangaReaderAPI.Data.Services
{

    public class MangaRelationshipHandler : IMangaRelationshipHandler
    {
        private readonly IDatabaseQuery<Tag> _tagQuery;
        private readonly IDatabaseQuery<MangaTag> _mangaTagQuery;
        private readonly IDatabaseQuery<Author> _authorQuery;
        private readonly IDatabaseQuery<MangaAuthor> _mangaAuthorQuery;
        private readonly IDatabaseQuery<Artist> _artistQuery;
        private readonly IDatabaseQuery<MangaArtist> _mangaArtistQuery;
        private readonly IDatabaseQuery<Event> _eventQuery;
        private readonly IDatabaseQuery<MangaEvent> _mangaEventQuery;
        private readonly IDatabaseQuery<Group> _groupQuery;
        private readonly IDatabaseQuery<MangaGroup> _mangaGroupQuery;
        private readonly IDatabaseQuery<Series> _seriesQuery;
        private readonly IDatabaseQuery<MangaSeries> _mangaSeriesQuery;
        private readonly IDatabaseQuery<Magazine> _magazineQuery;
        private readonly IDatabaseQuery<MangaMagazine> _mangaMagazineQuery;
        private readonly IDatabaseQuery<Character> _characterQuery;
        private readonly IDatabaseQuery<MangaCharacter> _mangaCharacterQuery;
        private readonly ILogger<MangaRelationshipHandler> _logger;

        public MangaRelationshipHandler(
            IDatabaseQuery<Tag> tagQuery,
            IDatabaseQuery<MangaTag> mangaTagQuery,
            IDatabaseQuery<Author> authorQuery,
            IDatabaseQuery<MangaAuthor> mangaAuthorQuery,
            IDatabaseQuery<Artist> artistQuery,
            IDatabaseQuery<MangaArtist> mangaArtistQuery,
            IDatabaseQuery<Event> eventQuery,
            IDatabaseQuery<MangaEvent> mangaEventQuery,
            IDatabaseQuery<Group> groupQuery,
            IDatabaseQuery<MangaGroup> mangaGroupQuery,
            IDatabaseQuery<Series> seriesQuery,
            IDatabaseQuery<MangaSeries> mangaSeriesQuery,
            IDatabaseQuery<Magazine> magazineQuery,
            IDatabaseQuery<MangaMagazine> mangaMagazineQuery,
            IDatabaseQuery<Character> characterQuery,
            IDatabaseQuery<MangaCharacter> mangaCharacterQuery,
            ILogger<MangaRelationshipHandler> logger)
        {
            _tagQuery = tagQuery;
            _mangaTagQuery = mangaTagQuery;
            _authorQuery = authorQuery;
            _mangaAuthorQuery = mangaAuthorQuery;
            _artistQuery = artistQuery;
            _mangaArtistQuery = mangaArtistQuery;
            _eventQuery = eventQuery;
            _mangaEventQuery = mangaEventQuery;
            _groupQuery = groupQuery;
            _mangaGroupQuery = mangaGroupQuery;
            _seriesQuery = seriesQuery;
            _mangaSeriesQuery = mangaSeriesQuery;
            _magazineQuery = magazineQuery;
            _mangaMagazineQuery = mangaMagazineQuery;
            _characterQuery = characterQuery;
            _mangaCharacterQuery = mangaCharacterQuery;
            _logger = logger;
        }

        public virtual async Task ProcessAllRelationshipsAsync(Manga manga, MangaRelations relations)
        {
            if (manga == null || relations == null) return;
            await ProcessTagsAsync(manga, relations.MangaTags);
            await ProcessAuthorsAsync(manga, relations.MangaAuthors);
            await ProcessArtistsAsync(manga, relations.MangaArtists);
            await ProcessEventsAsync(manga, relations.MangaEvents);
            await ProcessGroupsAsync(manga, relations.MangaGroups);
            await ProcessSeriesAsync(manga, relations.MangaSeries);
            await ProcessMagazinesAsync(manga, relations.MangaMagazines);
            await ProcessCharactersAsync(manga, relations.MangaCharacters);
        }

        public virtual async Task AddRelationsAsync(Manga manga, MangaRelations relations)
        {
            await ProcessAllRelationshipsAsync(manga, relations);
        }

        public virtual async Task UpdateRelationsAsync(int mangaId, MangaRelations relations)
        {
            if (relations == null) return;

            // Create a temporary manga object with the ID
            var manga = new Manga { MangaId = mangaId };

            await ProcessAllRelationshipsAsync(manga, relations);
        }

        public virtual async Task ProcessTagsAsync(Manga manga, ICollection<MangaTag>? mangaTags)
        {
            if (mangaTags == null) return;

            var processedTags = new HashSet<(string Name, string Prefix)>();

            foreach (var mangaTag in mangaTags)
            {
                if (mangaTag.Tag != null)
                {
                    var tagName = mangaTag.Tag.TagName ?? string.Empty;
                    var tagPrefix = mangaTag.Tag.Prefix ?? string.Empty;
                    var tagKey = (tagName, tagPrefix);

                    if (!processedTags.Contains(tagKey))
                    {
                        try
                        {
                            var tag = await UpsertTagAsync(mangaTag.Tag);
                            await UpsertMangaTagAsync(manga.MangaId, tag.TagId);
                            processedTags.Add(tagKey);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Error processing tag {TagName} for manga {MangaId}", mangaTag.Tag.TagName, manga.MangaId);
                        }
                    }
                }
            }
        }

        private async Task<Tag> UpsertTagAsync(Tag tag)
        {
            var normalizedTagName = tag.TagName ?? string.Empty;
            var normalizedPrefix = tag.Prefix ?? string.Empty;

            var sql = @"
INSERT INTO ""Tags"" (""TagName"", ""Prefix"", ""Description"")
VALUES (@TagName, @Prefix, @Description)
ON CONFLICT (""TagName"", ""Prefix"") 
DO UPDATE SET 
    ""Description"" = CASE
        WHEN ""Tags"".""Description"" IS NULL OR ""Tags"".""Description"" = ''
        THEN EXCLUDED.""Description""
        ELSE ""Tags"".""Description""
    END
RETURNING ""TagId"", ""TagName"", ""Prefix"", ""Description"";";

            var parameters = new[]
            {
                new NpgsqlParameter("@TagName", normalizedTagName),
                new NpgsqlParameter("@Prefix", normalizedPrefix),
                new NpgsqlParameter("@Description", tag.Description != null ? (object)tag.Description : DBNull.Value)
            };

            var result = await _tagQuery.FromSqlRawAsync<Tag>(sql, parameters);

            var tagResult = result.ToList().FirstOrDefault();
            return tagResult ?? new Tag { TagName = normalizedTagName, Prefix = normalizedPrefix };
        }

        private async Task UpsertMangaTagAsync(int mangaId, int tagId)
        {
            var sql = @"
        INSERT INTO ""MangaTags"" (""MangaId"", ""TagId"")
        VALUES (@MangaId, @TagId)
        ON CONFLICT (""MangaId"", ""TagId"") DO NOTHING;";

            var parameters = new[]
            {
                new NpgsqlParameter("@MangaId", mangaId),
                new NpgsqlParameter("@TagId", tagId)
            };

            await _mangaTagQuery.ExecuteSqlRawAsync<int>(sql, parameters);
        }

        public virtual async Task ProcessAuthorsAsync(Manga manga, ICollection<MangaAuthor>? mangaAuthors)
        {
            if (mangaAuthors == null) return;

            foreach (var mangaAuthor in mangaAuthors)
            {
                if (mangaAuthor.Author != null)
                {
                    var author = await UpsertAuthorAsync(mangaAuthor.Author);
                    await UpsertMangaAuthorAsync(manga.MangaId, author.AuthorId);
                }
            }
        }

        private async Task<Author> UpsertAuthorAsync(Author author)
        {
            var sql = @"
INSERT INTO ""Authors"" (""Name"", ""Description"")
VALUES (@Name, @Description)
ON CONFLICT (""Name"") 
DO UPDATE SET 
    ""Name"" = EXCLUDED.""Name"",
    ""Description"" = CASE
        WHEN ""Authors"".""Description"" IS NULL OR ""Authors"".""Description"" = ''
        THEN EXCLUDED.""Description""
        ELSE ""Authors"".""Description""
    END
RETURNING ""AuthorId"", ""Name"", ""Description"";";
            var result = await _authorQuery.FromSqlRawAsync<Author>(sql,
                new NpgsqlParameter("@Name", author.Name),
                new NpgsqlParameter("@Description", (object?)author.Description ?? DBNull.Value));

            var authorResult = result.ToList().FirstOrDefault();
            return authorResult ?? new Author { Name = author.Name };
        }

        private async Task UpsertMangaAuthorAsync(int mangaId, int authorId)
        {
            var sql = @"
        INSERT INTO ""MangaAuthors"" (""MangaId"", ""AuthorId"", ""MangaAuthorId"")
        VALUES (@MangaId, @AuthorId, 0)
        ON CONFLICT (""MangaId"", ""AuthorId"") DO NOTHING;";
            await _mangaAuthorQuery.ExecuteSqlRawAsync<int>(sql,
                new NpgsqlParameter("@MangaId", mangaId),
                new NpgsqlParameter("@AuthorId", authorId));
        }

        public virtual async Task ProcessArtistsAsync(Manga manga, ICollection<MangaArtist>? mangaArtists)
        {
            if (mangaArtists == null) return;

            foreach (var mangaArtist in mangaArtists)
            {
                if (mangaArtist.Artist != null)
                {
                    var artist = await UpsertArtistAsync(mangaArtist.Artist);
                    await UpsertMangaArtistAsync(manga.MangaId, artist.ArtistId);
                }
            }
        }

        private async Task<Artist> UpsertArtistAsync(Artist artist)
        {
            var sql = @"
INSERT INTO ""Artists"" (""Name"", ""Description"")
VALUES (@Name, @Description)
ON CONFLICT (""Name"") 
DO UPDATE SET 
    ""Name"" = EXCLUDED.""Name"",
    ""Description"" = CASE
        WHEN ""Artists"".""Description"" IS NULL OR ""Artists"".""Description"" = ''
        THEN EXCLUDED.""Description""
        ELSE ""Artists"".""Description""
    END
RETURNING ""ArtistId"", ""Name"", ""Description"";";
            var result = await _artistQuery.FromSqlRawAsync<Artist>(sql,
                new NpgsqlParameter("@Name", artist.Name),
                new NpgsqlParameter("@Description", artist.Description != null ? (object)artist.Description : DBNull.Value));

            var artistResult = result.ToList().FirstOrDefault();
            return artistResult ?? new Artist { Name = artist.Name, Description = artist.Description };
        }

        private async Task UpsertMangaArtistAsync(int mangaId, int artistId)
        {
            var sql = @"
        INSERT INTO ""MangaArtists"" (""MangaId"", ""ArtistId"")
        VALUES (@MangaId, @ArtistId)
        ON CONFLICT (""MangaId"", ""ArtistId"") DO NOTHING;";
            await _mangaArtistQuery.ExecuteSqlRawAsync<int>(sql,
                new NpgsqlParameter("@MangaId", mangaId),
                new NpgsqlParameter("@ArtistId", artistId));
        }

        public virtual async Task ProcessEventsAsync(Manga manga, ICollection<MangaEvent>? mangaEvents)
        {
            if (mangaEvents == null) return;

            foreach (var mangaEvent in mangaEvents)
            {
                if (mangaEvent.Event != null)
                {
                    var eventEntity = await UpsertEventAsync(mangaEvent.Event);
                    await UpsertMangaEventAsync(manga.MangaId, eventEntity.EventId);
                }
            }
        }

        private async Task<Event> UpsertEventAsync(Event eventEntity)
        {
            var sql = @"
INSERT INTO ""Events"" (""Name"", ""Description"")
VALUES (@Name, @Description)
ON CONFLICT (""Name"") 
DO UPDATE SET 
    ""Name"" = EXCLUDED.""Name"",
    ""Description"" = CASE
        WHEN ""Events"".""Description"" IS NULL OR ""Events"".""Description"" = ''
        THEN EXCLUDED.""Description""
        ELSE ""Events"".""Description""
    END
RETURNING ""EventId"", ""Name"", ""Description"";";
            var result = await _eventQuery.FromSqlRawAsync<Event>(sql,
                new NpgsqlParameter("@Name", eventEntity.Name),
                new NpgsqlParameter("@Description", (object?)eventEntity.Description ?? DBNull.Value));

            var eventResult = result.ToList().FirstOrDefault();
            return eventResult ?? new Event { Name = eventEntity.Name, Description = eventEntity.Description };
        }

        private async Task UpsertMangaEventAsync(int mangaId, int eventId)
        {
            var sql = @"
        INSERT INTO ""MangaEvents"" (""MangaId"", ""EventId"")
        VALUES (@MangaId, @EventId)
        ON CONFLICT (""MangaId"", ""EventId"") DO NOTHING;";
            await _mangaEventQuery.ExecuteSqlRawAsync<int>(sql,
                new NpgsqlParameter("@MangaId", mangaId),
                new NpgsqlParameter("@EventId", eventId));
        }

        public virtual async Task ProcessGroupsAsync(Manga manga, ICollection<MangaGroup>? mangaGroups)
        {
            if (mangaGroups == null) return;

            foreach (var mangaGroup in mangaGroups)
            {
                if (mangaGroup.Group != null)
                {
                    var group = await UpsertGroupAsync(mangaGroup.Group);
                    await UpsertMangaGroupAsync(manga.MangaId, group.Id);
                }
            }
        }

        private async Task<Group> UpsertGroupAsync(Group group)
        {
            var sql = @"
INSERT INTO ""Groups"" (""Name"")
VALUES (@Name)
ON CONFLICT (""Name"") 
DO UPDATE SET ""Name"" = EXCLUDED.""Name""
RETURNING ""Id"", ""Name"";";
            var result = await _groupQuery.FromSqlRawAsync<Group>(sql,
                new NpgsqlParameter("@Name", group.Name));

            var groupResult = result.ToList().FirstOrDefault();
            return groupResult ?? new Group { Name = group.Name };
        }

        private async Task UpsertMangaGroupAsync(int mangaId, int groupId)
        {
            var sql = @"
        INSERT INTO ""MangaGroups"" (""MangaId"", ""GroupId"")
        VALUES (@MangaId, @GroupId)
        ON CONFLICT (""MangaId"", ""GroupId"") DO NOTHING;";
            await _mangaGroupQuery.ExecuteSqlRawAsync<int>(sql,
                new NpgsqlParameter("@MangaId", mangaId),
                new NpgsqlParameter("@GroupId", groupId));
        }

        public virtual async Task ProcessSeriesAsync(Manga manga, ICollection<MangaSeries>? mangaSeries)
        {
            if (mangaSeries == null) return;

            foreach (var ms in mangaSeries)
            {
                if (ms.Series != null)
                {
                    var series = await UpsertSeriesAsync(ms.Series);
                    await UpsertMangaSeriesAsync(manga.MangaId, series.SeriesId);
                }
            }
        }

        private async Task<Series> UpsertSeriesAsync(Series series)
        {
            var sql = @"
INSERT INTO ""Series"" (""Name"")
VALUES (@Name)
ON CONFLICT (""Name"") 
DO UPDATE SET ""Name"" = EXCLUDED.""Name""
RETURNING ""SeriesId"", ""Name"";";
            var result = await _seriesQuery.FromSqlRawAsync<Series>(sql,
                new NpgsqlParameter("@Name", series.Name));

            var seriesResult = result.ToList().FirstOrDefault();
            return seriesResult ?? new Series { Name = series.Name };
        }

        private async Task UpsertMangaSeriesAsync(int mangaId, int seriesId)
        {
            var sql = @"
        INSERT INTO ""MangaSeries"" (""MangaId"", ""SeriesId"")
        VALUES (@MangaId, @SeriesId)
        ON CONFLICT (""MangaId"", ""SeriesId"") DO NOTHING;";
            await _mangaSeriesQuery.ExecuteSqlRawAsync<int>(sql,
                new NpgsqlParameter("@MangaId", mangaId),
                new NpgsqlParameter("@SeriesId", seriesId));
        }

        public virtual async Task ProcessMagazinesAsync(Manga manga, ICollection<MangaMagazine>? mangaMagazines)
        {
            if (mangaMagazines == null) return;

            foreach (var mangaMagazine in mangaMagazines)
            {
                if (mangaMagazine.Magazine != null)
                {
                    var magazine = await UpsertMagazineAsync(mangaMagazine.Magazine);
                    await UpsertMangaMagazineAsync(manga.MangaId, magazine.MagazineId);
                }
            }
        }

        private async Task<Magazine> UpsertMagazineAsync(Magazine magazine)
        {
            var sql = @"
INSERT INTO ""Magazines"" (""Name"", ""Description"")
VALUES (@Name, @Description)
ON CONFLICT (""Name"") 
DO UPDATE SET 
    ""Name"" = EXCLUDED.""Name"",
    ""Description"" = CASE WHEN ""Magazines"".""Description"" IS NULL OR ""Magazines"".""Description"" = '' THEN EXCLUDED.""Description"" ELSE ""Magazines"".""Description"" END
RETURNING ""MagazineId"", ""Name"", ""Description"";";
            var result = await _magazineQuery.FromSqlRawAsync<Magazine>(sql,
                new NpgsqlParameter("@Name", magazine.Name),
                new NpgsqlParameter("@Description", (object?)magazine.Description ?? DBNull.Value));

            var magazineResult = result.ToList().FirstOrDefault();
            return magazineResult ?? new Magazine { Name = magazine.Name, Description = magazine.Description };
        }

        private async Task UpsertMangaMagazineAsync(int mangaId, int magazineId)
        {
            var sql = @"
        INSERT INTO ""MangaMagazines"" (""MangaId"", ""MagazineId"")
        VALUES (@MangaId, @MagazineId)
        ON CONFLICT (""MangaId"", ""MagazineId"") DO NOTHING;";
            await _mangaMagazineQuery.ExecuteSqlRawAsync<int>(sql,
                new NpgsqlParameter("@MangaId", mangaId),
                new NpgsqlParameter("@MagazineId", magazineId));
        }

        public virtual async Task ProcessCharactersAsync(Manga manga, ICollection<MangaCharacter>? mangaCharacters)
        {
            if (mangaCharacters == null) return;

            foreach (var mangaCharacter in mangaCharacters)
            {
                if (mangaCharacter.Character != null)
                {
                    var character = await UpsertCharacterAsync(mangaCharacter.Character);
                    await UpsertMangaCharacterAsync(manga.MangaId, character.CharacterId);
                }
            }
        }

        private async Task<Character> UpsertCharacterAsync(Character character)
        {
            var sql = @"
INSERT INTO ""Characters"" (""Name"", ""Description"")
VALUES (@Name, @Description)
ON CONFLICT (""Name"") 
DO UPDATE SET 
    ""Name"" = EXCLUDED.""Name"",
    ""Description"" = CASE
        WHEN ""Characters"".""Description"" IS NULL OR ""Characters"".""Description"" = ''
        THEN EXCLUDED.""Description""
        ELSE ""Characters"".""Description""
    END
RETURNING ""CharacterId"", ""Name"", ""Description"";";
            var result = await _characterQuery.FromSqlRawAsync<Character>(sql,
                new NpgsqlParameter("@Name", character.Name),
                new NpgsqlParameter("@Description", character.Description != null ? (object)character.Description : DBNull.Value));

            var characterResult = result.ToList().FirstOrDefault();
            return characterResult ?? new Character { Name = character.Name, Description = character.Description };
        }

        private async Task UpsertMangaCharacterAsync(int mangaId, int characterId)
        {
            var sql = @"
        INSERT INTO ""MangaCharacters"" (""MangaId"", ""CharacterId"", ""MangaCharacterId"")
        VALUES (@MangaId, @CharacterId, 0)
        ON CONFLICT (""MangaId"", ""CharacterId"") DO NOTHING;";
            await _mangaCharacterQuery.ExecuteSqlRawAsync<int>(sql,
                new NpgsqlParameter("@MangaId", mangaId),
                new NpgsqlParameter("@CharacterId", characterId));
        }

        public virtual async Task ProcessBulkRelationshipsAsync(IEnumerable<(Manga Manga, MangaRelations Relations)> batch)
        {
            if (batch == null) return;
            var batchList = batch.ToList();
            if (batchList.Count == 0) return;

            _logger.LogInformation("Optimized Bulk Relations: Processing batch of {Count} manga...", batchList.Count);
            var sw = Stopwatch.StartNew();

            var transaction = await _tagQuery.BeginTransactionAsync();
            try
            {
                // 1. Process Tags
                await ProcessTagsBulkAsync(batchList);

                // 2. Process Authors
                await ProcessAuthorsBulkAsync(batchList);

                // 3. Process Artists
                await ProcessArtistsBulkAsync(batchList);

                // 4. Process Events
                await ProcessEventsBulkAsync(batchList);

                // 5. Process Groups
                await ProcessGroupsBulkAsync(batchList);

                // 6. Process Series
                await ProcessSeriesBulkAsync(batchList);

                // 7. Process Magazines
                await ProcessMagazinesBulkAsync(batchList);

                // 8. Process Characters
                await ProcessCharactersBulkAsync(batchList);

                await _tagQuery.CommitTransactionAsync(transaction);
                _logger.LogInformation("Optimized Bulk Relations: Completed in {ElapsedMs}ms", sw.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                try
                {
                    await _tagQuery.RollbackTransactionAsync(transaction);
                }
                catch (Exception rollbackEx)
                {
                    _logger.LogError(rollbackEx, "Failed to rollback relationship bulk transaction");
                }

                _logger.LogError(ex, "Error in ProcessBulkRelationshipsAsync. Transaction rolled back.");
                throw;
            }
        }

        private async Task ProcessTagsBulkAsync(List<(Manga Manga, MangaRelations Relations)> batch)
        {
            var allMangaTags = batch
                .Where(x => x.Relations.MangaTags != null)
                .SelectMany(x => x.Relations.MangaTags!.Select(mt => (x.Manga.MangaId, mt.Tag)))
                .Where(x => x.Tag != null)
                .ToList();

            if (allMangaTags.Count == 0) return;

            // Deduplicate tags for upsert
            var uniqueTags = allMangaTags
                .Select(x => x.Tag!)
                .GroupBy(t => (t.TagName ?? string.Empty, t.Prefix ?? string.Empty))
                .Select(g => g.First())
                .ToList();

            // Bulk Upsert Tags
            var tagMap = new Dictionary<(string Name, string Prefix), int>();

            // PostgreSQL can handle many values, but let's keep it reasonable
            const int SQL_BATCH_SIZE = 100;
            for (int i = 0; i < uniqueTags.Count; i += SQL_BATCH_SIZE)
            {
                var subBatch = uniqueTags.Skip(i).Take(SQL_BATCH_SIZE).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""Tags"" (""TagName"", ""Prefix"", ""Description"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@Name{j}, @Prefix{j}, @Desc{j})");
                    var normalizedName = subBatch[j].TagName ?? string.Empty;
                    var normalizedPrefix = subBatch[j].Prefix ?? string.Empty;
                    parameters.Add(new NpgsqlParameter($"@Name{j}", normalizedName));
                    parameters.Add(new NpgsqlParameter($"@Prefix{j}", normalizedPrefix));
                    parameters.Add(new NpgsqlParameter($"@Desc{j}", subBatch[j].Description != null ? (object)subBatch[j].Description : DBNull.Value));
                }

                sql.Append(@" ON CONFLICT (""TagName"", ""Prefix"") DO UPDATE SET 
                    ""Description"" = CASE WHEN ""Tags"".""Description"" IS NULL OR ""Tags"".""Description"" = '' THEN EXCLUDED.""Description"" ELSE ""Tags"".""Description"" END 
                    RETURNING ""TagId"", ""TagName"", ""Prefix"", ""Description"";");

                var result = await _tagQuery.FromSqlRawAsync<Tag>(sql.ToString(), [.. parameters]);
                foreach (var t in result)
                {
                    tagMap[((t.TagName ?? string.Empty), (t.Prefix ?? string.Empty))] = t.TagId;
                }
            }

            // Bulk Insert MangaTags
            var mangaTagBatch = allMangaTags
                .Select(x => (x.MangaId, TagId: tagMap.TryGetValue(((x.Tag!.TagName ?? string.Empty), (x.Tag.Prefix ?? string.Empty)), out var id) ? (int?)id : null))
                .Where(x => x.TagId.HasValue)
                .Select(x => (x.MangaId, TagId: x.TagId!.Value))
                .Distinct()
                .ToList();

            for (int i = 0; i < mangaTagBatch.Count; i += SQL_BATCH_SIZE)
            {
                var subBatch = mangaTagBatch.Skip(i).Take(SQL_BATCH_SIZE).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""MangaTags"" (""MangaId"", ""TagId"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@M{j}, @T{j})");
                    parameters.Add(new NpgsqlParameter($"@M{j}", subBatch[j].MangaId));
                    parameters.Add(new NpgsqlParameter($"@T{j}", subBatch[j].TagId));
                }

                sql.Append(@" ON CONFLICT (""MangaId"", ""TagId"") DO NOTHING;");
                await _mangaTagQuery.ExecuteSqlRawAsync<int>(sql.ToString(), [.. parameters]);
            }
        }

        private async Task ProcessAuthorsBulkAsync(List<(Manga Manga, MangaRelations Relations)> batch)
        {
            var allItems = batch
                .Where(x => x.Relations.MangaAuthors != null)
                .SelectMany(x => x.Relations.MangaAuthors!.Select(ma => (MangaId: x.Manga.MangaId, Entity: ma.Author)))
                .Where(x => x.Entity != null)
                .ToList();

            if (allItems.Count == 0) return;

            var uniqueEntities = allItems.Select(x => x.Entity!).GroupBy(e => e.Name ?? string.Empty).Select(g => g.First()).ToList();
            var resultMap = new Dictionary<string, int>();

            for (int i = 0; i < uniqueEntities.Count; i += 100)
            {
                var subBatch = uniqueEntities.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""Authors"" (""Name"", ""Description"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@N{j}, @D{j})");
                    parameters.Add(new NpgsqlParameter($"@N{j}", subBatch[j].Name));
                    parameters.Add(new NpgsqlParameter($"@D{j}", (object?)subBatch[j].Description ?? DBNull.Value));
                }

                sql.Append(@" ON CONFLICT (""Name"") DO UPDATE SET 
                    ""Description"" = CASE WHEN ""Authors"".""Description"" IS NULL OR ""Authors"".""Description"" = '' THEN EXCLUDED.""Description"" ELSE ""Authors"".""Description"" END 
                    RETURNING ""AuthorId"", ""Name"", ""Description"";");

                var result = await _authorQuery.FromSqlRawAsync<Author>(sql.ToString(), [.. parameters]);
                foreach (var r in result) resultMap[r.Name ?? ""] = r.AuthorId;
            }

            var joinBatch = allItems
                .Select(x => (x.MangaId, Id: resultMap.TryGetValue(x.Entity!.Name!, out var id) ? (int?)id : null))
                .Where(x => x.Id.HasValue).Select(x => (x.MangaId, Id: x.Id!.Value)).Distinct().ToList();

            for (int i = 0; i < joinBatch.Count; i += 100)
            {
                var subBatch = joinBatch.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""MangaAuthors"" (""MangaId"", ""AuthorId"", ""MangaAuthorId"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@M{j}, @E{j}, 0)");
                    parameters.Add(new NpgsqlParameter($"@M{j}", subBatch[j].MangaId));
                    parameters.Add(new NpgsqlParameter($"@E{j}", subBatch[j].Id));
                }

                sql.Append(@" ON CONFLICT (""MangaId"", ""AuthorId"") DO NOTHING;");
                await _mangaAuthorQuery.ExecuteSqlRawAsync<int>(sql.ToString(), [.. parameters]);
            }
        }

        private async Task ProcessArtistsBulkAsync(List<(Manga Manga, MangaRelations Relations)> batch)
        {
            var allItems = batch
                .Where(x => x.Relations.MangaArtists != null)
                .SelectMany(x => x.Relations.MangaArtists!.Select(ma => (MangaId: x.Manga.MangaId, Entity: ma.Artist)))
                .Where(x => x.Entity != null)
                .ToList();

            if (allItems.Count == 0) return;

            var uniqueEntities = allItems.Select(x => x.Entity!).GroupBy(e => e.Name ?? string.Empty).Select(g => g.First()).ToList();
            var resultMap = new Dictionary<string, int>();

            for (int i = 0; i < uniqueEntities.Count; i += 100)
            {
                var subBatch = uniqueEntities.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""Artists"" (""Name"", ""Description"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@N{j}, @D{j})");
                    parameters.Add(new NpgsqlParameter($"@N{j}", subBatch[j].Name));
                    parameters.Add(new NpgsqlParameter($"@D{j}", (object?)subBatch[j].Description ?? DBNull.Value));
                }

                sql.Append(@" ON CONFLICT (""Name"") DO UPDATE SET 
                    ""Description"" = CASE WHEN ""Artists"".""Description"" IS NULL OR ""Artists"".""Description"" = '' THEN EXCLUDED.""Description"" ELSE ""Artists"".""Description"" END 
                    RETURNING ""ArtistId"", ""Name"", ""Description"";");

                var result = await _artistQuery.FromSqlRawAsync<Artist>(sql.ToString(), [.. parameters]);
                foreach (var r in result) resultMap[r.Name ?? ""] = r.ArtistId;
            }

            var joinBatch = allItems
                .Select(x => (x.MangaId, Id: resultMap.TryGetValue(x.Entity!.Name!, out var id) ? (int?)id : null))
                .Where(x => x.Id.HasValue).Select(x => (x.MangaId, Id: x.Id!.Value)).Distinct().ToList();

            for (int i = 0; i < joinBatch.Count; i += 100)
            {
                var subBatch = joinBatch.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""MangaArtists"" (""MangaId"", ""ArtistId"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@M{j}, @E{j})");
                    parameters.Add(new NpgsqlParameter($"@M{j}", subBatch[j].MangaId));
                    parameters.Add(new NpgsqlParameter($"@E{j}", subBatch[j].Id));
                }

                sql.Append(@" ON CONFLICT (""MangaId"", ""ArtistId"") DO NOTHING;");
                await _mangaArtistQuery.ExecuteSqlRawAsync<int>(sql.ToString(), [.. parameters]);
            }
        }

        private async Task ProcessEventsBulkAsync(List<(Manga Manga, MangaRelations Relations)> batch)
        {
            var allItems = batch
                .Where(x => x.Relations.MangaEvents != null)
                .SelectMany(x => x.Relations.MangaEvents!.Select(me => (MangaId: x.Manga.MangaId, Entity: me.Event)))
                .Where(x => x.Entity != null)
                .ToList();

            if (allItems.Count == 0) return;

            var uniqueEntities = allItems.Select(x => x.Entity!).GroupBy(e => e.Name ?? string.Empty).Select(g => g.First()).ToList();
            var resultMap = new Dictionary<string, int>();

            for (int i = 0; i < uniqueEntities.Count; i += 100)
            {
                var subBatch = uniqueEntities.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""Events"" (""Name"", ""Description"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@N{j}, @D{j})");
                    parameters.Add(new NpgsqlParameter($"@N{j}", subBatch[j].Name));
                    parameters.Add(new NpgsqlParameter($"@D{j}", (object?)subBatch[j].Description ?? DBNull.Value));
                }

                sql.Append(@" ON CONFLICT (""Name"") DO UPDATE SET 
                    ""Description"" = CASE WHEN ""Events"".""Description"" IS NULL OR ""Events"".""Description"" = '' THEN EXCLUDED.""Description"" ELSE ""Events"".""Description"" END 
                    RETURNING ""EventId"", ""Name"", ""Description"";");

                var result = await _eventQuery.FromSqlRawAsync<Event>(sql.ToString(), [.. parameters]);
                foreach (var r in result) resultMap[r.Name ?? ""] = r.EventId;
            }

            var joinBatch = allItems
                .Select(x => (x.MangaId, Id: resultMap.TryGetValue(x.Entity!.Name!, out var id) ? (int?)id : null))
                .Where(x => x.Id.HasValue).Select(x => (x.MangaId, Id: x.Id!.Value)).Distinct().ToList();

            for (int i = 0; i < joinBatch.Count; i += 100)
            {
                var subBatch = joinBatch.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""MangaEvents"" (""MangaId"", ""EventId"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@M{j}, @E{j})");
                    parameters.Add(new NpgsqlParameter($"@M{j}", subBatch[j].MangaId));
                    parameters.Add(new NpgsqlParameter($"@E{j}", subBatch[j].Id));
                }

                sql.Append(@" ON CONFLICT (""MangaId"", ""EventId"") DO NOTHING;");
                await _mangaEventQuery.ExecuteSqlRawAsync<int>(sql.ToString(), [.. parameters]);
            }
        }

        private async Task ProcessGroupsBulkAsync(List<(Manga Manga, MangaRelations Relations)> batch)
        {
            var allItems = batch
                .Where(x => x.Relations.MangaGroups != null)
                .SelectMany(x => x.Relations.MangaGroups!.Select(mg => (MangaId: x.Manga.MangaId, Entity: mg.Group)))
                .Where(x => x.Entity != null)
                .ToList();

            if (allItems.Count == 0) return;

            var uniqueEntities = allItems.Select(x => x.Entity!).GroupBy(e => e.Name ?? string.Empty).Select(g => g.First()).ToList();
            var resultMap = new Dictionary<string, int>();

            for (int i = 0; i < uniqueEntities.Count; i += 100)
            {
                var subBatch = uniqueEntities.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""Groups"" (""Name"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@N{j})");
                    parameters.Add(new NpgsqlParameter($"@N{j}", subBatch[j].Name));
                }

                sql.Append(@" ON CONFLICT (""Name"") DO UPDATE SET ""Name"" = EXCLUDED.""Name"" 
                    RETURNING ""Id"", ""Name"";");

                var result = await _groupQuery.FromSqlRawAsync<Group>(sql.ToString(), [.. parameters]);
                foreach (var r in result) resultMap[r.Name!] = r.Id;
            }

            var joinBatch = allItems
                .Select(x => (x.MangaId, Id: resultMap.TryGetValue(x.Entity!.Name!, out var id) ? (int?)id : null))
                .Where(x => x.Id.HasValue).Select(x => (x.MangaId, Id: x.Id!.Value)).Distinct().ToList();

            for (int i = 0; i < joinBatch.Count; i += 100)
            {
                var subBatch = joinBatch.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""MangaGroups"" (""MangaId"", ""GroupId"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@M{j}, @E{j})");
                    parameters.Add(new NpgsqlParameter($"@M{j}", subBatch[j].MangaId));
                    parameters.Add(new NpgsqlParameter($"@E{j}", subBatch[j].Id));
                }

                sql.Append(@" ON CONFLICT (""MangaId"", ""GroupId"") DO NOTHING;");
                await _mangaGroupQuery.ExecuteSqlRawAsync<int>(sql.ToString(), [.. parameters]);
            }
        }

        private async Task ProcessSeriesBulkAsync(List<(Manga Manga, MangaRelations Relations)> batch)
        {
            var allItems = batch
                .Where(x => x.Relations.MangaSeries != null)
                .SelectMany(x => x.Relations.MangaSeries!.Select(ms => (MangaId: x.Manga.MangaId, Entity: ms.Series)))
                .Where(x => x.Entity != null)
                .ToList();

            if (allItems.Count == 0) return;

            var uniqueEntities = allItems.Select(x => x.Entity!).GroupBy(e => e.Name ?? string.Empty).Select(g => g.First()).ToList();
            var resultMap = new Dictionary<string, int>();

            for (int i = 0; i < uniqueEntities.Count; i += 100)
            {
                var subBatch = uniqueEntities.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""Series"" (""Name"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@N{j})");
                    parameters.Add(new NpgsqlParameter($"@N{j}", subBatch[j].Name));
                }

                sql.Append(@" ON CONFLICT (""Name"") DO UPDATE SET ""Name"" = EXCLUDED.""Name"" 
                    RETURNING ""SeriesId"", ""Name"";");

                var result = await _seriesQuery.FromSqlRawAsync<Series>(sql.ToString(), [.. parameters]);
                foreach (var r in result) resultMap[r.Name!] = r.SeriesId;
            }

            var joinBatch = allItems
                .Select(x => (x.MangaId, Id: resultMap.TryGetValue(x.Entity!.Name!, out var id) ? (int?)id : null))
                .Where(x => x.Id.HasValue).Select(x => (x.MangaId, Id: x.Id!.Value)).Distinct().ToList();

            for (int i = 0; i < joinBatch.Count; i += 100)
            {
                var subBatch = joinBatch.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""MangaSeries"" (""MangaId"", ""SeriesId"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@M{j}, @E{j})");
                    parameters.Add(new NpgsqlParameter($"@M{j}", subBatch[j].MangaId));
                    parameters.Add(new NpgsqlParameter($"@E{j}", subBatch[j].Id));
                }

                sql.Append(@" ON CONFLICT (""MangaId"", ""SeriesId"") DO NOTHING;");
                await _mangaSeriesQuery.ExecuteSqlRawAsync<int>(sql.ToString(), [.. parameters]);
            }
        }

        private async Task ProcessMagazinesBulkAsync(List<(Manga Manga, MangaRelations Relations)> batch)
        {
            var allItems = batch
                .Where(x => x.Relations.MangaMagazines != null)
                .SelectMany(x => x.Relations.MangaMagazines!.Select(mm => (MangaId: x.Manga.MangaId, Entity: mm.Magazine)))
                .Where(x => x.Entity != null)
                .ToList();

            if (allItems.Count == 0) return;

            var uniqueEntities = allItems.Select(x => x.Entity!).GroupBy(e => e.Name ?? string.Empty).Select(g => g.First()).ToList();
            var resultMap = new Dictionary<string, int>();

            for (int i = 0; i < uniqueEntities.Count; i += 100)
            {
                var subBatch = uniqueEntities.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""Magazines"" (""Name"", ""Description"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@N{j}, @D{j})");
                    parameters.Add(new NpgsqlParameter($"@N{j}", subBatch[j].Name));
                    parameters.Add(new NpgsqlParameter($"@D{j}", (object?)subBatch[j].Description ?? DBNull.Value));
                }

                sql.Append(@" ON CONFLICT (""Name"") DO UPDATE SET 
                    ""Description"" = CASE WHEN ""Magazines"".""Description"" IS NULL OR ""Magazines"".""Description"" = '' THEN EXCLUDED.""Description"" ELSE ""Magazines"".""Description"" END 
                    RETURNING ""MagazineId"", ""Name"", ""Description"";");

                var result = await _magazineQuery.FromSqlRawAsync<Magazine>(sql.ToString(), [.. parameters]);
                foreach (var r in result) resultMap[r.Name!] = r.MagazineId;
            }

            var joinBatch = allItems
                .Select(x => (x.MangaId, Id: resultMap.TryGetValue(x.Entity!.Name!, out var id) ? (int?)id : null))
                .Where(x => x.Id.HasValue).Select(x => (x.MangaId, Id: x.Id!.Value)).Distinct().ToList();

            for (int i = 0; i < joinBatch.Count; i += 100)
            {
                var subBatch = joinBatch.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""MangaMagazines"" (""MangaId"", ""MagazineId"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@M{j}, @E{j})");
                    parameters.Add(new NpgsqlParameter($"@M{j}", subBatch[j].MangaId));
                    parameters.Add(new NpgsqlParameter($"@E{j}", subBatch[j].Id));
                }

                sql.Append(@" ON CONFLICT (""MangaId"", ""MagazineId"") DO NOTHING;");
                await _mangaMagazineQuery.ExecuteSqlRawAsync<int>(sql.ToString(), [.. parameters]);
            }
        }

        private async Task ProcessCharactersBulkAsync(List<(Manga Manga, MangaRelations Relations)> batch)
        {
            var allItems = batch
                .Where(x => x.Relations.MangaCharacters != null)
                .SelectMany(x => x.Relations.MangaCharacters!.Select(mc => (MangaId: x.Manga.MangaId, Entity: mc.Character)))
                .Where(x => x.Entity != null)
                .ToList();

            if (allItems.Count == 0) return;

            var uniqueEntities = allItems.Select(x => x.Entity!).GroupBy(e => e.Name ?? string.Empty).Select(g => g.First()).ToList();
            var resultMap = new Dictionary<string, int>();

            for (int i = 0; i < uniqueEntities.Count; i += 100)
            {
                var subBatch = uniqueEntities.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""Characters"" (""Name"", ""Description"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@N{j}, @D{j})");
                    parameters.Add(new NpgsqlParameter($"@N{j}", subBatch[j].Name));
                    parameters.Add(new NpgsqlParameter($"@D{j}", (object?)subBatch[j].Description ?? DBNull.Value));
                }

                sql.Append(@" ON CONFLICT (""Name"") DO UPDATE SET 
                    ""Description"" = CASE WHEN ""Characters"".""Description"" IS NULL OR ""Characters"".""Description"" = '' THEN EXCLUDED.""Description"" ELSE ""Characters"".""Description"" END 
                    RETURNING ""CharacterId"", ""Name"", ""Description"";");

                var result = await _characterQuery.FromSqlRawAsync<Character>(sql.ToString(), [.. parameters]);
                foreach (var r in result) resultMap[r.Name!] = r.CharacterId;
            }

            var joinBatch = allItems
                .Select(x => (x.MangaId, Id: resultMap.TryGetValue(x.Entity!.Name!, out var id) ? (int?)id : null))
                .Where(x => x.Id.HasValue).Select(x => (x.MangaId, Id: x.Id!.Value)).Distinct().ToList();

            for (int i = 0; i < joinBatch.Count; i += 100)
            {
                var subBatch = joinBatch.Skip(i).Take(100).ToList();
                var sql = new System.Text.StringBuilder(@"INSERT INTO ""MangaCharacters"" (""MangaId"", ""CharacterId"", ""MangaCharacterId"") VALUES ");
                var parameters = new List<NpgsqlParameter>();

                for (int j = 0; j < subBatch.Count; j++)
                {
                    if (j > 0) sql.Append(", ");
                    sql.Append(CultureInfo.InvariantCulture, $"(@M{j}, @E{j}, 0)");
                    parameters.Add(new NpgsqlParameter($"@M{j}", subBatch[j].MangaId));
                    parameters.Add(new NpgsqlParameter($"@E{j}", subBatch[j].Id));
                }

                sql.Append(@" ON CONFLICT (""MangaId"", ""CharacterId"") DO NOTHING;");
                await _mangaCharacterQuery.ExecuteSqlRawAsync<int>(sql.ToString(), [.. parameters]);
            }
        }
    }
}
