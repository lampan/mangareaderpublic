using System;
using System.Threading;
using System.Threading.Tasks;

namespace MangaReaderAPI.Services.Interfaces
{
    /// <summary>
    /// Service to handle rate limiting for external resources.
    /// </summary>
    public interface IRateLimiterService
    {
        /// <summary>
        /// Waits until a request can be made for the specified key based on the interval.
        /// Thread-safe and ensures strictly one request per interval across the application.
        /// </summary>
        /// <param name="resourceKey">Unique key for the resource (e.g., "AniList", "MangaDex")</param>
        /// <param name="interval">The minimum time to wait between requests</param>
        /// <param name="cancellationToken">Cancellation token</param>
        Task WaitForRateLimitAsync(string resourceKey, TimeSpan interval, CancellationToken cancellationToken = default);

        /// <summary>
        /// Records that a rate limit was hit. Applies exponential backoff — each consecutive
        /// 429 doubles the wait (base * 2^n, capped at 30 min). The next WaitForRateLimitAsync
        /// call will wait the full backoff before proceeding.
        /// </summary>
        Task RecordRateLimitAsync(string resourceKey, TimeSpan baseBackoff);

        /// <summary>
        /// Records a successful request, resetting the consecutive rate-limit counter so the
        /// next backoff starts fresh from the base duration.
        /// </summary>
        Task RecordSuccessAsync(string resourceKey);
    }
}
