namespace MangaReaderAPI.Data.Models.DTO
{
    public class MangaDTO
    {
        public int MangaId { get; set; } // Primary key
        public string? Title { get; set; } // Title of the manga
        public string? Description { get; set; } // Description or summary
        public string? Publisher { get; set; } // Publisher information
        public List<string>? Parodies { get; set; } // Parody information
        public DateTimeOffset? PublicationDate { get; set; } // Date of publication (nullable)
        public string? ThumbnailPath { get; set; } // Path or URL to the thumbnail image
        public string? FilePath { get; set; } // File path to the manga content (could be a local path or URL)
        public string? FileHash { get; init; } // Hash of the manga file
        public long FileSize { get; set; } // Size of the manga file in bytes
        public DateTimeOffset? DateAdded { get; set; } // Date added to the database (nullable)
        public DateTimeOffset? DateUpdated { get; set; } // Date updated in the database (nullable)
        public DateTimeOffset? DateRead { get; set; } // Date read by the user (nullable)
        public DateTimeOffset? DateCompleted { get; set; } // Date completed by the user (nullable)
        public int? Rating { get; set; } // Rating given by the user (nullable)
        public string? Status { get; set; } // Status of the manga (e.g. ongoing, completed, dropped, etc.)
        public string? Source { get; set; } // Source of the manga (e.g. MangaDex, MangaFox, etc.)
        public string? SourceId { get; set; } // ID of the manga in the source website
        public string? SourceUrl { get; set; } // URL of the manga in the source website
        public string? URL { get; set; } // URL of the manga in the source website
        public int? TotalPages { get; set; } // Total number of pages
        public string? ExternalUrl { get; set; }
        public string? Language { get; set; } // Language of the manga (e.g. English, Japanese, etc.)
        public List<string>? Characters { get; set; } // Characters in the manga
        public DateTimeOffset? ThumbnailLastModified { get; set; } // Last modified date of the thumbnail image
        public List<string>? Locations { get; set; } // Locations featured in the manga
        public DateTimeOffset CreatedAt { get; set; } // Creation date
        public DateTimeOffset LastModified { get; set; } // Last modified date
        public DateTimeOffset? PublishedOn { get; set; } // Published date
        public int ViewCount { get; set; }
        public int SearchCount { get; set; }
        public DateTimeOffset LastViewed { get; set; } = DateTimeOffset.MinValue; // Last viewed date
        public DateTimeOffset LastSearched { get; set; } = DateTimeOffset.MinValue; // Last searched date

        // API Processing tracking fields
        public bool IsApiProcessed { get; set; }
        public DateTimeOffset? LastApiProcessed { get; set; }
        public string? ApiSource { get; set; }
        public bool ApiProcessingFailed { get; set; }
        public string? ApiProcessingError { get; set; }

        public int? CategoryId { get; set; }
        public CategoryDTO? Category { get; set; }

        // Related entities
        public List<MangaTagDto>? MangaTags { get; set; } // Tags associated with the manga
        public List<MangaPageDto> MangaPages { get; set; } = new List<MangaPageDto>(); // Pages of the manga
        public List<MangaAuthorDTO>? MangaAuthors { get; set; }
        public List<MangaArtistDTO>? MangaArtists { get; set; }
        public List<MangaSeriesDTO>? MangaSeries { get; set; }
        public List<MangaEventDTO>? MangaEvents { get; set; }
        public List<MangaGroupDTO>? MangaGroups { get; set; }
        public List<MangaMagazineDTO>? MangaMagazines { get; set; }
    }
}