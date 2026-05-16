using System.Collections.Concurrent;
using MangaReaderAPI.Models;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using MassTransit;
using MangaReaderAPI.Data.Messaging.Contracts;

namespace MangaReaderAPI.Services
{
    public class MangaDirectoryWatcherService(
        ILogger<MangaDirectoryWatcherService> logger,
        IServiceScopeFactory scopeFactory,
        IOptions<MangaDirectoryWatcherOptions> options,
        IBus bus,
        IScanStateService scanStateService) : BackgroundService, IDisposable
    {
        private readonly ConcurrentDictionary<string, DateTime> _watchedDirectories = new();
        private readonly ConcurrentDictionary<string, FileSystemWatcher> _watchers = new();
        private readonly object _watcherLock = new();
        private bool _disposed;

        public bool IsWatchingDirectory(string directoryPath)
        {
            using var scope = scopeFactory.CreateScope();
            var fileProcessingHelper = scope.ServiceProvider.GetRequiredService<IFileProcessingHelper>();
            directoryPath = fileProcessingHelper.NormalizePath(directoryPath);
            return _watchedDirectories.ContainsKey(directoryPath);
        }

        public IEnumerable<string> GetWatchedDirectories()
        {
            return _watchedDirectories.Keys;
        }

        public void SetScanInterval(int minutes)
        {
            if (minutes < 1)
            {
                throw new ArgumentException("Scan interval must be at least 1 minute", nameof(minutes));
            }

            logger.LogInformation("Scan interval set to {Minutes} minutes", minutes);

            // Update the options value
            options.Value.ScanIntervalMinutes = minutes;
        }

        public int GetScanInterval()
        {
            return options.Value.ScanIntervalMinutes;
        }

        public async Task AddDirectoryAsync(string directoryPath, CancellationToken cancellationToken = default)
        {
            using var scope = scopeFactory.CreateScope();
            var fileProcessingHelper = scope.ServiceProvider.GetRequiredService<IFileProcessingHelper>();
            directoryPath = fileProcessingHelper.NormalizePath(directoryPath);

            if (!Directory.Exists(directoryPath))
            {
                throw new DirectoryNotFoundException($"Directory not found: {directoryPath}");
            }

            bool added;
            lock (_watcherLock)
            {
                added = _watchedDirectories.TryAdd(directoryPath, DateTime.UtcNow);
                if (added)
                {
                    SetupFileSystemWatcher(directoryPath);
                }
            }

            if (added)
            {
                logger.LogInformation("Added directory to watch: {DirectoryPath}", directoryPath);
                await bus.Publish<IScanDirectoryJob>(new
                {
                    DirectoryPath = directoryPath,
                    ForceUpdate = false
                }, cancellationToken);
            }
        }

        public Task RemoveDirectoryAsync(string directoryPath)
        {
            RemoveDirectory(directoryPath);
            return Task.CompletedTask;
        }

        public void RemoveDirectory(string directoryPath)
        {
            using var scope = scopeFactory.CreateScope();
            var fileProcessingHelper = scope.ServiceProvider.GetRequiredService<IFileProcessingHelper>();
            directoryPath = fileProcessingHelper.NormalizePath(directoryPath);

            FileSystemWatcher? watcherToDispose = null;
            lock (_watcherLock)
            {
                if (_watchedDirectories.TryRemove(directoryPath, out _))
                {
                    _watchers.TryRemove(directoryPath, out watcherToDispose);
                }
            }

            if (watcherToDispose != null)
            {
                logger.LogInformation("Removed directory from watch: {DirectoryPath}", directoryPath);
                watcherToDispose.EnableRaisingEvents = false;
                watcherToDispose.Dispose();
            }
        }

        public async Task ScanAllDirectoriesAsync(CancellationToken cancellationToken = default)
        {
            if (_watchedDirectories.IsEmpty)
            {
                logger.LogInformation("No directories to scan");
                return;
            }

            logger.LogInformation("Publishing scan jobs for {Count} directories", _watchedDirectories.Count);

            foreach (var directory in _watchedDirectories.Keys)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (scanStateService.TryStartScan(directory))
                {
                    logger.LogInformation("Publishing scan job for directory: {Directory}", directory);
                    await bus.Publish<IScanDirectoryJob>(new
                    {
                        DirectoryPath = directory,
                        ForceUpdate = false
                    }, cancellationToken);
                }
                else
                {
                    logger.LogInformation("Skipping scan for directory {Directory} as one is already in progress.", directory);
                }
            }
        }

