namespace MangaReaderAPI.Data.Interfaces
{
    /// <summary>
    /// Interface for database initialization operations
    /// </summary>
    public interface IDatabaseInitializer
    {
        /// <summary>
        /// Initializes the database by ensuring it exists and applying any pending migrations
        /// </summary>
        Task InitializeDatabaseAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Migrates the database to the latest version
        /// </summary>
        Task MigrateDatabaseAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Seeds the database with initial data
        /// </summary>
        Task SeedDatabaseAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Checks if the database needs migration
        /// </summary>
        Task<bool> NeedsMigrationAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets a list of pending migrations
        /// </summary>
        Task<IEnumerable<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Checks if the application can connect to the database
        /// </summary>
        Task<bool> CanConnectAsync(CancellationToken cancellationToken = default);
    }
}