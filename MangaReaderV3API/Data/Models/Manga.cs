namespace MangaReaderAPI.Data.Models
{
    public class Manga
    {
        public int MangaId { get; set; } // Primary key
        public string? Title { get; set; } // Title of the manga
        public string? Description { get; set; } // Description or summary
        public string? Publisher { get; set; } // Publisher information
        public List<string>? Parodies { get; set; } // Parody information
        public DateTimeOffset? PublicationDate { get; set; } // Date of publication (nullable)
        public string? ThumbnailPath { get; set; } // Path or URL to the thumbnail image
        public string? FilePath { get; set; } // File path to the manga content (could be a local path or URL)
        public string? FileHash { get; set; } // Hash of the manga file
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
        public int? TotalPages { get; set; } // Add this property
        public string? ExternalUrl { get; set; }
        public string? Language { get; set; } // Language of the manga (e.g. English, Japanese, etc.)
        public List<string>? Characters { get; set; }
        public DateTimeOffset? ThumbnailLastModified { get; set; } // Last modified date of the thumbnail image
        public List<string>? Locations { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset LastModified { get; set; }
        public DateTimeOffset? PublishedOn { get; set; }
        public int ViewCount { get; set; }
        public int SearchCount { get; set; }
        public DateTimeOffset LastViewed { get; set; } = DateTimeOffset.MinValue;
        public DateTimeOffset LastSearched { get; set; } = DateTimeOffset.MinValue;

        // API Processing tracking fields
        public bool IsApiProcessed { get; set; }
        public DateTimeOffset? LastApiProcessed { get; set; }
        public string? ApiSource { get; set; }
        public bool ApiProcessingFailed { get; set; }
        public string? ApiProcessingError { get; set; }

        // Navigation properties
        public int? CategoryId { get; set; } // Foreign key for Category (nullable)
        public Category? Category { get; set; } // Navigation property for Category


        public ICollection<MangaTag> MangaTags { get; set; } = [];
        public ICollection<MangaPage> MangaPages { get; set; } = [];
        public ICollection<MangaAuthor> MangaAuthors { get; set; } = [];
        public ICollection<MangaArtist> MangaArtists { get; set; } = [];
        public ICollection<MangaSeries> MangaSeries { get; set; } = [];
        public ICollection<MangaEvent> MangaEvents { get; set; } = [];
        public ICollection<MangaGroup> MangaGroups { get; set; } = [];
        public ICollection<MangaMagazine> MangaMagazines { get; set; } = [];
        public ICollection<MangaCharacter> MangaCharacters { get; set; } = [];

        // New navigation properties for chapter linking and source tracking
        public ICollection<MangaChapterLink>? ChapterLinks { get; set; }
        public ICollection<MangaSource>? Sources { get; set; }
        public ICollection<UserReadingProgress>? UserProgress { get; set; }

        // Additional properties can be added as per your application requirements
    }
}