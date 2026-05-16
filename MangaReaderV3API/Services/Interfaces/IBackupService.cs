namespace MangaReaderAPI.Services.Interfaces
{
    /// <summary>
    /// Service for database backup and restore operations.
    /// </summary>
    public interface IBackupService
    {
        /// <summary>
        /// Creates a backup of the current database state to a JSON file.
        /// </summary>
        /// <returns>The file path of the created backup file.</returns>
        Task<string> CreateBackupAsync();

        /// <summary>
        /// Restores the database from a JSON backup file (current format).
        /// </summary>
        /// <param name="filePath">The path to the backup file.</param>
        /// <returns>Result containing success status and message.</returns>
        Task<BackupResult> RestoreBackupAsync(string filePath);

        /// <summary>
        /// Imports manga data from an old backup format, matching by filename.
        /// Old format has: arcid, filename, tags (comma-separated key:value pairs), title
        /// </summary>
        /// <param name="filePath">The path to the old backup file.</param>
        /// <returns>Result containing success status, count of imported items, and message.</returns>
        Task<BackupResult> ImportFromOldBackupAsync(string filePath);
    }

    public class BackupResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int ProcessedCount { get; set; }
        public int SkippedCount { get; set; }
        public int ErrorCount { get; set; }
        public List<string> Errors { get; set; } = [];
    }
}
