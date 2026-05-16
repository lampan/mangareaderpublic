using System.Collections.Concurrent;
using MangaReaderAPI.Services.Interfaces;

namespace MangaReaderAPI.Services;

/// <summary>
/// Singleton that tracks active bulk-fetch sessions for all metadata providers.
/// Each provider gets its own slot keyed by ProviderName.
/// Thread safety is enforced via Interlocked operations and volatile fields.
/// </summary>
public sealed class MetadataSessionService : IMetadataSessionService
{
    private const int MaxLogEntries = 50;

    // Per-provider state; created lazily on first access.
    private readonly ConcurrentDictionary<string, ProviderState> _states = new(StringComparer.OrdinalIgnoreCase);

    private ProviderState GetState(string providerName) =>
        _states.GetOrAdd(providerName, _ => new ProviderState());

    public string StartSession(string providerName, int total)
    {
        var state = GetState(providerName);
        var sessionId = Guid.NewGuid().ToString("N");
        var counters = new SessionCounters(providerName, sessionId, total, DateTimeOffset.UtcNow);
        Interlocked.Exchange(ref state.Active, counters);
        return sessionId;
    }

    public void EnsureSession(string providerName, string sessionId, int total)
    {
        var state = GetState(providerName);
        var c = state.Active;
        if (c?.SessionId == sessionId) return;
        if (c is not null) return;
        if (sessionId == state.LastCancelledSessionId) return;

        var recovered = new SessionCounters(providerName, sessionId, total, DateTimeOffset.UtcNow);
        Interlocked.CompareExchange(ref state.Active, recovered, null);
    }

    public void AdjustTotal(string providerName, string sessionId, int delta)
    {
        var c = GetState(providerName).Active;
        if (c?.SessionId != sessionId) return;

        var newTotal = Interlocked.Add(ref c.Total, delta);
        if (newTotal <= 0)
        {
            var state = GetState(providerName);
            Interlocked.CompareExchange(ref state.Active, null, c);
        }
    }

    public MetadataSessionState? GetActiveSession(string providerName)
    {
        var c = GetState(providerName).Active;
        return c is null ? null : BuildState(c);
    }

    public MetadataSessionState RecordResult(string providerName, string sessionId, int mangaId,
        string mangaTitle, MetadataItemOutcome outcome, string? details)
    {
        var state = GetState(providerName);
        var c = state.Active;
        if (c is null || c.SessionId != sessionId)
            return new MetadataSessionState(providerName, sessionId, 0, 0, 0, 0, 0, 0, 0, false, DateTimeOffset.UtcNow, []);

        Interlocked.Increment(ref c.Processed);
        switch (outcome)
        {
            case MetadataItemOutcome.Matched:   Interlocked.Increment(ref c.Matched); break;
            case MetadataItemOutcome.NoMatch:   Interlocked.Increment(ref c.NoMatch); break;
            case MetadataItemOutcome.Failed:    Interlocked.Increment(ref c.Failed); break;
            case MetadataItemOutcome.Cancelled: Interlocked.Increment(ref c.CancelledItems); break;
            case MetadataItemOutcome.RateLimited: Interlocked.Increment(ref c.RateLimited); break;
            case MetadataItemOutcome.AuthFailed:  Interlocked.Increment(ref c.Failed); break;
        }

        var entry = new MetadataLogEntry(mangaId, mangaTitle, outcome, details, DateTimeOffset.UtcNow);
        c.Log.Enqueue(entry);
        while (c.Log.Count > MaxLogEntries)
            c.Log.TryDequeue(out _);

        var snapshot = BuildState(c);

        if (snapshot.IsComplete)
            Interlocked.CompareExchange(ref state.Active, null, c);

        return snapshot;
    }

    public void CancelSession(string providerName, string sessionId)
    {
        var state = GetState(providerName);
        var c = state.Active;
        if (c?.SessionId != sessionId) return;
        state.LastCancelledSessionId = sessionId;
        Interlocked.Exchange(ref c.CancelRequested, 1);
        Interlocked.CompareExchange(ref state.Active, null, c);
    }

    public bool IsCancelled(string providerName, string sessionId)
    {
        var state = GetState(providerName);
        if (sessionId == state.LastCancelledSessionId) return true;
        var c = state.Active;
        return c?.SessionId == sessionId && Volatile.Read(ref c.CancelRequested) == 1;
    }

    private static MetadataSessionState BuildState(SessionCounters c) =>
        new(c.ProviderName,
            c.SessionId,
            c.Total,
            Volatile.Read(ref c.Processed),
            Volatile.Read(ref c.Matched),
            Volatile.Read(ref c.NoMatch),
            Volatile.Read(ref c.Failed),
            Volatile.Read(ref c.CancelledItems),
            Volatile.Read(ref c.RateLimited),
            Volatile.Read(ref c.CancelRequested) == 1,
            c.StartedAt,
            c.Log.Reverse().ToList());

    // One instance per provider name.
    private sealed class ProviderState
    {
        public SessionCounters? Active;
        public volatile string? LastCancelledSessionId;
    }

    private sealed class SessionCounters(string providerName, string sessionId, int total, DateTimeOffset startedAt)
    {
        public readonly string ProviderName = providerName;
        public readonly string SessionId = sessionId;
        public int Total = total;
        public readonly DateTimeOffset StartedAt = startedAt;
        public readonly ConcurrentQueue<MetadataLogEntry> Log = new();

        public int Processed;
        public int Matched;
        public int NoMatch;
        public int Failed;
        public int CancelledItems;
        public int RateLimited;
        public int CancelRequested;
    }
}
