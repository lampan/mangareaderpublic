namespace MangaReaderAPI.Data.Models.DTO
{
    /// <summary>
    /// Request model for advanced search with multiple filters
    /// </summary>
    public class AdvancedSearchRequest
    {
        /// <summary>
        /// Raw query string with advanced syntax (e.g., "artist:name -tag language:en").
        /// When provided, this is parsed and takes precedence over individual filter fields.
        /// Supports: quotes, exclusion (-), OR (~), namespaces (artist:, f:, language:), wildcards (*), exact ($)
        /// </summary>
        public string? Query { get; set; }

        /// <summary>
        /// Text search term (searches title and description)
        /// </summary>
        public string? Term { get; set; }

        /// <summary>
        /// Filter by tag IDs (AND logic - must have all specified tags)
        /// </summary>
        public List<int>? TagIds { get; set; }

        /// <summary>
        /// Filter by category IDs (OR logic - can match any of the specified categories)
        /// </summary>
        public List<int>? CategoryIds { get; set; }

        /// <summary>
        /// Filter by author IDs (OR logic - can have any of the specified authors)
        /// </summary>
        public List<int>? AuthorIds { get; set; }

        /// <summary>
        /// Filter by artist IDs (OR logic - can have any of the specified artists)
        /// </summary>
        public List<int>? ArtistIds { get; set; }

        /// <summary>
        /// Filter by series IDs (OR logic - can belong to any of the specified series)
        /// </summary>
        public List<int>? SeriesIds { get; set; }

        /// <summary>
        /// Filter by language (exact match)
        /// </summary>
        public string? Language { get; set; }

        /// <summary>
        /// Sort field: "title", "dateAdded", "rating", "lastViewed", "viewCount"
        /// </summary>
        public string? SortBy { get; set; }

        /// <summary>
        /// Sort in descending order (default: true)
        /// </summary>
        public bool Descending { get; set; } = true;

        /// <summary>
        /// Page number (1-based, default: 1)
        /// </summary>
        public int PageNumber { get; set; } = 1;

        /// <summary>
        /// Page size (default: 24, max: 100)
        /// </summary>
        public int PageSize { get; set; } = 24;
    }
}
