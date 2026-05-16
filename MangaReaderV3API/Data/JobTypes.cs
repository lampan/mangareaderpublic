namespace MangaReaderAPI.Data;

public static class JobTypes
{
    public const string ProcessMangaFile = "ProcessMangaFile";
    public const string ProcessMangaMetadata = "ProcessMangaMetadata";
    public const string ProcessMangaThumbnail = "ProcessMangaThumbnail";
    public const string ScanDirectory = "ScanDirectory";
    public const string ProcessMangaBatch = "ProcessMangaBatch";
    public const string MangaProcessed = "MangaProcessed";

    // Maintenance job types
    public const string ProcessFileDeleted = "ProcessFileDeleted";
    public const string RunHealthCheck = "RunHealthCheck";
    public const string CleanOrphanedManga = "CleanOrphanedManga";
    public const string RepairCategories = "RepairCategories";
    public const string RepairThumbnails = "RepairThumbnails";
    public const string PruneOrphanThumbnails = "PruneOrphanThumbnails";
    public const string BulkDeleteManga = "BulkDeleteManga";
    public const string BulkDeleteCategories = "BulkDeleteCategories";

    // Backup job types
    public const string CreateBackup = "CreateBackup";
    public const string RestoreBackup = "RestoreBackup";
    public const string ImportOldBackup = "ImportOldBackup";

    /// <summary>
    /// Human-readable labels for display in the UI.
    /// Keys are the stable job type constants, values are display labels.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [ProcessMangaFile] = "File Processing",
        [ProcessMangaMetadata] = "Metadata Extraction",
        [ProcessMangaThumbnail] = "Thumbnail Generation",
        [ScanDirectory] = "Directory Scan",
        [ProcessMangaBatch] = "Batch Processing",
        [MangaProcessed] = "Manga Processed",
        [ProcessFileDeleted] = "File Deleted",
        [RunHealthCheck] = "Health Check",
        [CleanOrphanedManga] = "Orphan Cleanup",
        [RepairCategories] = "Category Repair",
        [RepairThumbnails] = "Thumbnail Repair",
        [PruneOrphanThumbnails] = "Prune Orphan Thumbnails",
        [BulkDeleteManga] = "Bulk Delete Manga",
        [BulkDeleteCategories] = "Bulk Delete Categories",
        [CreateBackup] = "Create Backup",
        [RestoreBackup] = "Restore Backup",
        [ImportOldBackup] = "Import Old Backup",
    };
}
