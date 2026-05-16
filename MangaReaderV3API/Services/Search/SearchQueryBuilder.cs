using MangaReaderAPI.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MangaReaderAPI.Services.Search;

/// <summary>
/// Interface for building EF Core queries from search tokens
/// </summary>
public interface ISearchQueryBuilder
{
    /// <summary>
    /// Builds a filtered query from search tokens
    /// </summary>
    IQueryable<Manga> BuildQuery(IQueryable<Manga> baseQuery, List<SearchToken> tokens);
}

/// <summary>
/// Builds EF Core IQueryable from parsed search tokens
/// </summary>
public class SearchQueryBuilder : ISearchQueryBuilder
{
    public IQueryable<Manga> BuildQuery(IQueryable<Manga> baseQuery, List<SearchToken> tokens)
    {
        if (tokens.Count == 0)
            return baseQuery;

        var query = baseQuery;

        // Separate OR tokens from AND tokens
        var orTokens = tokens.Where(t => t.IsOr).ToList();
        var andTokens = tokens.Where(t => !t.IsOr).ToList();

        // Apply AND tokens (each one narrows the results)
        foreach (var token in andTokens)
        {
            query = ApplyToken(query, token);
        }

        // Apply OR tokens (any of them can match)
        if (orTokens.Count > 0)
        {
            query = ApplyOrTokens(query, orTokens);
        }

        return query;
    }

    private static IQueryable<Manga> ApplyToken(IQueryable<Manga> query, SearchToken token)
    {
        if (token.IsExcluded)
        {
            return ApplyExclusionToken(query, token);
        }

        return ApplyInclusionToken(query, token);
    }

    private static IQueryable<Manga> ApplyInclusionToken(IQueryable<Manga> query, SearchToken token)
    {
        var term = token.Term;

        return token.Namespace switch
        {
            "artist" => ApplyArtistFilter(query, term, token.IsExact, token.IsWildcard),
            "author" => ApplyAuthorFilter(query, term, token.IsExact, token.IsWildcard),
            "group" => ApplyGroupFilter(query, term, token.IsExact, token.IsWildcard),
            "parody" => ApplyParodyFilter(query, term, token.IsExact, token.IsWildcard),
            "language" => ApplyLanguageFilter(query, term, token.IsExact),
            "character" => ApplyCharacterFilter(query, term, token.IsExact, token.IsWildcard),
            "female" => ApplyPrefixedTagFilter(query, "female", term, token.IsExact, token.IsWildcard),
            "male" => ApplyPrefixedTagFilter(query, "male", term, token.IsExact, token.IsWildcard),
            "other" => ApplyPrefixedTagFilter(query, "other", term, token.IsExact, token.IsWildcard),
            "mixed" => ApplyPrefixedTagFilter(query, "mixed", term, token.IsExact, token.IsWildcard),
            "magazine" => ApplyMagazineFilter(query, term, token.IsExact, token.IsWildcard),
            "event" => ApplyEventFilter(query, term, token.IsExact, token.IsWildcard),
            "tag" => ApplyAnyTagFilter(query, term, token.IsExact, token.IsWildcard),
            "category" => ApplyCategoryFilter(query, term, token.IsExact, token.IsWildcard),
            "title" => ApplyTitleFilter(query, term, token.IsExact, token.IsWildcard),
            _ => ApplyDefaultFilter(query, term, token.IsExact, token.IsWildcard) // No namespace = search title + tags
        };
    }

