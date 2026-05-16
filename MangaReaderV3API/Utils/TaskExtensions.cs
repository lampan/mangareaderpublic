namespace MangaReaderAPI.Utils;

/// <summary>
/// Extension methods for Task to handle fire-and-forget operations with proper error handling.
/// </summary>
public static class TaskExtensions
{
    /// <summary>
    /// Executes a task in fire-and-forget mode with error logging.
    /// Use this instead of discarding tasks with _ to ensure errors are captured.
    /// </summary>
    /// <param name="task">The task to execute.</param>
    /// <param name="logger">Optional logger for error reporting.</param>
    /// <param name="context">Optional context string for identifying the operation in logs.</param>
    public static async void FireAndForget(this Task task, ILogger? logger = null, string? context = null)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Fire-and-forget task failed: {Context}", context ?? "Unknown operation");
        }
    }

    /// <summary>
    /// Executes a task in fire-and-forget mode with a custom error handler.
    /// </summary>
    /// <param name="task">The task to execute.</param>
    /// <param name="onError">Action to execute when an error occurs.</param>
    public static async void FireAndForget(this Task task, Action<Exception> onError)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            onError?.Invoke(ex);
        }
    }
}