        public async Task ScanDirectoryAsync(string directoryPath, CancellationToken cancellationToken = default)
        {
            using var scope = scopeFactory.CreateScope();
            var fileProcessingHelper = scope.ServiceProvider.GetRequiredService<IFileProcessingHelper>();
            directoryPath = fileProcessingHelper.NormalizePath(directoryPath);

            if (scanStateService.TryStartScan(directoryPath))
            {
                await bus.Publish<IScanDirectoryJob>(new
                {
                    DirectoryPath = directoryPath,
                    ForceUpdate = false
                }, cancellationToken);
            }
            else
            {
                logger.LogInformation("Skipping scan for directory {Directory} as one is already in progress.", directoryPath);
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Yield immediately to allow the application to finish starting up
            // This prevents large directory trees from blocking the API startup
            await Task.Yield();

            logger.LogInformation("MangaDirectoryWatcher service starting");

            // Check if we're in test mode
            if (options.Value.TestMode)
            {
                logger.LogInformation("Running in test mode. Skipping automatic directory watching and scanning.");
                return;
            }

            // Setup watchers for configured directories
            foreach (var directory in options.Value.Directories)
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var fileProcessingHelper = scope.ServiceProvider.GetRequiredService<IFileProcessingHelper>();
                    var normalizedPath = fileProcessingHelper.NormalizePath(directory);

                    if (Directory.Exists(normalizedPath))
                    {
                        _watchedDirectories.TryAdd(normalizedPath, DateTime.MinValue);
                        SetupFileSystemWatcher(normalizedPath);
                        logger.LogInformation("Watching directory: {DirectoryPath}", normalizedPath);

                        // Perform initial scan if configured to do so
                        if (options.Value.ScanOnStartup)
                        {
                            logger.LogInformation("Performing initial scan of directory: {DirectoryPath}", normalizedPath);
                            await ScanDirectoryAsync(normalizedPath, stoppingToken);
                        }
                    }
                    else
                    {
                        logger.LogWarning("Directory not found: {DirectoryPath}", normalizedPath);
                    }
                }
                catch (OperationCanceledException)
                {
                    logger.LogInformation("Service startup was cancelled");
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error setting up directory watcher for {Directory}", directory);
                }
            }

            logger.LogInformation("MangaDirectoryWatcher service started");

