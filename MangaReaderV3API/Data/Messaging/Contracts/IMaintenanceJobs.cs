namespace MangaReaderAPI.Data.Messaging.Contracts;

/// <summary>
/// Handles file deletion - checks if it's a move first via FileHash.
/// If the file was moved (same hash exists at different path), updates FilePath.
/// If truly deleted, removes from database.
/// </summary>
public interface IProcessFileDeletedJob
{
    string FilePath { get; }
    string? FileHash { get; }
}

/// <summary>
/// Comprehensive health check - detects all issue types across manga and categories.
/// </summary>
public interface IRunHealthCheckJob
{
    /// <summary>
    /// Specific directory to check. Null = check all directories.
    /// </summary>
    string? DirectoryPath { get; }

    /// <summary>
    /// If true, automatically queues repair jobs for fixable issues.
    /// </summary>
    bool AutoRepair { get; }
}

/// <summary>
/// Orphan cleanup - removes DB records where the source file doesn't exist.
/// </summary>
public interface ICleanOrphanedMangaJob
{
    /// <summary>
    /// If true, only counts orphans without deleting.
    /// </summary>
    bool DryRun { get; }

    /// <summary>
    /// Number of records to process per batch.
    /// </summary>
    int BatchSize { get; }
}

/// <summary>
/// Category maintenance - repairs timestamps, references, and optionally removes empty categories.
/// </summary>
public interface IRepairCategoriesJob
{
    /// <summary>
    /// Recalculate category timestamps from contained manga.
    /// </summary>
    bool UpdateTimestamps { get; }

    /// <summary>
    /// Fix categories with invalid ParentCategoryId references.
    /// </summary>
    bool FixBrokenReferences { get; }

    /// <summary>
    /// Remove categories with zero manga.
    /// </summary>
    bool RemoveEmpty { get; }
}

/// <summary>
/// Prunes orphan thumbnail files from disk that are no longer referenced by any manga row.
/// </summary>
public interface IPruneOrphanThumbnailsJob
{
}

/// <summary>
/// Bulk delete multiple manga records.
/// </summary>
public interface IBulkDeleteMangaJob
{
    List<int> MangaIds { get; }
    bool DeleteThumbnails { get; }
}

/// <summary>
/// Bulk delete multiple categories.
/// </summary>
public interface IBulkDeleteCategoriesJob
{
    List<int> CategoryIds { get; }

    /// <summary>
    /// If true, manga in deleted categories are moved to root (no category).
    /// If false, manga are also deleted.
    /// </summary>
    bool MoveMangaToRoot { get; }
}
