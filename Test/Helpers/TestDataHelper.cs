using MangaReaderAPI.Data.Models;

namespace Test.Helpers
{
    public static class TestDataHelper
    {
        private static readonly MangaTestDataGenerator _dataGenerator = new MangaTestDataGenerator();

        /// <summary>
        /// Creates a valid Manga entity for testing
        /// </summary>
        public static Manga CreateValidManga(string title = "Test Manga", string description = "Test Description")
        {
            var manga = _dataGenerator.GenerateMinimalManga();
            manga.Title = title;
            manga.Description = description;
            return manga;
        }

        /// <summary>
        /// Creates a valid Tag entity for testing
        /// </summary>
        public static Tag CreateValidTag(string tagName = "TestTag")
        {
            var tag = _dataGenerator.GenerateTag();
            tag.TagName = tagName;
            return tag;
        }

        /// <summary>
        /// Creates a valid Author entity for testing
        /// </summary>
        public static Author CreateValidAuthor(string name = "Test Author")
        {
            var author = _dataGenerator.GenerateAuthor();
            author.Name = name;
            return author;
        }

        /// <summary>
        /// Creates a valid Series entity for testing
        /// </summary>
        public static Series CreateValidSeries(string name = "Test Series")
        {
            var series = _dataGenerator.GenerateSeries();
            series.Name = name;
            return series;
        }
    }
}