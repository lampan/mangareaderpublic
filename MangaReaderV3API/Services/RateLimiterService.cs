using System.Collections.Concurrent;
using MangaReaderAPI.Services.Interfaces;

namespace MangaReaderAPI.Services
{
    public class RateLimiterService : IRateLimiterService
    {
        private readonly ConcurrentDictionary<string, RateLimitTracker> _trackers = new();
        private const int MaxTrackers = 100;

        public async Task WaitForRateLimitAsync(string resourceKey, TimeSpan interval, CancellationToken cancellationToken = default)
        {
            EvictStaleTrackers();

            var tracker = _trackers.GetOrAdd(resourceKey, _ => new RateLimitTracker());

            // Ensure only one request processes the timing logic at a time for this specific resource
            await tracker.Semaphore.WaitAsync(cancellationToken);
            try
            {
                var now = DateTimeOffset.UtcNow;
                var timeSinceLastRequest = now - tracker.LastRequestTime;

                if (timeSinceLastRequest < interval)
                {
                    var delay = interval - timeSinceLastRequest;
                    // Add a small buffer (100ms) to be safe against slight clock differences or execution speed
                    delay = delay.Add(TimeSpan.FromMilliseconds(100));

                    if (delay > TimeSpan.Zero)
                    {
                        await Task.Delay(delay, cancellationToken);
                    }
                }

                // Update the last request time to effectively "now" (after the delay)
                tracker.LastRequestTime = DateTimeOffset.UtcNow;
            }
            finally
            {
                tracker.Semaphore.Release();
            }
        }

        // How many consecutive successes are required to decrement ConsecutiveRateLimits by 1.
        // 3 means: if we escalated to 240s (3 rate limits), we need 9 clean successes to
        // fully reset — enough to be confident the API is happy before we speed up.
        private const int SuccessesPerDecrement = 3;

        public async Task RecordRateLimitAsync(string resourceKey, TimeSpan baseBackoff)
        {
            var tracker = _trackers.GetOrAdd(resourceKey, _ => new RateLimitTracker());
            await tracker.Semaphore.WaitAsync();
            try
            {
                tracker.ConsecutiveRateLimits++;
                tracker.ConsecutiveSuccesses = 0; // reset progress toward next decrement

                // Exponential backoff: base * 2^(n-1), capped at 30 minutes.
                var multiplier = Math.Pow(2, tracker.ConsecutiveRateLimits - 1);
                var backoff = TimeSpan.FromSeconds(Math.Min(baseBackoff.TotalSeconds * multiplier, 1800));

                // Push LastRequestTime into the future so the next WaitForRateLimitAsync
                // waits the full backoff before making another request.
                tracker.LastRequestTime = DateTimeOffset.UtcNow.Add(backoff);
            }
            finally
            {
                tracker.Semaphore.Release();
            }
        }

        public async Task RecordSuccessAsync(string resourceKey)
        {
            if (!_trackers.TryGetValue(resourceKey, out var tracker)) return;
            await tracker.Semaphore.WaitAsync();
            try
            {
                if (tracker.ConsecutiveRateLimits == 0) return;

                // Require SuccessesPerDecrement consecutive successes before stepping down
                // one level. One success after a rate-limit storm is not a reliable signal.
                tracker.ConsecutiveSuccesses++;
                if (tracker.ConsecutiveSuccesses >= SuccessesPerDecrement)
                {
                    tracker.ConsecutiveRateLimits--;
                    tracker.ConsecutiveSuccesses = 0;
                }
            }
            finally
            {
                tracker.Semaphore.Release();
            }
        }

        private void EvictStaleTrackers()
        {
            if (_trackers.Count <= MaxTrackers) return;

            var cutoff = DateTimeOffset.UtcNow.AddHours(-1);
            foreach (var kvp in _trackers)
            {
                if (kvp.Value.LastRequestTime < cutoff)
                {
                    // Remove from dictionary but do NOT dispose the semaphore —
                    // another thread may still be waiting on or holding it.
                    // SemaphoreSlim is cheap; let GC finalize it once all references are gone.
                    _trackers.TryRemove(kvp.Key, out _);
                }
            }
        }

        private sealed class RateLimitTracker
        {
            public SemaphoreSlim Semaphore { get; } = new(1, 1);
            public DateTimeOffset LastRequestTime { get; set; } = DateTimeOffset.MinValue;
            public int ConsecutiveRateLimits { get; set; }
            public int ConsecutiveSuccesses { get; set; }
        }
    }
}