            await Task.CompletedTask;
        }

        private void SetupFileSystemWatcher(string directoryPath)
        {
            try
            {
                if (_watchers.ContainsKey(directoryPath))
                {
                    // Watcher already exists, no need to create a new one
                    return;
                }

                var watcher = new FileSystemWatcher(directoryPath)
                {
                    IncludeSubdirectories = true,
                    EnableRaisingEvents = true,
                    // Set buffer size to reduce the chance of events being dropped
                    InternalBufferSize = 65536, // 64KB buffer
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                };

                // FileSystemWatcher supports only a single wildcard pattern, so use a broad filter
                // and perform robust extension filtering in event handlers.
                watcher.Filter = "*";

                // Add event handlers
                watcher.Changed += OnFileChangedAsync;
                watcher.Created += OnFileChangedAsync;
                watcher.Renamed += OnFileRenamedAsync;
                watcher.Deleted += OnFileDeleted;
                watcher.Error += OnWatcherError;

                // Add to dictionary
                _watchers.TryAdd(directoryPath, watcher);

                logger.LogInformation("File system watcher set up for directory: {DirectoryPath}", directoryPath);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error setting up file system watcher for directory: {DirectoryPath}", directoryPath);
            }
        }

        private async void OnFileChangedAsync(object sender, FileSystemEventArgs e)
        {
            if (!IsSupportedFile(e.FullPath))
            {
                logger.LogDebug("Ignoring unsupported file change event: {FilePath}", e.FullPath);
                return;
            }

            logger.LogInformation("File {ChangeType}: {FilePath}", e.ChangeType, e.FullPath);
            await ProcessFileChangeAsync(e.FullPath);
        }

        private async void OnFileRenamedAsync(object sender, RenamedEventArgs e)
        {
            if (!IsSupportedFile(e.FullPath))
            {
                logger.LogDebug("Ignoring unsupported file rename event: {FilePath}", e.FullPath);
                return;
            }

            logger.LogInformation("File renamed from {OldPath} to {NewPath}", e.OldFullPath, e.FullPath);
            await ProcessFileChangeAsync(e.FullPath);
        }

        private async void OnFileDeleted(object sender, FileSystemEventArgs e)
        {
            if (!IsSupportedFile(e.FullPath))
            {
                logger.LogDebug("Ignoring unsupported file delete event: {FilePath}", e.FullPath);
                return;
            }

            logger.LogInformation("File deleted: {FilePath}", e.FullPath);
            await QueueFileDeletionAsync(e.FullPath);
        }

        private async Task QueueFileDeletionAsync(string filePath)
        {
            if (!IsSupportedFile(filePath))
            {
                logger.LogDebug("Ignoring unsupported file deletion: {FilePath}", filePath);
                return;
            }

            try
            {
                // Queue job to handle deletion (will check if it's actually a move via FileHash)
                await bus.Publish<IProcessFileDeletedJob>(new
                {
                    FilePath = filePath,
                    FileHash = (string?)null // Hash will be looked up from existing record
                });

                logger.LogDebug("Queued file deletion job for {FilePath}", filePath);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to queue file deletion job for {FilePath}", filePath);
            }
        }

        private void OnWatcherError(object sender, ErrorEventArgs e)
        {
            logger.LogError(e.GetException(), "File system watcher error");
        }

        private async Task ProcessFileChangeAsync(string filePath)
        {
            try
            {
                // Debounce file changes - wait a short time to ensure the file is not still being written
                await Task.Delay(1000);

                // Check if the file still exists and has a supported extension
                if (!File.Exists(filePath))
                {
                    logger.LogInformation("File no longer exists: {FilePath}", filePath);
                    return;
                }

                if (!IsSupportedFile(filePath))
                {
                    logger.LogDebug("Ignoring file with unsupported extension: {FilePath}", filePath);
                    return;
                }

                logger.LogInformation("Processing changed file: {FilePath}", filePath);

                using var scope = scopeFactory.CreateScope();
                var scanner = scope.ServiceProvider.GetRequiredService<IMangaFileScanner>();

                // Process the file with force update to ensure metadata is refreshed
                var manga = await scanner.ProcessMangaFileAsync(filePath, true);

                if (manga != null)
                {
                    logger.LogInformation("Updated manga in database: {Title} (ID: {MangaId})",
                        manga.Title, manga.MangaId);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error processing file change: {FilePath}", filePath);
            }
        }

        private bool IsSupportedFile(string filePath)
        {
            var extension = Path.GetExtension(filePath);
            if (string.IsNullOrWhiteSpace(extension))
            {
                return false;
            }

            return options.Value.SupportedExtensions.Any(supported =>
                string.Equals(supported, extension, StringComparison.OrdinalIgnoreCase));
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            logger.LogInformation("MangaDirectoryWatcher service stopping");

            foreach (var watcher in _watchers.Values)
            {
                watcher.EnableRaisingEvents = false;
                watcher.Dispose();
            }

            _watchers.Clear();

            await base.StopAsync(cancellationToken);

            logger.LogInformation("MangaDirectoryWatcher service stopped");
        }

        public override void Dispose()
        {
            if (!_disposed)
            {
                foreach (var watcher in _watchers.Values)
                {
                    watcher.EnableRaisingEvents = false;
                    watcher.Dispose();
                }

                _watchers.Clear();

                _disposed = true;
            }

            base.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
