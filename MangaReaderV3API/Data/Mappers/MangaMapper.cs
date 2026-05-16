using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Data.Mappers
{
    public static class MangaMapper
    {
        public static MangaDTO ToDto(this Manga manga, bool includeNavigationProperties = true)
        {
            ArgumentNullException.ThrowIfNull(manga);

            var dto = new MangaDTO
            {
                MangaId = manga.MangaId,
                Title = manga.Title ?? string.Empty,
                Description = manga.Description,
                Publisher = manga.Publisher,
                Parodies = manga.Parodies ?? [],
                PublicationDate = manga.PublicationDate,
                ThumbnailPath = manga.ThumbnailPath,
                FilePath = manga.FilePath,
                FileHash = manga.FileHash,
                FileSize = manga.FileSize,
                DateAdded = manga.DateAdded ?? DateTimeOffset.UtcNow,
                DateUpdated = manga.DateUpdated ?? DateTimeOffset.UtcNow,
                DateRead = manga.DateRead,
                DateCompleted = manga.DateCompleted,
                Rating = manga.Rating,
                Status = manga.Status,
                Source = manga.Source,
                SourceId = manga.SourceId,
                SourceUrl = manga.SourceUrl,
                URL = manga.URL,
                TotalPages = manga.TotalPages,
                ExternalUrl = manga.ExternalUrl,
                Language = manga.Language,
                Characters = manga.Characters ?? [],
                ThumbnailLastModified = manga.ThumbnailLastModified,
                Locations = manga.Locations ?? [],
                CreatedAt = manga.CreatedAt,
                LastModified = manga.LastModified,
                PublishedOn = manga.PublishedOn,
                ViewCount = manga.ViewCount,
                SearchCount = manga.SearchCount,
                LastViewed = manga.LastViewed,
                LastSearched = manga.LastSearched,
                IsApiProcessed = manga.IsApiProcessed,
                LastApiProcessed = manga.LastApiProcessed,
                ApiSource = manga.ApiSource,
                ApiProcessingFailed = manga.ApiProcessingFailed,
                ApiProcessingError = manga.ApiProcessingError,
                CategoryId = manga.CategoryId,
                Category = manga.Category != null ? new CategoryDTO
                {
                    CategoryId = manga.Category.CategoryId,
                    CategoryName = manga.Category.CategoryName ?? string.Empty,
                    ParentCategoryId = manga.Category.ParentCategoryId,
                    CreatedAt = manga.Category.CreatedAt,
                    LastModified = manga.Category.LastModified
                    // Note: Avoiding recursive SubCategories map here for simplicity/perf unless needed
                } : null,

                // Initialize all navigation properties as empty collections by default
                MangaPages = [],
                MangaTags = [],
                MangaAuthors = [],
                MangaArtists = [],
                MangaSeries = [],
                MangaEvents = [],
                MangaGroups = [],
                MangaMagazines = []
            };

            if (includeNavigationProperties)
            {
                // Only populate navigation properties if includeNavigationProperties is true
                if (manga.MangaPages != null)
                {
                    dto.MangaPages = [.. manga.MangaPages.Select(mp => new MangaPageDto
                    {
                        MangaPageId = mp.MangaPageId,
                        MangaId = mp.MangaId,
                        PageNumber = mp.PageNumber,
                        PageImagePath = mp.PageImagePath,
                        ThumbnailImagePath = mp.ThumbnailImagePath
                    })];
                }

                if (manga.MangaTags != null)
                {
                    dto.MangaTags = [.. manga.MangaTags.Select(mt => new MangaTagDto
                    {
                        MangaTagId = mt.MangaTagId,
                        MangaId = mt.MangaId,
                        TagId = mt.TagId,
                        TagName = mt.Tag?.TagName ?? string.Empty,
                        Prefix = mt.Tag?.Prefix
                    })];
                }

                if (manga.MangaAuthors != null)
                {
                    dto.MangaAuthors = [.. manga.MangaAuthors.Select(ma => new MangaAuthorDTO
                    {
                        MangaId = ma.MangaId,
                        AuthorId = ma.AuthorId,
                        Name = ma.Author?.Name ?? string.Empty,
                        Description = ma.Author?.Description
                    })];
                }

                if (manga.MangaArtists != null)
                {
                    dto.MangaArtists = [.. manga.MangaArtists.Select(ma => new MangaArtistDTO
                    {
                        MangaId = ma.MangaId,
                        ArtistId = ma.ArtistId,
                        Name = ma.Artist?.Name ?? string.Empty,
                        Description = ma.Artist?.Description
                    })];
                }

                if (manga.MangaSeries != null)
                {
                    dto.MangaSeries = [.. manga.MangaSeries.Select(ms => new MangaSeriesDTO
                    {
                        MangaId = ms.MangaId,
                        SeriesId = ms.SeriesId,
                        Name = ms.Series?.Name ?? string.Empty
                    })];
                }

                if (manga.MangaEvents != null)
                {
                    dto.MangaEvents = [.. manga.MangaEvents.Select(me => new MangaEventDTO
                    {
                        MangaId = me.MangaId,
                        EventId = me.EventId,
                        Name = me.Event?.Name ?? string.Empty
                    })];
                }

                if (manga.MangaGroups != null)
                {
                    dto.MangaGroups = [.. manga.MangaGroups.Select(mg => new MangaGroupDTO
                    {
                        MangaId = mg.MangaId,
                        GroupId = mg.GroupId,
                        Name = mg.Group?.Name ?? string.Empty
                    })];
                }

                if (manga.MangaMagazines != null)
                {
                    dto.MangaMagazines = [.. manga.MangaMagazines.Select(mm => new MangaMagazineDTO
                    {
                        MangaId = mm.MangaId,
                        MagazineId = mm.MagazineId,
                        Name = mm.Magazine?.Name ?? string.Empty
                    })];
                }
            }

            return dto;
        }

        public static Manga ToEntity(this MangaDTO dto)
        {
            var entity = new Manga
            {
                MangaId = dto.MangaId,
                Title = dto.Title,
                Description = dto.Description,
                Publisher = dto.Publisher,
                Parodies = dto.Parodies,
                PublicationDate = dto.PublicationDate,
                ThumbnailPath = dto.ThumbnailPath,
                FilePath = dto.FilePath,
                FileHash = dto.FileHash,
                FileSize = dto.FileSize,
                DateAdded = dto.DateAdded,
                DateUpdated = dto.DateUpdated,
                DateRead = dto.DateRead,
                DateCompleted = dto.DateCompleted,
                Rating = dto.Rating,
                Status = dto.Status,
                Source = dto.Source,
                SourceId = dto.SourceId,
                SourceUrl = dto.SourceUrl,
                URL = dto.URL,
                TotalPages = dto.TotalPages,
                ExternalUrl = dto.ExternalUrl,
                Language = dto.Language,
                Characters = dto.Characters,
                ThumbnailLastModified = dto.ThumbnailLastModified,
                Locations = dto.Locations,
                CreatedAt = dto.CreatedAt,
                LastModified = dto.LastModified,
                PublishedOn = dto.PublishedOn,
                ViewCount = dto.ViewCount,
                SearchCount = dto.SearchCount,
                LastViewed = dto.LastViewed,
                LastSearched = dto.LastSearched,
                IsApiProcessed = dto.IsApiProcessed,
                LastApiProcessed = dto.LastApiProcessed,
                ApiSource = dto.ApiSource,
                ApiProcessingFailed = dto.ApiProcessingFailed,
                ApiProcessingError = dto.ApiProcessingError,
                CategoryId = dto.CategoryId // Enable manual setting of category
            };

            // Handle MangaTags
            if (dto.MangaTags != null && dto.MangaTags.Count > 0)
            {
                entity.MangaTags = [.. dto.MangaTags.Select(t => new MangaTag
                {
                    MangaId = t.MangaId,
                    TagId = t.TagId,
                    Tag = new Tag { TagId = t.TagId, TagName = t.TagName, Prefix = t.Prefix }
                })];
            }
            else
            {
                entity.MangaTags = [];
            }

            // Handle MangaAuthors
            if (dto.MangaAuthors != null && dto.MangaAuthors.Count > 0)
            {
                entity.MangaAuthors = [.. dto.MangaAuthors.Select(a => new MangaAuthor
                {
                    MangaId = a.MangaId,
                    AuthorId = a.AuthorId,
                    Author = new Author { AuthorId = a.AuthorId, Name = a.Name, Description = a.Description }
                })];
            }
            else
            {
                entity.MangaAuthors = [];
            }

            // Handle MangaArtists
            if (dto.MangaArtists != null && dto.MangaArtists.Count > 0)
            {
                entity.MangaArtists = [.. dto.MangaArtists.Select(a => new MangaArtist
                {
                    MangaId = a.MangaId,
                    ArtistId = a.ArtistId,
                    Artist = new Artist { ArtistId = a.ArtistId, Name = a.Name, Description = a.Description }
                })];
            }
            else
            {
                entity.MangaArtists = [];
            }

            // Handle MangaGroups
            if (dto.MangaGroups != null && dto.MangaGroups.Count > 0)
            {
                entity.MangaGroups = [.. dto.MangaGroups.Select(g => new MangaGroup
                {
                    MangaId = g.MangaId,
                    GroupId = g.GroupId,
                    Group = new Group { Id = g.GroupId, Name = g.Name }
                })];
            }
            else
            {
                entity.MangaGroups = [];
            }

            // Handle MangaSeries
            if (dto.MangaSeries != null && dto.MangaSeries.Count > 0)
            {
                entity.MangaSeries = [.. dto.MangaSeries.Select(s => new MangaSeries
                {
                    MangaId = s.MangaId,
                    SeriesId = s.SeriesId,
                    Series = new Series { SeriesId = s.SeriesId, Name = s.Name }
                })];
            }
            else
            {
                entity.MangaSeries = [];
            }

            // Handle MangaEvents
            if (dto.MangaEvents != null && dto.MangaEvents.Count > 0)
            {
                entity.MangaEvents = [.. dto.MangaEvents.Select(e => new MangaEvent
                {
                    MangaId = e.MangaId,
                    EventId = e.EventId,
                    Event = new Event { EventId = e.EventId, Name = e.Name }
                })];
            }
            else
            {
                entity.MangaEvents = [];
            }

            // Handle MangaMagazines
            if (dto.MangaMagazines != null && dto.MangaMagazines.Count > 0)
            {
                entity.MangaMagazines = [.. dto.MangaMagazines.Select(m => new MangaMagazine
                {
                    MangaId = m.MangaId,
                    MagazineId = m.MagazineId,
                    Magazine = new Magazine { MagazineId = m.MagazineId, Name = m.Name }
                })];
            }
            else
            {
                entity.MangaMagazines = [];
            }

            // Handle MangaPages
            if (dto.MangaPages != null && dto.MangaPages.Count > 0)
            {
                entity.MangaPages = [.. dto.MangaPages.Select(p => new MangaPage
                {
                    MangaPageId = p.MangaPageId,
                    MangaId = p.MangaId,
                    PageNumber = p.PageNumber ?? 0,
                    PageImagePath = p.PageImagePath,
                    ThumbnailImagePath = p.ThumbnailImagePath
                })];
            }
            else
            {
                entity.MangaPages = [];
            }

            return entity;
        }
    }
}
