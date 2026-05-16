namespace MangaReaderAPI.Models
{
    public class MangaDirectoryWatcherOptions
    {
        public const string SectionName = "MangaDirectoryWatcher";

        /// <summary>
        /// List of directories to watch for manga files
        /// </summary>
        public List<string> Directories { get; set; } = new List<string>();

        /// <summary>
        /// Interval in minutes between directory scans
        /// </summary>
        public int ScanIntervalMinutes { get; set; } = 60;

        /// <summary>
        /// Whether to scan directories on startup
        /// </summary>
        public bool ScanOnStartup { get; set; } = true;

        /// <summary>
        /// List of supported file extensions for manga files
        /// </summary>
        public List<string> SupportedExtensions { get; set; } = new List<string>
        {
            ".zip",
            ".cbz",
            ".rar",
            ".cbr"
        };

        /// <summary>
        /// Whether the service is running in test mode
        /// In test mode, the service will not automatically scan directories
        /// but will still allow manual scanning through API calls
        /// </summary>
        public bool TestMode { get; set; }
    }
}