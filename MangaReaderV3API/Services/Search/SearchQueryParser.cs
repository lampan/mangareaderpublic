namespace MangaReaderAPI.Services.Search;

/// <summary>
/// Represents a parsed search token with operator information
/// </summary>
public record SearchToken
{
    /// <summary>The search term (without operators)</summary>
    public required string Term { get; init; }

    /// <summary>Namespace like artist, female, language, etc.</summary>
    public string? Namespace { get; init; }

    /// <summary>True if term ends with $ (exact match)</summary>
    public bool IsExact { get; init; }

    /// <summary>True if term starts with - (exclusion)</summary>
    public bool IsExcluded { get; init; }

    /// <summary>True if term starts with ~ (OR operator)</summary>
    public bool IsOr { get; init; }

    /// <summary>True if term ends with * or % (wildcard)</summary>
    public bool IsWildcard { get; init; }
}

/// <summary>
/// Interface for parsing search query strings into tokens
/// </summary>
public interface ISearchQueryParser
{
    /// <summary>
    /// Parses a search query string into structured tokens
    /// </summary>
    List<SearchToken> Parse(string query);
}

/// <summary>
/// Parses advanced search query strings with operators, namespaces, and qualifiers
/// </summary>
/// <remarks>
/// Supported syntax:
/// - Quotation marks: "exact phrase" 
/// - Underscore: word1_word2 (treated as literal character, not a separator)
/// - Exclusion: -term (exclude from results)
/// - OR: ~term (match any OR terms)
/// - Namespace: artist:name, f:tag, language:en
/// - Exact: tag$ (exact match only)
/// - Wildcard: term* or term% (prefix match)
/// </remarks>
public class SearchQueryParser : ISearchQueryParser
{
    // Namespace aliases mapping
    private static readonly Dictionary<string, string> NamespaceAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        // Artist
        { "a", "artist" },
        { "artist", "artist" },

        // Group/Circle
        { "g", "group" },
        { "group", "group" },
        { "circle", "group" },

        // Parody/Series
        { "p", "parody" },
        { "parody", "parody" },
        { "series", "parody" },

        // Language
        { "l", "language" },
        { "lang", "language" },
        { "language", "language" },

        // Character
        { "c", "character" },
        { "char", "character" },
        { "character", "character" },

        // Female tags
        { "f", "female" },
        { "female", "female" },

        // Male tags
        { "m", "male" },
        { "male", "male" },

        // Other tags
        { "o", "other" },
        { "other", "other" },

        // Mixed
        { "x", "mixed" },
        { "mixed", "mixed" },

        // Magazine
        { "magazine", "magazine" },
        { "mag", "magazine" },

        // Author
        { "author", "author" },

        // Event
        { "e", "event" },
        { "event", "event" },

        // Qualifiers
        { "tag", "tag" },
        { "title", "title" },

        // Category
        { "category", "category" },
        { "cat", "category" },
    };

    public List<SearchToken> Parse(string query)
    {
        var tokens = new List<SearchToken>();

        if (string.IsNullOrWhiteSpace(query))
            return tokens;

        var rawTokens = Tokenize(query);

        foreach (var rawToken in rawTokens)
        {
            var token = ParseToken(rawToken);
            if (token != null)
            {
                tokens.Add(token);
            }
        }

        return tokens;
    }

    /// <summary>
    /// Splits the query into raw tokens, respecting quoted strings.
    /// Unclosed quotes are treated as literal characters so the parser
    /// does not absorb the rest of the query into a single token.
    /// </summary>
    private static List<string> Tokenize(string query)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < query.Length; i++)
        {
            char c = query[i];

            if (c == '"')
            {
                if (inQuotes)
                {
                    inQuotes = false;
                    current.Append(c);
                }
                else
                {
                    bool hasClosingQuote = query.IndexOf('"', i + 1) >= 0;
                    if (hasClosingQuote)
                    {
                        inQuotes = true;
                    }

                    current.Append(c);
                }
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                // Token separator
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }
            }
            else if (c == ',' && !inQuotes)
            {
                // Commas are ignored as separators (same as space)
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }

        // Add any remaining token
        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    /// <summary>
    /// Parses a single raw token into a SearchToken
    /// </summary>
    private static SearchToken? ParseToken(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
            return null;

        var token = rawToken.Trim();

        // Track operators
        bool isExcluded = false;
        bool isOr = false;
        bool isExact = false;
        bool isWildcard = false;
        string? ns = null;

        // Check for exclusion operator (-)
        if (token.StartsWith('-') && token.Length > 1)
        {
            isExcluded = true;
            token = token[1..];
        }
        // Check for OR operator (~)
        else if (token.StartsWith('~') && token.Length > 1)
        {
            isOr = true;
            token = token[1..];
        }

        // 1. Check if the ENTIRE token is properly quoted (e.g. "my phrase")
        // If so, treat as a single exact term without namespace parsing
        if (token.Length >= 2 && token.StartsWith('"') && token.EndsWith('"'))
        {
            token = token[1..^1];
            isExact = true;
        }
        else
        {
            // 2. Only check for namespace if NOT fully quoted
            var colonIndex = token.IndexOf(':');
            if (colonIndex > 0 && colonIndex < token.Length - 1)
            {
                var potentialNs = token[..colonIndex];
                if (NamespaceAliases.TryGetValue(potentialNs, out var normalizedNs))
                {
                    ns = normalizedNs;
                    token = token[(colonIndex + 1)..];
                }
            }

            // 3. After extracting namespace, check if the remaining VALUE is properly quoted (e.g. tag:"val")
            if (token.Length >= 2 && token.StartsWith('"') && token.EndsWith('"'))
            {
                token = token[1..^1];
                isExact = true;
            }
            else if (token.StartsWith('"'))
            {
                // Gracefully recover from unclosed quotes by stripping the leading quote
                token = token.TrimStart('"');
            }
        }

        // Check for exact match ($) at end
        if (token.EndsWith('$') && token.Length > 1)
        {
            isExact = true;
            token = token[..^1];
        }
        // Check for wildcard (* or %) at end
        else if ((token.EndsWith('*') || token.EndsWith('%')) && token.Length > 1)
        {
            isWildcard = true;
            token = token[..^1];
        }

        if (string.IsNullOrWhiteSpace(token))
            return null;

        return new SearchToken
        {
            Term = token,
            Namespace = ns,
            IsExact = isExact,
            IsExcluded = isExcluded,
            IsOr = isOr,
            IsWildcard = isWildcard
        };
    }
}
