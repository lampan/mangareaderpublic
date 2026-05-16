using System.Collections.Generic;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Models;

namespace MangaReaderAPI.Data.Services
{
    public interface IMangaRelationshipHandler
    {
        Task ProcessAllRelationshipsAsync(Manga manga, MangaRelations relations);
        Task AddRelationsAsync(Manga manga, MangaRelations relations);
        Task UpdateRelationsAsync(int mangaId, MangaRelations relations);
        Task ProcessTagsAsync(Manga manga, ICollection<MangaTag>? mangaTags);
        Task ProcessAuthorsAsync(Manga manga, ICollection<MangaAuthor>? mangaAuthors);
        Task ProcessArtistsAsync(Manga manga, ICollection<MangaArtist>? mangaArtists);
        Task ProcessEventsAsync(Manga manga, ICollection<MangaEvent>? mangaEvents);
        Task ProcessGroupsAsync(Manga manga, ICollection<MangaGroup>? mangaGroups);
        Task ProcessSeriesAsync(Manga manga, ICollection<MangaSeries>? mangaSeries);
        Task ProcessMagazinesAsync(Manga manga, ICollection<MangaMagazine>? mangaMagazines);
        /// <summary>
        /// Highly optimized bulk relationship processor that uses multi-row SQL upserts.
        /// Dramatically reduces database roundtrips for large batches.
        /// </summary>
        Task ProcessBulkRelationshipsAsync(IEnumerable<(Manga Manga, MangaRelations Relations)> batch);
    }
}