namespace MangaReaderAPI.Data.Models.DTO
{
    /// <summary>
    /// Represents a search suggestion for autocomplete functionality
    /// </summary>
    public class SearchSuggestionDTO
    {
        /// <summary>
        /// The type of entity (tag, artist, author, series, group, character, parody)
        /// </summary>
        public string Type { get; set; } = string.Empty;

        /// <summary>
        /// The actual name/value of the entity
        /// </summary>
        public string Value { get; set; } = string.Empty;

        /// <summary>
        /// For tags: the prefix (female, male, other, mixed)
        /// </summary>
        public string? Prefix { get; set; }

        /// <summary>
        /// Pre-formatted search term for use in the search box (e.g., "female:schoolgirl", "artist:tomoe")
        /// </summary>
        public string SearchTerm { get; set; } = string.Empty;

        /// <summary>
        /// Number of manga with this entity
        /// </summary>
        public int? Count { get; set; }
    }
}
