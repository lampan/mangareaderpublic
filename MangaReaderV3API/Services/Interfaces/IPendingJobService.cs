namespace MangaReaderAPI.Services.Interfaces;

/// <summary>
/// Service for tracking pending jobs to prevent duplicate queuing
/// </summary>
public interface IPendingJobService
{
    /// <summary>
    /// Attempts to add a job to the pending set. Returns true if added (job was not pending).
    /// Returns false if already pending (duplicate).
    /// </summary>
    Task<bool> TryAddPendingJobAsync(string jobType, string identifier, TimeSpan? ttl = null);

    /// <summary>
    /// Removes a job from the pending set (call after processing completes)
    /// </summary>
    Task RemovePendingJobAsync(string jobType, string identifier);

    /// <summary>
    /// Checks if a job is currently pending
    /// </summary>
    Task<bool> IsJobPendingAsync(string jobType, string identifier);

    /// <summary>
    /// Marks a pending job as 'Running'. Returns false if job not found.
    /// </summary>
    Task<bool> StartJobAsync(string jobType, string identifier);

    /// <summary>
    /// Adds multiple jobs to the pending set in a single transaction.
    /// </summary>
    Task BulkAddPendingJobsAsync(string jobType, IEnumerable<string> identifiers);

    /// <summary>
    /// Marks a running job as 'Stale' with a failure reason.
    /// </summary>
    Task FailJobAsync(string jobType, string identifier, string reason);

    /// <summary>
    /// Marks jobs as stale if they've been running longer than the specified timeout.
    /// Returns the number of jobs marked as stale.
    /// </summary>
    Task<int> MarkStaleJobsAsync(TimeSpan timeout);
}