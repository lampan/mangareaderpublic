using MangaReaderAPI.Services.Search;
using Xunit;

namespace MangaReaderV3.Test.Services
{
    public class SearchQueryParserTests
    {
        private readonly SearchQueryParser _parser = new();

        [Fact]
        public void Parse_EmptyQuery_ReturnsEmptyList()
        {
            var results = _parser.Parse("");
            Assert.Empty(results);
        }

        [Fact]
        public void Parse_SimpleTerms_ReturnsTokens()
        {
            var results = _parser.Parse("word1 word2");
            Assert.Equal(2, results.Count);
            Assert.Equal("word1", results[0].Term);
            Assert.Equal("word2", results[1].Term);
        }

        [Fact]
        public void Parse_QuotedString_ReturnsSingleToken()
        {
            var results = _parser.Parse("\"big sister\" word2");
            Assert.Equal(2, results.Count);
            Assert.Equal("big sister", results[0].Term);
            Assert.True(results[0].IsExact);
            Assert.Equal("word2", results[1].Term);
            Assert.False(results[1].IsExact);
        }

        [Fact]
        public void Parse_Underscore_IsPreserved()
        {
            var results = _parser.Parse("big_sister");
            Assert.Single(results);
            Assert.Equal("big_sister", results[0].Term);
        }

        [Fact]
        public void Parse_Exclusion_SetsIsExcluded()
        {
            var results = _parser.Parse("-netorare");
            Assert.Single(results);
            Assert.Equal("netorare", results[0].Term);
            Assert.True(results[0].IsExcluded);
        }

        [Fact]
        public void Parse_OrOperator_SetsIsOr()
        {
            var results = _parser.Parse("~english ~japanese");
            Assert.Equal(2, results.Count);
            Assert.True(results[0].IsOr);
            Assert.True(results[1].IsOr);
        }

        [Fact]
        public void Parse_Wildcard_SetsIsWildcard()
        {
            var results = _parser.Parse("beach* sun%");
            Assert.Equal(2, results.Count);
            Assert.Equal("beach", results[0].Term);
            Assert.True(results[0].IsWildcard);
            Assert.Equal("sun", results[1].Term);
            Assert.True(results[1].IsWildcard);
        }

        [Fact]
        public void Parse_ExactMatch_SetsIsExact()
        {
            var results = _parser.Parse("f:wolf$");
            Assert.Single(results);
            Assert.Equal("wolf", results[0].Term);
            Assert.Equal("female", results[0].Namespace);
            Assert.True(results[0].IsExact);
        }

        [Fact]
        public void Parse_Namespaces_SetsCorrectNamespace()
        {
            var results = _parser.Parse("artist:akinosora f:bloomers l:en title:beach");
            Assert.Equal(4, results.Count);

            Assert.Equal("akinosora", results[0].Term);
            Assert.Equal("artist", results[0].Namespace);

            Assert.Equal("bloomers", results[1].Term);
            Assert.Equal("female", results[1].Namespace);

            Assert.Equal("en", results[2].Term);
            Assert.Equal("language", results[2].Namespace);

            Assert.Equal("beach", results[3].Term);
            Assert.Equal("title", results[3].Namespace);
        }

        [Fact]
        public void Parse_NamespaceAliases_NormalizeCorrectly()
        {
            var results = _parser.Parse("a:name circle:group p:series c:char m:tag");
            Assert.Equal(5, results.Count);

            Assert.Equal("artist", results[0].Namespace);
            Assert.Equal("group", results[1].Namespace);
            Assert.Equal("parody", results[2].Namespace);
            Assert.Equal("character", results[3].Namespace);
            Assert.Equal("male", results[4].Namespace);
        }

        [Fact]
        public void Parse_ComplexCombined_ParsedCorrectly()
        {
            var results = _parser.Parse("-f:bondage \"big sister\" ~l:jp artist:akino*");
            Assert.Equal(4, results.Count);

            Assert.Equal("bondage", results[0].Term);
            Assert.Equal("female", results[0].Namespace);
            Assert.True(results[0].IsExcluded);

            Assert.Equal("big sister", results[1].Term);
            Assert.True(results[1].IsExact);

            Assert.Equal("jp", results[2].Term);
            Assert.Equal("language", results[2].Namespace);
            Assert.True(results[2].IsOr);

            Assert.Equal("akino", results[3].Term);
            Assert.Equal("artist", results[3].Namespace);
            Assert.True(results[3].IsWildcard);
        }