    private static IQueryable<Manga> ApplyExclusionToken(IQueryable<Manga> query, SearchToken token)
    {
        var term = token.Term;
        var pattern = GetLikePattern(term, token.IsExact, token.IsWildcard);

        return token.Namespace switch
        {
            "artist" => query.Where(m => !m.MangaArtists.Any(a => a.Artist != null && a.Artist.Name != null &&
                EF.Functions.ILike(a.Artist.Name, pattern))),
            "author" => query.Where(m => !m.MangaAuthors.Any(a => a.Author != null && a.Author.Name != null &&
                EF.Functions.ILike(a.Author.Name, pattern))),
            "group" => query.Where(m => !m.MangaGroups.Any(g => g.Group != null && g.Group.Name != null &&
                EF.Functions.ILike(g.Group.Name, pattern))),
            "parody" => query.Where(m =>
                !m.MangaSeries.Any(s => s.Series != null && s.Series.Name != null &&
                    EF.Functions.ILike(s.Series.Name, pattern)) &&
                (m.Parodies == null || !m.Parodies.Any(p => EF.Functions.ILike(p, pattern)))),
            "language" => query.Where(m => m.Language == null || !EF.Functions.ILike(m.Language, pattern)),
            "character" => query.Where(m => m.Characters == null || !m.Characters.Any(c => EF.Functions.ILike(c, pattern))),
            "female" => query.Where(m => !m.MangaTags.Any(t => t.Tag != null && t.Tag.Prefix == "female" &&
                t.Tag.TagName != null && EF.Functions.ILike(t.Tag.TagName, pattern))),
            "male" => query.Where(m => !m.MangaTags.Any(t => t.Tag != null && t.Tag.Prefix == "male" &&
                t.Tag.TagName != null && EF.Functions.ILike(t.Tag.TagName, pattern))),
            "other" => query.Where(m => !m.MangaTags.Any(t => t.Tag != null && t.Tag.Prefix == "other" &&
                t.Tag.TagName != null && EF.Functions.ILike(t.Tag.TagName, pattern))),
            "mixed" => query.Where(m => !m.MangaTags.Any(t => t.Tag != null && t.Tag.Prefix == "mixed" &&
                t.Tag.TagName != null && EF.Functions.ILike(t.Tag.TagName, pattern))),
            "magazine" => query.Where(m => !m.MangaMagazines.Any(mag => mag.Magazine != null && mag.Magazine.Name != null &&
                EF.Functions.ILike(mag.Magazine.Name, pattern))),
            "event" => query.Where(m => !m.MangaEvents.Any(e => e.Event != null && e.Event.Name != null &&
                EF.Functions.ILike(e.Event.Name, pattern))),
            "tag" => query.Where(m => !m.MangaTags.Any(t => t.Tag != null && t.Tag.TagName != null &&
                EF.Functions.ILike(t.Tag.TagName, pattern))),
            "category" => query.Where(m => m.Category == null || m.Category.CategoryName == null ||
                !EF.Functions.ILike(m.Category.CategoryName, pattern)),
            "title" => query.Where(m => m.Title == null || !EF.Functions.ILike(m.Title, pattern)),
            _ => query.Where(m =>
                (m.Title == null || !EF.Functions.ILike(m.Title, pattern)) &&
                !m.MangaTags.Any(t => t.Tag != null && t.Tag.TagName != null && EF.Functions.ILike(t.Tag.TagName, pattern)))
        };
    }

    private static IQueryable<Manga> ApplyOrTokens(IQueryable<Manga> query, List<SearchToken> orTokens)
    {
        if (orTokens.Count == 0)
            return query;

        // Build OR semantics as a UNION of per-token SQL queries.
        // Start from first token to avoid provider-specific behavior with empty seed queries.
        var union = ApplyInclusionToken(query, orTokens[0]);
        for (int i = 1; i < orTokens.Count; i++)
        {
            union = union.Union(ApplyInclusionToken(query, orTokens[i]));
        }

        return union;
    }

    #region Filter Methods

    private static IQueryable<Manga> ApplyArtistFilter(IQueryable<Manga> query, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        return query.Where(m => m.MangaArtists.Any(a =>
            a.Artist != null && a.Artist.Name != null && EF.Functions.ILike(a.Artist.Name, pattern)));
    }

    private static IQueryable<Manga> ApplyAuthorFilter(IQueryable<Manga> query, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        return query.Where(m => m.MangaAuthors.Any(a =>
            a.Author != null && a.Author.Name != null && EF.Functions.ILike(a.Author.Name, pattern)));
    }

