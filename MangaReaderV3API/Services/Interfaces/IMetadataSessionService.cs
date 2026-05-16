namespace MangaReaderAPI.Services.Interfaces;

public enum MetadataItemOutcome { Matched, NoMatch, Failed, Cancelled, RateLimited, AuthFailed }

public record MetadataLogEntry(
    int MangaId,
    string MangaTitle,
    MetadataItemOutcome Outcome,
    string? Details,
    DateTimeOffset Time);

public record MetadataSessionState(
    string ProviderName,
    string SessionId,
    int Total,
    int Processed,
    int Matched,
    int NoMatch,
    int Failed,
    int CancelledItems,
    int RateLimited,
    bool IsCancelled,
    DateTimeOffset StartedAt,
    IReadOnlyList<MetadataLogEntry> RecentLog)
{
    public bool IsComplete => Total > 0 && Processed >= Total;
    public int Remaining => Math.Max(0, Total - Processed);
}

/// <summary>
/// Singleton service tracking active bulk-fetch sessions for any metadata provider.
/// Sessions are keyed by provider name so multiple providers can run concurrently
/// without state collision.
/// All counter mutations use Interlocked for thread safety.
/// </summary>
public interface IMetadataSessionService
{
    string StartSession(string providerName, int total);

    /// <summary>
    /// Ensures a session with the given sessionId exists when there is no current active
    /// session for this provider. Used by consumers to recover session state after a
    /// server restart. If a different session is already active, this is a no-op.
    /// </summary>
    void EnsureSession(string providerName, string sessionId, int total);

    /// <summary>
    /// Adjusts the session total by delta (negative to reduce).
    /// Used after publish failures to prevent the session from becoming permanently stuck.
    /// </summary>
    void AdjustTotal(string providerName, string sessionId, int delta);

    MetadataSessionState? GetActiveSession(string providerName);

    MetadataSessionState RecordResult(string providerName, string sessionId, int mangaId,
        string mangaTitle, MetadataItemOutcome outcome, string? details);

    void CancelSession(string providerName, string sessionId);
    bool IsCancelled(string providerName, string sessionId);
}
