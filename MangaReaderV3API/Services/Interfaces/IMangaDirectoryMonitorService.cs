namespace MangaReaderAPI.Services.Interfaces
{
    public interface IMangaDirectoryMonitorService
    {
        /// <summary>
        /// Starts monitoring the configured directories
        /// </summary>
        Task StartMonitoringAsync();

        /// <summary>
        /// Stops monitoring the configured directories
        /// </summary>
        Task StopMonitoringAsync();

        /// <summary>
        /// Manually triggers a scan of all monitored directories
        /// </summary>
        /// <returns>The number of manga files processed</returns>
        Task<int> ScanAllDirectoriesAsync();

        /// <summary>
        /// Gets the current monitoring status
        /// </summary>
        /// <returns>True if monitoring is active</returns>
        bool IsMonitoring();

        /// <summary>
        /// Gets the monitoring interval in minutes
        /// </summary>
        /// <returns>The interval in minutes</returns>
        int GetMonitoringInterval();

        /// <summary>
        /// Sets the monitoring interval in minutes
        /// </summary>
        /// <param name="minutes">The interval in minutes</param>
        void SetMonitoringInterval(int minutes);
    }
}