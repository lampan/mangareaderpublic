namespace MangaReaderAPI.Services.Interfaces;

/// <summary>
/// Represents a single candidate result from a metadata provider search.
/// Score is 0-1 (1 = perfect match). Providers return all candidates sorted
/// by score desc so callers can pick the best or present a list.
/// </summary>
public record MetadataSearchResult(
    string MatchedTitle,
    double Score,
    string? SourceId,
    string? SourceUrl,
    string? CoverImageUrl,
    string? Description,
    string? Language,
    string? Publisher,
    DateTime? PublishedOn,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Artists,
    IReadOnlyList<string> Parodies,
    IReadOnlyList<string> Characters,
    IReadOnlyList<string> Circles);

/// <summary>
/// Pluggable metadata source. Each provider implements search and returns
/// scored candidates. The bulk consumer base picks the best; the manual
/// search UI presents all of them.
/// Adding a new source requires only this interface + one thin consumer.
/// </summary>
public interface IMetadataProvider
{
    string ProviderName { get; }
    string EnabledConfigKey { get; }
    string DelayMsConfigKey { get; }
    string MinimumMatchScoreConfigKey { get; }

    /// <summary>
    /// Returns all scored results sorted by score desc.
    /// Does NOT filter by MinimumMatchScore — that is the caller's responsibility.
    /// </summary>
    Task<IReadOnlyList<MetadataSearchResult>> SearchAsync(string searchTerm, CancellationToken ct = default);
}
