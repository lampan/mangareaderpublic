using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Test.Helpers
{
    /// <summary>
    /// Helper class for database operations in tests
    /// </summary>
    public static partial class DatabaseHelper
    {
        private const string DefaultDumpFilePath = "full_database_with_relations1.sql";
        private static readonly ILogger _logger = CreateLogger();

        // Constants for dataset sizes
        public const int SmallDatasetSize = 5;
        public const int MediumDatasetSize = 20;
        public const int LargeDatasetSize = 50;
        public const int VeryLargeDatasetSize = 100;

        /// <summary>
        /// Restores a database dump to the specified container
        /// </summary>
        /// <param name="container">The PostgreSQL container</param>
        /// <param name="dumpFilePath">Optional path to the dump file</param>
        /// <param name="performanceMetrics">Optional performance metrics to track execution time</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public static async Task RestoreDatabaseDump(
            PostgreSqlContainer container,
            string? dumpFilePath = null,
            IPerformanceMetrics? performanceMetrics = null)
        {
            var stopwatch = new Stopwatch();
            stopwatch.Start();

            // Use the provided path or fall back to the default
            var dumpPath = dumpFilePath ?? DefaultDumpFilePath;

            // Try various paths to find the file
            var possiblePaths = new[]
            {
                dumpPath,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, dumpPath),
                Path.Combine(Directory.GetCurrentDirectory(), dumpPath),
                Path.GetFullPath(dumpPath)
            };

            string? fullPath = null;
            foreach (var path in possiblePaths)
            {
                if (File.Exists(path))
                {
                    fullPath = path;
                    break;
                }
            }

            if (fullPath == null)
            {
                throw new FileNotFoundException($"Database dump file not found. Tried paths: {string.Join(", ", possiblePaths)}");
            }

            LogRestoringDatabase(_logger, Path.GetFileName(fullPath) ?? string.Empty);

            try
            {
                // Read the SQL file content
                string sqlContent = await File.ReadAllTextAsync(fullPath);

                LogSqlRead(_logger);

                // Execute the SQL script directly
                var execResult = await container.ExecScriptAsync(sqlContent);

                if (execResult.ExitCode != 0)
                {
                    LogExecError(_logger, execResult.Stderr);
                    throw new InvalidOperationException($"Failed to restore database: {execResult.Stderr}");
                }

                stopwatch.Stop();
                LogRestoreSuccess(_logger, stopwatch.ElapsedMilliseconds);

                // Record performance metrics if provided
                performanceMetrics?.Stop("Database Restore");
            }
            catch (Exception ex)
            {
                LogRestoreError(_logger, ex.Message);
                throw;
            }
        }

        /// <summary>
        /// Sets up the database schema using EF Core migrations
        /// </summary>
        /// <param name="context">The database context</param>
        /// <param name="performanceMetrics">Optional performance metrics to track execution time</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public static async Task SetupDatabaseSchema(
            AppDbContext context,
            IPerformanceMetrics? performanceMetrics = null)
        {
            var stopwatch = new Stopwatch();
            stopwatch.Start();

            LogSettingUpSchema(_logger);

            try
            {
                // Ensure database exists
                await context.Database.EnsureCreatedAsync();

                // Apply any pending migrations
                await context.Database.MigrateAsync();

                stopwatch.Stop();
                LogSchemaSetupSuccess(_logger, stopwatch.ElapsedMilliseconds);

                // Record performance metrics if provided
                performanceMetrics?.Stop("Database Schema Setup");
            }
            catch (Exception ex)
            {
                LogSchemaSetupError(_logger, ex.Message);
                throw;
            }
        }

        /// <summary>
        /// Creates a complete database schema with test data
        /// </summary>
        /// <param name="context">The database context</param>
        /// <param name="dataGenerator">The data generator to use</param>
        /// <param name="datasetSize">Optional size of the dataset to generate (default: SMALL_DATASET_SIZE)</param>
        /// <param name="skipIfDataExists">Whether to skip seeding if data already exists (default: true)</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public static async Task CreateSchemaWithTestData(
            AppDbContext context,
            MangaTestDataGenerator dataGenerator,
            int? datasetSize = null,
            bool skipIfDataExists = true)
        {
            LogCreatingSchemaWithData(_logger);

            try
            {
                // Wait for the database to be fully ready before proceeding
                await PostgreSqlContainerHelper.WaitForDatabaseReadyAsync(
                    context.Database.GetConnectionString() ??
                        throw new InvalidOperationException("Connection string is null"),
                    maxRetries: 15,
                    retryDelayMs: 1000,
                    logger: _logger);

                // Ensure database is created first
                await context.Database.EnsureCreatedAsync();

                // Check if data already exists to avoid duplicate key violations
                if (skipIfDataExists && await context.Mangas.AnyAsync())
                {
                    LogSkipSeed(_logger);
                    return;
                }

                // Use the provided dataset size or default to SmallDatasetSize
                int size = datasetSize ?? SmallDatasetSize;

                // Create basic test data with unique test instance ID to avoid conflicts
                string testInstanceId = Guid.NewGuid().ToString().Substring(0, 8);

                // Calculate entity counts based on dataset size
                int tagCount = Math.Max(5, size / 4);
                int authorCount = Math.Max(3, size / 6);
                int artistCount = Math.Max(3, size / 6);
                int seriesCount = Math.Max(2, size / 10);
                int groupCount = Math.Max(2, size / 10);
                int eventCount = Math.Max(1, size / 20);
                int magazineCount = Math.Max(1, size / 15);

                LogGeneratingDataset(_logger, size, tagCount, authorCount, artistCount, seriesCount);

                // Create tags
                var tags = dataGenerator.GenerateTags(tagCount).Select(t => new Tag
                {
                    TagName = $"{t.TagName}_{testInstanceId}",
                    Description = t.Description,
                    Prefix = t.Prefix
                }).ToList();
                await context.Tags.AddRangeAsync(tags);

                // Create authors
                var authors = dataGenerator.GenerateAuthors(authorCount).Select(a => new Author
                {
                    Name = $"{a.Name}_{testInstanceId}",
                    Description = a.Description
                }).ToList();
                await context.Authors.AddRangeAsync(authors);

                // Create artists
                var artists = dataGenerator.GenerateArtists(artistCount).Select(a => new Artist
                {
                    Name = $"{a.Name}_{testInstanceId}",
                    Description = a.Description
                }).ToList();
                await context.Artists.AddRangeAsync(artists);

                // Create series
                var series = dataGenerator.GenerateSeries(seriesCount).Select(s => new Series
                {
                    Name = $"{s.Name}_{testInstanceId}"
                }).ToList();
                await context.Series.AddRangeAsync(series);

                // Create groups
                var groups = new List<Group>();
                for (int i = 0; i < groupCount; i++)
                {
                    var group = dataGenerator.GenerateGroup();
                    group.Name = $"{group.Name}_{testInstanceId}";
                    groups.Add(group);
                }
                await context.Groups.AddRangeAsync(groups);

                // Create events
                var events = new List<Event>();
                for (int i = 0; i < eventCount; i++)
                {
                    var evt = dataGenerator.GenerateEvent();
                    evt.Name = $"{evt.Name}_{testInstanceId}";
                    events.Add(evt);
                }
                await context.Events.AddRangeAsync(events);

                // Create magazines
                var magazines = new List<Magazine>();
                for (int i = 0; i < magazineCount; i++)
                {
                    var magazine = dataGenerator.GenerateMagazine();
                    magazine.Name = $"{magazine.Name}_{testInstanceId}";
                    magazines.Add(magazine);
                }
                await context.Magazines.AddRangeAsync(magazines);

                // Save entities first to get their IDs
                await context.SaveChangesAsync();

                // Create manga with relationships
                var manga = dataGenerator.GenerateMangas(size).Select((m, i) => new Manga
                {
                    Title = i == 0 ? $"Awesome Manga Collection_{testInstanceId}" : $"{m.Title}_{testInstanceId}_{i}",
                    FilePath = $"{m.FilePath}_{testInstanceId}_{i}",
                    FileHash = i == 2 ? $"hash-manga-3" : $"{m.FileHash}_{testInstanceId}_{i}",
                    Description = m.Description,
                    Language = m.Language,
                    DateAdded = m.DateAdded,
                    LastModified = m.LastModified,
                    FileSize = m.FileSize,
                    TotalPages = m.TotalPages,
                    ViewCount = m.ViewCount,
                    SearchCount = m.SearchCount,
                    Rating = m.Rating,
                    Status = m.Status,
                    Characters = m.Characters,
                    Locations = m.Locations,
                    Category = m.Category,
                    CategoryId = m.CategoryId,
                    DateRead = m.DateRead,
                    DateCompleted = m.DateCompleted,
                    DateUpdated = m.DateUpdated,
                    LastViewed = m.LastViewed,
                    LastSearched = m.LastSearched,
                    ExternalUrl = m.ExternalUrl,
                    CreatedAt = m.CreatedAt
                }).ToList();

                // Add manga to context and save to get IDs
                await context.Mangas.AddRangeAsync(manga);
                await context.SaveChangesAsync();

                // Assign random tags, authors, artists, and series to manga
                var random = new Random();
                foreach (var m in manga)
                {
                    // Add tags - ensure at least one tag
                    var mangaTagCount = Math.Max(1, Math.Min(tags.Count, random.Next(1, Math.Min(10, size / 10 + 1))));
                    var selectedTags = tags.OrderBy(x => random.Next()).Take(mangaTagCount).ToList();
                    foreach (var tag in selectedTags)
                    {
                        context.MangaTags.Add(new MangaTag { MangaId = m.MangaId, TagId = tag.TagId });
                    }

                    // Add authors - ensure at least one author
                    var mangaAuthorCount = Math.Max(1, Math.Min(authors.Count, random.Next(1, Math.Min(3, size / 20 + 1))));
                    var selectedAuthors = authors.OrderBy(x => random.Next()).Take(mangaAuthorCount).ToList();
                    foreach (var author in selectedAuthors)
                    {
                        context.MangaAuthors.Add(new MangaAuthor { MangaId = m.MangaId, AuthorId = author.AuthorId });
                    }

                    // Add artists - ensure at least one artist
                    var mangaArtistCount = Math.Max(1, Math.Min(artists.Count, random.Next(1, Math.Min(3, size / 20 + 1))));
                    var selectedArtists = artists.OrderBy(x => random.Next()).Take(mangaArtistCount).ToList();
                    foreach (var artist in selectedArtists)
                    {
                        context.MangaArtists.Add(new MangaArtist { MangaId = m.MangaId, ArtistId = artist.ArtistId });
                    }

                    // Add series - ensure at least one series
                    var mangaSeriesCount = Math.Max(1, Math.Min(series.Count, random.Next(1, Math.Min(2, size / 30 + 1))));
                    var selectedSeries = series.OrderBy(x => random.Next()).Take(mangaSeriesCount).ToList();
                    foreach (var s in selectedSeries)
                    {
                        context.MangaSeries.Add(new MangaSeries { MangaId = m.MangaId, SeriesId = s.SeriesId });
                    }

                    // Add groups - not all manga need to have a group
                    if (random.Next(0, 100) < 60) // 60% chance to have a group
                    {
                        var mangaGroupCount = Math.Min(groups.Count, Math.Max(1, random.Next(1, Math.Min(2, size / 30 + 1))));
                        var selectedGroups = groups.OrderBy(_ => random.Next()).Take(mangaGroupCount).ToList();
                        foreach (var g in selectedGroups)
                        {
                            context.MangaGroups.Add(new MangaGroup { MangaId = m.MangaId, GroupId = g.Id });
                        }
                    }

                    // Add events - not all manga need to have an event
                    if (random.Next(0, 100) < 40) // 40% chance to have an event
                    {
                        var mangaEventCount = Math.Min(events.Count, Math.Max(1, random.Next(1, Math.Min(1, size / 50 + 1))));
                        var selectedEvents = events.OrderBy(_ => random.Next()).Take(mangaEventCount).ToList();
                        foreach (var e in selectedEvents)
                        {
                            context.MangaEvents.Add(new MangaEvent { MangaId = m.MangaId, EventId = e.EventId });
                        }
                    }

                    // Add magazines - not all manga need to have a magazine
                    if (random.Next(0, 100) < 30) // 30% chance to have a magazine
                    {
                        var mangaMagazineCount = Math.Min(magazines.Count, Math.Max(1, random.Next(1, Math.Min(1, size / 50 + 1))));
                        var selectedMagazines = magazines.OrderBy(_ => random.Next()).Take(mangaMagazineCount).ToList();
                        foreach (var mag in selectedMagazines)
                        {
                            context.MangaMagazines.Add(new MangaMagazine { MangaId = m.MangaId, MagazineId = mag.MagazineId });
                        }
                    }
                }

                // Save all relationship changes
                await context.SaveChangesAsync();

                LogSeedSuccess(_logger, size);
            }
            catch (Exception ex)
            {
                LogSeedError(_logger, ex.Message);
                throw;
            }
        }

        /// <summary>
        /// Creates a database schema with a large dataset for performance testing
        /// </summary>
        /// <param name="context">The database context</param>
        /// <param name="dataGenerator">The data generator to use</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public static async Task CreateSchemaWithLargeTestData(
            AppDbContext context,
            MangaTestDataGenerator dataGenerator)
        {
            await CreateSchemaWithTestData(context, dataGenerator, LargeDatasetSize);
        }

        /// <summary>
        /// Creates a database schema with a very large dataset for stress testing
        /// </summary>
        /// <param name="context">The database context</param>
        /// <param name="dataGenerator">The data generator to use</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public static async Task CreateSchemaWithVeryLargeTestData(
            AppDbContext context,
            MangaTestDataGenerator dataGenerator)
        {
            await CreateSchemaWithTestData(context, dataGenerator, VeryLargeDatasetSize);
        }

        /// <summary>
        /// Clears all data from the database but keeps the schema
        /// </summary>
        /// <param name="context">The database context</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public static async Task ClearAllData(AppDbContext context)
        {
            LogClearingData(_logger);

            int retryCount = 0;
            const int maxRetries = 3;
            bool success = false;

            while (!success && retryCount < maxRetries)
            {
                try
                {
                    // Use a transaction with serializable isolation level to prevent deadlocks
                    using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

                    // Disable foreign key constraints temporarily
                    await context.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL DEFERRED;");

                    // Clear all data and reset identity columns
                    // Note: Include ALL application tables to prevent data accumulation between tests
                    await context.Database.ExecuteSqlRawAsync(@"
                        TRUNCATE TABLE
                        ""MangaMagazines"", ""MangaEvents"", ""MangaGroups"", ""MangaSeries"", ""MangaArtists"", ""MangaAuthors"", ""MangaTags"",
                        ""MangaCharacters"", ""MangaChapterLinks"", ""MangaChapterGroups"", ""MangaSources"",
                        ""UserReadingSessions"", ""UserReadingProgress"", ""UserMangaRatings"",
                        ""Favorites"", ""FavoriteCategories"", ""MangaPages"", ""PendingJobs"", ""JobHistory"",
                        ""Mangas"", ""Tags"", ""Authors"", ""Artists"", ""Series"", ""Groups"", ""Events"", ""Magazines"", ""Characters""
                        RESTART IDENTITY CASCADE;");

                    // Re-enable constraints
                    await context.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE;");

                    // Commit the transaction
                    await transaction.CommitAsync();

                    success = true;
                }
                catch (Npgsql.PostgresException ex) when (ex.SqlState == "40P01") // Deadlock detected
                {
                    retryCount++;
                    LogDeadlockDetected(_logger, retryCount, maxRetries);

                    // Wait a bit before retrying to allow other transactions to complete
                    await Task.Delay(500 * retryCount);
                }
                catch (Exception ex)
                {
                    LogClearError(_logger, ex);
                    throw;
                }
            }

            if (!success)
            {
                throw new InvalidOperationException($"Failed to clear database after {maxRetries} attempts due to deadlocks");
            }
        }

        private static ILogger CreateLogger()
        {
            var loggerFactory = LoggerFactory.Create(builder =>
            {
                builder
                    .AddFilter("Microsoft", LogLevel.Warning)
                    .AddFilter("System", LogLevel.Warning)
                    .AddFilter("Test.Helpers", LogLevel.Debug)
                    .AddConsole();
            });

            return loggerFactory.CreateLogger("Test.Helpers.DatabaseHelper");
        }

        [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Restoring database from {RestoringFileName}")]
        static partial void LogRestoringDatabase(ILogger logger, string restoringFileName);

        [LoggerMessage(EventId = 2, Level = LogLevel.Debug, Message = "SQL file read, executing script...")]
        static partial void LogSqlRead(ILogger logger);

        [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Error executing SQL script: {Stderr}")]
        static partial void LogExecError(ILogger logger, string stderr);

        [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "Database dump restored successfully in {ElapsedMilliseconds}ms")]
        static partial void LogRestoreSuccess(ILogger logger, long elapsedMilliseconds);

        [LoggerMessage(EventId = 5, Level = LogLevel.Error, Message = "Error restoring database: {ErrorMessage}")]
        static partial void LogRestoreError(ILogger logger, string errorMessage);

        [LoggerMessage(EventId = 6, Level = LogLevel.Information, Message = "Setting up database schema using EF Core migrations")]
        static partial void LogSettingUpSchema(ILogger logger);

        [LoggerMessage(EventId = 7, Level = LogLevel.Information, Message = "Database schema setup completed successfully in {ElapsedMilliseconds}ms")]
        static partial void LogSchemaSetupSuccess(ILogger logger, long elapsedMilliseconds);

        [LoggerMessage(EventId = 8, Level = LogLevel.Error, Message = "Error setting up database schema: {ErrorMessage}")]
        static partial void LogSchemaSetupError(ILogger logger, string errorMessage);

        [LoggerMessage(EventId = 9, Level = LogLevel.Information, Message = "Creating database schema with test data")]
        static partial void LogCreatingSchemaWithData(ILogger logger);

        [LoggerMessage(EventId = 10, Level = LogLevel.Information, Message = "Database already contains data, skipping seed")]
        static partial void LogSkipSeed(ILogger logger);

        [LoggerMessage(EventId = 11, Level = LogLevel.Information, Message = "Generating dataset with size {Size}: {TagCount} tags, {AuthorCount} authors, {ArtistCount} artists, {SeriesCount} series")]
        static partial void LogGeneratingDataset(ILogger logger, int size, int tagCount, int authorCount, int artistCount, int seriesCount);

        [LoggerMessage(EventId = 12, Level = LogLevel.Information, Message = "Successfully seeded database with {Size} manga and related entities")]
        static partial void LogSeedSuccess(ILogger logger, int size);

        [LoggerMessage(EventId = 13, Level = LogLevel.Error, Message = "Error creating schema with test data: {ErrorMessage}")]
        static partial void LogSeedError(ILogger logger, string errorMessage);

        [LoggerMessage(EventId = 14, Level = LogLevel.Information, Message = "Clearing all data from database")]
        static partial void LogClearingData(ILogger logger);

        [LoggerMessage(EventId = 15, Level = LogLevel.Warning, Message = "Deadlock detected while clearing database (attempt {RetryCount}/{MaxRetries}). Retrying...")]
        static partial void LogDeadlockDetected(ILogger logger, int retryCount, int maxRetries);

        [LoggerMessage(EventId = 16, Level = LogLevel.Error, Message = "Error clearing database")]
        static partial void LogClearError(ILogger logger, Exception ex);
    }
}