        [Fact]
        public void Parse_CommaSeparator_IgnoredAsSpace()
        {
            var results = _parser.Parse("word1,word2, word3");
            Assert.Equal(3, results.Count);
            Assert.Equal("word1", results[0].Term);
            Assert.Equal("word2", results[1].Term);
            Assert.Equal("word3", results[2].Term);
        }
        [Fact]
        public void Parse_UndefinedNamespace_AreTreatedAsTerms()
        {
            var results = _parser.Parse("unknown:term");
            // Should be one token "unknown:term" or parsed as term?
            // Current implementation: if namespace not found, treats whole string as term
            Assert.Single(results);
            Assert.Equal("unknown:term", results[0].Term);
            Assert.Null(results[0].Namespace);
        }

        [Fact]
        public void Parse_UnquotedNamespaceValue_IsExactFalse()
        {
            var results = _parser.Parse("artist:rama");
            Assert.Single(results);
            Assert.Equal("artist", results[0].Namespace);
            Assert.Equal("rama", results[0].Term);
            Assert.False(results[0].IsExact);
        }

        [Fact]
        public void Parse_QuotedNamespaceValue_IsExactTrue()
        {
            var results = _parser.Parse("artist:\"rama\"");
            Assert.Single(results);
            Assert.Equal("artist", results[0].Namespace);
            Assert.Equal("rama", results[0].Term);
            Assert.True(results[0].IsExact);
        }

        [Fact]
        public void Parse_AuthorNamespace_ParsesCorrectly()
        {
            var results = _parser.Parse("author:\"John Smith\"");
            Assert.Single(results);
            Assert.Equal("author", results[0].Namespace);
            Assert.Equal("John Smith", results[0].Term);
            Assert.True(results[0].IsExact);
        }

        [Fact]
        public void Parse_EventNamespace_ParsesCorrectly()
        {
            var results = _parser.Parse("event:Comiket");
            Assert.Single(results);
            Assert.Equal("event", results[0].Namespace);
            Assert.Equal("Comiket", results[0].Term);
            Assert.False(results[0].IsExact);
        }

        [Fact]
        public void Parse_EventAlias_ParsesCorrectly()
        {
            var results = _parser.Parse("e:C100");
            Assert.Single(results);
            Assert.Equal("event", results[0].Namespace);
            Assert.Equal("C100", results[0].Term);
        }

        [Fact]
        public void Parse_NamespaceWithQuotedValue_ParsesCorrectly()
        {
            var results = _parser.Parse("tag:\"big sister\" male:\"male\" title:\"quoted title\"");
            Assert.Equal(3, results.Count);

            Assert.Equal("tag", results[0].Namespace);
            Assert.Equal("big sister", results[0].Term);
            Assert.True(results[0].IsExact);

            Assert.Equal("male", results[1].Namespace);
            Assert.Equal("male", results[1].Term);
            Assert.True(results[1].IsExact);

            Assert.Equal("title", results[2].Namespace);
            Assert.Equal("quoted title", results[2].Term);
            Assert.True(results[2].IsExact);
        }
        [Fact]
        public void Parse_UnclosedQuotedNamespaceValue_DoesNotMarkExactAndDoesNotSwallowFollowingToken()
        {
            var results = _parser.Parse("tag:\"unclosed value artist:rama");
            Assert.Equal(3, results.Count);

            Assert.Equal("tag", results[0].Namespace);
            Assert.Equal("unclosed", results[0].Term);
            Assert.False(results[0].IsExact);

            Assert.Equal("value", results[1].Term);
            Assert.Null(results[1].Namespace);

            Assert.Equal("artist", results[2].Namespace);
            Assert.Equal("rama", results[2].Term);
            Assert.False(results[2].IsExact);
        }

        [Fact]
        public void Parse_ClosedQuotedNamespaceValue_RemainsExactAndGrouped()
        {
            var results = _parser.Parse("tag:\"closed value\" artist:rama");
            Assert.Equal(2, results.Count);

            Assert.Equal("tag", results[0].Namespace);
            Assert.Equal("closed value", results[0].Term);
            Assert.True(results[0].IsExact);

            Assert.Equal("artist", results[1].Namespace);
            Assert.Equal("rama", results[1].Term);
        }
    }
}