    private static IQueryable<Manga> ApplyGroupFilter(IQueryable<Manga> query, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        return query.Where(m => m.MangaGroups.Any(g =>
            g.Group != null && g.Group.Name != null && EF.Functions.ILike(g.Group.Name, pattern)));
    }

    private static IQueryable<Manga> ApplyParodyFilter(IQueryable<Manga> query, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        // Check both MangaSeries and Parodies field
        return query.Where(m =>
            m.MangaSeries.Any(s => s.Series != null && s.Series.Name != null && EF.Functions.ILike(s.Series.Name, pattern)) ||
            (m.Parodies != null && m.Parodies.Any(p => EF.Functions.ILike(p, pattern))));
    }

    private static IQueryable<Manga> ApplyLanguageFilter(IQueryable<Manga> query, string term, bool isExact)
    {
        if (isExact)
        {
            return query.Where(m => m.Language != null && EF.Functions.ILike(m.Language, term));
        }
        return query.Where(m => m.Language != null && EF.Functions.ILike(m.Language, $"%{term}%"));
    }

    private static IQueryable<Manga> ApplyCharacterFilter(IQueryable<Manga> query, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        return query.Where(m => m.Characters != null && m.Characters.Any(c => EF.Functions.ILike(c, pattern)));
    }

    private static IQueryable<Manga> ApplyPrefixedTagFilter(IQueryable<Manga> query, string prefix, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        return query.Where(m => m.MangaTags.Any(t =>
            t.Tag != null &&
            t.Tag.Prefix == prefix &&
            t.Tag.TagName != null &&
            EF.Functions.ILike(t.Tag.TagName, pattern)));
    }

    private static IQueryable<Manga> ApplyMagazineFilter(IQueryable<Manga> query, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        return query.Where(m => m.MangaMagazines.Any(mag =>
            mag.Magazine != null && mag.Magazine.Name != null && EF.Functions.ILike(mag.Magazine.Name, pattern)));
    }

    private static IQueryable<Manga> ApplyEventFilter(IQueryable<Manga> query, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        return query.Where(m => m.MangaEvents.Any(e =>
            e.Event != null && e.Event.Name != null && EF.Functions.ILike(e.Event.Name, pattern)));
    }

    private static IQueryable<Manga> ApplyAnyTagFilter(IQueryable<Manga> query, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        return query.Where(m => m.MangaTags.Any(t =>
            t.Tag != null && t.Tag.TagName != null && EF.Functions.ILike(t.Tag.TagName, pattern)));
    }

    private static IQueryable<Manga> ApplyCategoryFilter(IQueryable<Manga> query, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        return query.Where(m => m.Category != null && m.Category.CategoryName != null && EF.Functions.ILike(m.Category.CategoryName, pattern));
    }

    private static IQueryable<Manga> ApplyTitleFilter(IQueryable<Manga> query, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        return query.Where(m => m.Title != null && EF.Functions.ILike(m.Title, pattern));
    }

    private static IQueryable<Manga> ApplyDefaultFilter(IQueryable<Manga> query, string term, bool isExact, bool isWildcard)
    {
        var pattern = GetLikePattern(term, isExact, isWildcard);
        // Search in title AND tags (any match)
        return query.Where(m =>
            (m.Title != null && EF.Functions.ILike(m.Title, pattern)) ||
            m.MangaTags.Any(t => t.Tag != null && t.Tag.TagName != null && EF.Functions.ILike(t.Tag.TagName, pattern)));
    }

    #endregion

    /// <summary>
    /// Generates the LIKE pattern based on exact/wildcard flags
    /// </summary>
    private static string GetLikePattern(string term, bool isExact, bool isWildcard)
    {
        // Escape SQL LIKE special characters in user input
        var escapedTerm = term.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");

        if (isExact)
        {
            // Exact match - no wildcards
            return escapedTerm;
        }
        if (isWildcard)
        {
            // Wildcard at end - prefix match
            return $"{escapedTerm}%";
        }
        // Default - contains match
        return $"%{escapedTerm}%";
    }
}
