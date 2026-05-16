namespace MangaReaderAPI.Enums
{
    /// <summary>
    /// Enum representing different metadata pattern types for manga filenames
    /// </summary>
    public enum MetadataPatternType
    {
        /// <summary>
        /// Format: [Author] Title (Series) {Tags}
        /// </summary>
        AuthorTitleSeriesTags,

        /// <summary>
        /// Format: Title - Author (Series) {Tags}
        /// </summary>
        TitleAuthorSeriesTags,

        /// <summary>
        /// Format: (Series) Title [Author] {Tags}
        /// </summary>
        SeriesTitleAuthorTags,

        /// <summary>
        /// Format: Title (Series) [Author] {Tags}
        /// </summary>
        TitleSeriesAuthorTags,

        /// <summary>
        /// Format: Title [Tag1] [Tag2] [Tag3]
        /// </summary>
        TitleWithTags,

        /// <summary>
        /// Format: Title {Tags}
        /// </summary>
        TitleTags
    }
}