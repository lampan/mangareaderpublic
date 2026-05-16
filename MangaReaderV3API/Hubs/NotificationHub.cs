using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace MangaReaderAPI.Hubs;

/// <summary>
/// Hub for sending real-time notifications to connected clients.
/// Used for backup operations and maintenance tasks.
/// </summary>
[Authorize]
public class NotificationHub : Hub
{
    /// <summary>
    /// Sends a progress update to all connected clients.
    /// Can be used by clients to broadcast if needed, but primarily used by server services.
    /// </summary>
    public async Task SendProgress(string processId, int percent, string message)
    {
        await Clients.All.SendAsync("BackupProgress", percent, message);
    }

    /// <summary>
    /// Sends a maintenance progress update to all connected clients.
    /// </summary>
    /// <param name="jobType">Type of maintenance job (e.g., RunHealthCheck, CleanOrphanedManga)</param>
    /// <param name="percent">Progress percentage (0-100)</param>
    /// <param name="status">Current status (running, completed, failed)</param>
    /// <param name="message">Human-readable progress message</param>
    public async Task SendMaintenanceProgress(string jobType, int percent, string status, string message)
    {
        await Clients.All.SendAsync("MaintenanceProgress", new
        {
            JobType = jobType,
            Percent = percent,
            Status = status,
            Message = message
        });
    }

    /// <summary>
    /// Sends a maintenance job completion notification to all connected clients.
    /// </summary>
    /// <param name="jobType">Type of maintenance job</param>
    /// <param name="success">Whether the job completed successfully</param>
    /// <param name="result">The result object containing job-specific data</param>
    public async Task SendMaintenanceCompleted(string jobType, bool success, object? result = null)
    {
        await Clients.All.SendAsync("MaintenanceCompleted", new
        {
            JobType = jobType,
            Success = success,
            Result = result
        });
    }
}
