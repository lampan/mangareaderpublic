using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BenchmarkDotNet.Analysers;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Engines;
using BenchmarkDotNet.Environments;
using BenchmarkDotNet.Exporters;
using BenchmarkDotNet.Exporters.Csv;
using BenchmarkDotNet.Jobs;
using Hangfire;
using BenchmarkDotNet.Loggers;
using BenchmarkDotNet.Mathematics;
using BenchmarkDotNet.Order;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderV3API.Data.Repositories;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Perfolizer.Horology;
using Perfolizer.Mathematics.OutlierDetection;
using Perfolizer.Metrology;
using Test.Helpers;
using Test.Integration;
using Testcontainers.PostgreSql;
using Xunit;
using Xunit.Abstractions;

namespace Test.Performance
{
    [Collection("Sequential")]
    [Trait("Category", "Performance")]
    [Trait("Category", "Benchmark")]
    public class BenchmarkTests
    {
        private readonly ITestOutputHelper _output;
        private readonly TestServiceProvider.DatabaseType _databaseType;

        private static readonly string[] PostgresTags = ["PostgreSQL"];
        private static readonly string[] InMemoryTags = ["InMemory"];

        public BenchmarkTests(ITestOutputHelper output)
        {
            _output = output;

            // Set the test output helper for the service provider
            TestServiceProvider.SetTestOutputHelper(output);

            // Read database type from environment variable or configuration
            // Default to PostgreSQL TestContainer for more realistic benchmarks
            var dbTypeStr = Environment.GetEnvironmentVariable("BENCHMARK_DB_TYPE") ?? "PostgresTestContainer";
            if (Enum.TryParse<TestServiceProvider.DatabaseType>(dbTypeStr, out var dbType))
            {
                _databaseType = dbType;
            }
            else
            {
                _databaseType = TestServiceProvider.DatabaseType.PostgresTestContainer;
            }

            _output.WriteLine($"Using database type: {_databaseType}");
        }

        [Fact]
        public void RunRepositoryBenchmarks()
        {
            try
            {
                _output.WriteLine("Starting repository benchmarks...");

                if (_databaseType == TestServiceProvider.DatabaseType.PostgresTestContainer)
                {
                    _output.WriteLine("Running repository benchmarks with PostgreSQL TestContainer...");
                    var config = new BenchmarkConfig();
                    config.AddLogger(new DetailedConsoleLogger(_output));

                    // Add debug logger
                    config.AddLogger(new DebugLogger(_output));

                    _output.WriteLine("BenchmarkRunner.Run is about to be called...");

                    var summary = BenchmarkRunner.Run<RepositoryBenchmarksWithPostgres>(config, PostgresTags);

                    _output.WriteLine($"Benchmark completed. Reports available at: {summary.ResultsDirectoryPath}");

                    // Open the HTML report in the default browser
                    var htmlReport = Path.Combine(summary.ResultsDirectoryPath, "BenchmarkRun-joined.html");
                    if (File.Exists(htmlReport))
                    {
                        _output.WriteLine($"Opening HTML report: {htmlReport}");
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = htmlReport,
                            UseShellExecute = true
                        });
                    }
                }
                else
                {
                    _output.WriteLine("Running repository benchmarks with in-memory database...");
                    var config = new BenchmarkConfig();
                    config.AddLogger(new DetailedConsoleLogger(_output));

                    // Add debug logger
                    config.AddLogger(new DebugLogger(_output));

                    _output.WriteLine("BenchmarkRunner.Run is about to be called...");

                    var summary = BenchmarkRunner.Run<RepositoryBenchmarks>(config, InMemoryTags);

                    _output.WriteLine($"Benchmark completed. Reports available at: {summary.ResultsDirectoryPath}");

                    // Open the HTML report in the default browser
                    var htmlReport = Path.Combine(summary.ResultsDirectoryPath, "BenchmarkRun-joined.html");
                    if (File.Exists(htmlReport))
                    {
                        _output.WriteLine($"Opening HTML report: {htmlReport}");
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = htmlReport,
                            UseShellExecute = true
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _output.WriteLine($"ERROR in RunRepositoryBenchmarks: {ex.GetType().Name}: {ex.Message}");
                _output.WriteLine($"Stack trace: {ex.StackTrace}");

                if (ex.InnerException != null)
                {
                    _output.WriteLine($"Inner exception: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
                    _output.WriteLine($"Inner stack trace: {ex.InnerException.StackTrace}");
                }

                throw; // Re-throw to make the test fail
            }
        }

        [Fact]
        public void RunMangaProcessingBenchmarks()
        {
            try
            {
                _output.WriteLine("Starting manga processing benchmarks...");
                var config = new BenchmarkConfig();
                config.AddLogger(new DetailedConsoleLogger(_output));

                // Add debug logger
                config.AddLogger(new DebugLogger(_output));

                _output.WriteLine("BenchmarkRunner.Run is about to be called...");
                var summary = BenchmarkRunner.Run<MangaProcessingBenchmarks>(config);
                _output.WriteLine($"Benchmark completed. Reports available at: {summary.ResultsDirectoryPath}");

                // Open the HTML report in the default browser
                var htmlReport = Path.Combine(summary.ResultsDirectoryPath, "BenchmarkRun-joined.html");
                if (File.Exists(htmlReport))
                {
                    _output.WriteLine($"Opening HTML report: {htmlReport}");
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = htmlReport,
                        UseShellExecute = true
                    });
                }
            }
            catch (Exception ex)
            {
                _output.WriteLine($"ERROR in RunMangaProcessingBenchmarks: {ex.GetType().Name}: {ex.Message}");
                _output.WriteLine($"Stack trace: {ex.StackTrace}");

                if (ex.InnerException != null)
                {
                    _output.WriteLine($"Inner exception: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
                    _output.WriteLine($"Inner stack trace: {ex.InnerException.StackTrace}");
                }

                throw; // Re-throw to make the test fail
            }
        }
    }

    [MemoryDiagnoser]
    [CsvMeasurementsExporter]
    [Config(typeof(BenchmarkConfig))]
    [DetailedMetrics]
    public partial class RepositoryBenchmarks
    {
        protected IMangaRepository _repository { get; set; } = null!;
        protected List<Manga> _testManga { get; set; } = [];

        [Params(5)] // Start with a very small data size for initial testing
        public int DataSize { get; set; }

        private readonly Random _random = new Random(42); // Fixed seed for reproducibility
        private ILogger<RepositoryBenchmarks> _logger;

        // Add constructor to ensure Setup is called
        public RepositoryBenchmarks()
        {
            // Set a default DataSize value before calling Setup
            if (DataSize == 0)
            {
                DataSize = 10; // Default to the smallest size
            }

            // Call Setup directly to ensure initialization
            Console.WriteLine("RepositoryBenchmarks constructor called");
            Console.WriteLine($"Setting DataSize to {DataSize}");
            Setup();
        }

        [GlobalSetup(Target = "InMemory")]
        public virtual async Task Setup()
        {
            try
            {
                Console.WriteLine("Starting RepositoryBenchmarks.Setup()");

                var serviceProvider = TestServiceProvider.GetServiceProvider();
                _repository = serviceProvider.GetRequiredService<IMangaRepository>();

                // Get logger
                var loggerFactory = serviceProvider.GetService<ILoggerFactory>();
                _logger = loggerFactory?.CreateLogger<RepositoryBenchmarks>() ??
                    throw new InvalidOperationException("Failed to create logger");

                // Create test data
                _testManga = new List<Manga>();
                for (int i = 0; i < DataSize; i++)
                {
                    _testManga.Add(CreateTestManga());
                }

                // Add test data to repository
                foreach (var manga in _testManga)
                {
                    try
                    {
                        await _repository.CreateAsync(manga);
                    }
                    catch (Exception ex)
                    {
                        LogRepoAddError(_logger, manga.Title ?? "Unknown", ex);
                        throw;
                    }
                }

                Console.WriteLine($"Setup complete. Added {_testManga.Count} manga records.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in RepositoryBenchmarks.Setup: {ex.GetType().Name}: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");

                if (ex.InnerException != null)
                {
                    Console.WriteLine($"Inner exception: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
                    Console.WriteLine($"Inner stack trace: {ex.InnerException.StackTrace}");
                }

                throw; // Re-throw to make the benchmark fail
            }
        }

        private Manga CreateTestManga()
        {
            var id = Guid.NewGuid().ToString();
            return new Manga
            {
                Title = $"Test Manga {id}",
                Description = $"Description for test manga {Guid.NewGuid()}",
                FilePath = $"C:/test/manga/{Guid.NewGuid()}.zip",
                FileHash = Guid.NewGuid().ToString(),
                ThumbnailPath = $"C:/test/thumbnails/{Guid.NewGuid()}.jpg",
                FileSize = _random.Next(1000, 10000),
                TotalPages = _random.Next(20, 100),
                ViewCount = _random.Next(1, 100),
                SearchCount = _random.Next(1, 50),
                Status = "Available",
                Language = "English",
                CreatedAt = DateTimeOffset.UtcNow,
                LastModified = DateTimeOffset.UtcNow,
                LastViewed = DateTimeOffset.UtcNow,
                LastSearched = DateTimeOffset.UtcNow
            };
        }

        [Benchmark]
        public async Task GetAllManga()
        {
            try
            {
                var allManga = await _repository.GetAllAsync();

                // Ensure the result is used to prevent optimization
                if (allManga.Count < 0) throw new InvalidOperationException("This should never happen");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in GetAllManga: {ex.GetType().Name}: {ex.Message}");
                throw; // Re-throw to make the benchmark fail
            }
        }

        [Benchmark]
        public async Task GetMangaById()
        {
            try
            {
                // Get a random manga ID to prevent caching effects
                var randomIndex = _random.Next(0, _testManga.Count);
                var randomMangaId = _testManga[randomIndex].MangaId;

                var manga = await _repository.GetByIdAsync(randomMangaId);

                // Ensure the result is used
                if (manga == null)
                {
                    throw new KeyNotFoundException($"Manga with ID {randomMangaId} not found");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in GetMangaById: {ex.GetType().Name}: {ex.Message}");
                throw; // Re-throw to make the benchmark fail
            }
        }

        [Benchmark]
        public async Task SearchManga()
        {
            try
            {
                if (_repository == null)
                {
                    throw new InvalidOperationException("Repository is null in SearchManga benchmark");
                }

                // Use a common search term that should match some manga
                var searchTerm = "Manga";

                // Search with pagination
                var results = await _repository.SearchAsync(searchTerm, 1, 10);

                return;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in SearchManga: {ex.GetType().Name}: {ex.Message}");
                throw; // Re-throw to make the benchmark fail
            }
        }

        [Benchmark]
        public async Task AddAndRemoveManga()
        {
            try
            {
                if (_repository == null)
                {
                    throw new InvalidOperationException("Repository is null in AddAndRemoveManga benchmark");
                }

                // Create a new manga for testing
                var manga = CreateTestManga();

                // Measure add operation
                var addedManga = await _repository.CreateAsync(manga);

                // Measure delete operation
                await _repository.DeleteAsync(addedManga.MangaId);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in AddAndRemoveManga: {ex.GetType().Name}: {ex.Message}");
                throw; // Re-throw to make the benchmark fail
            }
        }

        [Benchmark]
        public async Task BatchOperations()
        {
            try
            {
                // Test batch operations which are common in real applications
                var tasks = new List<Task>();

                if (_repository == null)
                {
                    throw new InvalidOperationException("Repository is null in BatchOperations benchmark");
                }

                if (_testManga == null || _testManga.Count == 0)
                {
                    throw new InvalidOperationException("Test manga collection is null or empty in BatchOperations benchmark");
                }

                // Perform 10 random operations concurrently
                for (int i = 0; i < 10; i++)
                {
                    var operation = _random.Next(0, 3);
                    switch (operation)
                    {
                        case 0: // Get by ID
                            var randomIndex = _random.Next(0, _testManga.Count);
                            var randomManga = _testManga[randomIndex];
                            var randomId = randomManga.MangaId;
                            tasks.Add(_repository.GetByIdAsync(randomId));
                            break;
                        case 1: // Search
                            var searchTerms = new[] { "Test", "Manga", "Description" };
                            var randomTerm = searchTerms[_random.Next(0, searchTerms.Length)];
                            tasks.Add(_repository.SearchAsync(randomTerm, 1, 10));
                            break;
                        case 2: // Get all
                            tasks.Add(_repository.GetAllAsync());
                            break;
                    }
                }

                // Wait for all operations to complete
                await Task.WhenAll(tasks);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in BatchOperations: {ex.GetType().Name}: {ex.Message}");
                throw; // Re-throw to make the benchmark fail
            }
        }

        [GlobalCleanup(Target = "InMemory")]
        public virtual Task Cleanup()
        {
            // No cleanup needed for in-memory database
            return Task.CompletedTask;
        }

        [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Error adding manga {Title} to repository")]
        static partial void LogRepoAddError(Microsoft.Extensions.Logging.ILogger logger, string title, Exception ex);
    }

    [MemoryDiagnoser]
    [CsvMeasurementsExporter]
    [Config(typeof(BenchmarkConfig))]
    [DetailedMetrics]
    public partial class RepositoryBenchmarksWithPostgres : RepositoryBenchmarks
    {
        private PostgreSqlContainer _postgresContainer = null!;
        private IServiceProvider _serviceProvider = null!;
        private MangaTestDataGenerator _dataGenerator = null!;
        private ILoggerFactory _loggerFactory = null!;
        private ILogger<RepositoryBenchmarksWithPostgres> _postgresLogger = null!;

        [Params(5)] // Start with a very small data size for initial testing
        public new int DataSize { get; set; }

        // Add constructor to ensure Setup is called
        public RepositoryBenchmarksWithPostgres()
        {
            // Set a default DataSize value before calling Setup
            if (DataSize == 0)
            {
                DataSize = 10; // Default to the smallest size
            }

            // Call Setup directly to ensure initialization
            Console.WriteLine("RepositoryBenchmarksWithPostgres constructor called");
            Console.WriteLine($"Setting DataSize to {DataSize}");
            Setup();
        }

        [GlobalSetup(Target = "PostgreSQL")]
        public override async Task Setup()
        {
            try
            {
                Console.WriteLine("Starting RepositoryBenchmarksWithPostgres.Setup()");
                Console.WriteLine($"DataSize = {DataSize}");

                _serviceProvider = TestServiceProvider.GetServiceProvider(TestServiceProvider.DatabaseType.PostgresTestContainer);
                Console.WriteLine("Created service provider");

                // Database is already created in TestServiceProvider

                _repository = _serviceProvider.GetRequiredService<IMangaRepository>();
                Console.WriteLine($"Got repository: {_repository?.GetType().FullName ?? "null"}");

                _postgresContainer = _serviceProvider.GetService<PostgreSqlContainer>();
                Console.WriteLine($"Got PostgreSQL container: {_postgresContainer != null}");

                // Get logger
                var loggerFactory = _serviceProvider.GetService<ILoggerFactory>();
                _loggerFactory = loggerFactory;
                _postgresLogger = _loggerFactory?.CreateLogger<RepositoryBenchmarksWithPostgres>() ?? throw new InvalidOperationException("Failed to create logger");

                _dataGenerator = new MangaTestDataGenerator();
                Console.WriteLine("Created data generator");

                // Create test data using the data generator
                _testManga = _dataGenerator.GenerateMangas(DataSize);
                Console.WriteLine($"Generated {_testManga.Count} manga records");

                // Add test data to repository
                foreach (var manga in _testManga)
                {
                    try
                    {
                        if (_repository != null)
                        {
                            await _repository.CreateAsync(manga);
                        }
                    }
                    catch (Exception ex)
                    {
                        LogRepoAddPostgresError(_postgresLogger, manga.Title ?? "Unknown", ex);
                        throw;
                    }
                }

                Console.WriteLine($"Setup complete. Added {_testManga.Count} manga records.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in RepositoryBenchmarksWithPostgres.Setup: {ex.GetType().Name}: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");

                if (ex.InnerException != null)
                {
                    Console.WriteLine($"Inner exception: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
                    Console.WriteLine($"Inner stack trace: {ex.InnerException.StackTrace}");
                }

                throw; // Re-throw to make the benchmark fail
            }
        }

        [GlobalCleanup(Target = "PostgreSQL")]
        public new async Task Cleanup()
        {
            // Dispose the PostgreSQL container
            if (_postgresContainer != null)
            {
                await _postgresContainer.DisposeAsync();
                Console.WriteLine("PostgreSQL container disposed.");
            }
        }

        [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Error adding manga {Title} to repository")]
        static partial void LogRepoAddPostgresError(Microsoft.Extensions.Logging.ILogger logger, string title, Exception ex);
    }

    [MemoryDiagnoser]
    [CsvMeasurementsExporter]
    [Config(typeof(BenchmarkConfig))]
    [DetailedMetrics]
    public partial class MangaProcessingBenchmarks : IDisposable
    {
        private IFileProcessingService? _fileProcessingService;
        private IMangaFileScanner? _fileScanner;
        private IMangaMetadataReader? _metadataReader;
        private IMangaRepository? _repository;
        private string? _testDirectory;
        private List<string>? _testFiles;
        private IServiceProvider? _serviceProvider;
        private TestDataGenerator? _dataGenerator;
        private readonly Random _random = new();
        private ILogger<MangaProcessingBenchmarks>? _logger;

        // Add parameters to test different scenarios
        [Params(5)] // Test with minimal file count
        public int FileCount { get; set; }

        [Params(10)] // Test with minimal image count per file
        public int ImagesPerFile { get; set; }

        [GlobalSetup]
        public void Setup()
        {
            try
            {
                Console.WriteLine("Starting MangaProcessingBenchmarks.Setup()");

                _dataGenerator = new TestDataGenerator();
                _testDirectory = Path.Combine(Path.GetTempPath(), "BenchmarkTests", Guid.NewGuid().ToString());

                Console.WriteLine($"Creating test directory: {_testDirectory}");
                Directory.CreateDirectory(_testDirectory);

                // Setup services
                _serviceProvider = TestServiceProvider.GetServiceProvider();

                // Get logger
                var loggerFactory = _serviceProvider.GetService<ILoggerFactory>();
                _logger = loggerFactory?.CreateLogger<MangaProcessingBenchmarks>()
                    ?? throw new InvalidOperationException("Failed to create logger");

                // Create test files
                _testFiles = [];
                for (int i = 0; i < FileCount; i++)
                {
                    try
                    {
                        var filePath = Path.Combine(_testDirectory, $"test_manga_{i}.zip");
                        TestDataGenerator.CreateTestZipWithImages(filePath, ImagesPerFile);
                        _testFiles.Add(filePath);
                    }
                    catch (Exception ex)
                    {
                        if (_logger != null) LogFileCreationError(_logger, i, ex);
                        throw;
                    }
                }

                // Get required services
                _fileProcessingService = _serviceProvider.GetRequiredService<IFileProcessingService>();
                _fileScanner = _serviceProvider.GetRequiredService<IMangaFileScanner>();
                _metadataReader = _serviceProvider.GetRequiredService<IMangaMetadataReader>();
                _repository = _serviceProvider.GetRequiredService<IMangaRepository>();

                Console.WriteLine($"Created {_testFiles.Count} test files in {_testDirectory}");
                Console.WriteLine("Setup complete");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in MangaProcessingBenchmarks.Setup: {ex.GetType().Name}: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");

                if (ex.InnerException != null)
                {
                    Console.WriteLine($"Inner exception: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
                    Console.WriteLine($"Inner stack trace: {ex.InnerException.StackTrace}");
                }

                throw; // Re-throw to make the benchmark fail
            }
        }

        [Benchmark]
        public async Task ProcessFilesAsync()
        {
            try
            {
                var processingTimes = new Dictionary<string, long>
                {
                    ["Hash"] = 0,
                    ["Thumbnail"] = 0,
                    ["Metadata"] = 0,
                    ["Search"] = 0,
                    ["Create"] = 0
                };

                foreach (var file in _testFiles!)
                {
                    try
                    {
                        var fileInfo = new FileInfo(file);

                        // Calculate file hash
                        var fileHashStopwatch = System.Diagnostics.Stopwatch.StartNew();
                        var fileHash = await _fileProcessingService!.CalculateFileHashAsync(file);
                        fileHashStopwatch.Stop();
                        processingTimes["Hash"] += fileHashStopwatch.ElapsedMilliseconds;

                        // Create thumbnail
                        var thumbnailStopwatch = System.Diagnostics.Stopwatch.StartNew();
                        var thumbnail = await _fileProcessingService!.CreateThumbnailAsync(file);
                        thumbnailStopwatch.Stop();
                        processingTimes["Thumbnail"] += thumbnailStopwatch.ElapsedMilliseconds;

                        // Extract metadata
                        var metadataStopwatch = System.Diagnostics.Stopwatch.StartNew();
                        var metadata = await _metadataReader!.ExtractMetadataAsync(file);
                        metadataStopwatch.Stop();
                        processingTimes["Metadata"] += metadataStopwatch.ElapsedMilliseconds;

                        // Search for existing manga
                        var searchStopwatch = System.Diagnostics.Stopwatch.StartNew();
                        var existingManga = await _repository!.SearchByFileHashAsync(fileHash);
                        searchStopwatch.Stop();
                        processingTimes["Search"] += searchStopwatch.ElapsedMilliseconds;

                        if (existingManga.Count == 0)
                        {
                            var createStopwatch = System.Diagnostics.Stopwatch.StartNew();

                            var manga = new Manga
                            {
                                Title = Path.GetFileNameWithoutExtension(file),
                                FilePath = file,
                                FileHash = fileHash,
                                FileSize = fileInfo.Length,
                                LastViewed = DateTime.UtcNow,
                                CreatedAt = DateTime.UtcNow,
                                ThumbnailPath = thumbnail!.ThumbnailImagePath
                            };

                            var createdManga = await _repository.CreateAsync(manga);
                            createStopwatch.Stop();
                            processingTimes["Create"] += createStopwatch.ElapsedMilliseconds;
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error processing file: {file}. {ex.Message}");
                        throw;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in ProcessFilesAsync: {ex.GetType().Name}: {ex.Message}");
                throw; // Re-throw to make the benchmark fail
            }
        }

        [Benchmark]
        public async Task ScanDirectoryAsync()
        {
            try
            {
                // Verify directory exists and has files
                if (!Directory.Exists(_testDirectory))
                {
                    throw new DirectoryNotFoundException($"Test directory does not exist: {_testDirectory}");
                }

                var files = await _fileScanner!.ScanDirectoryAsync(_testDirectory!);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in ScanDirectoryAsync: {ex.GetType().Name}: {ex.Message}");
                throw; // Re-throw to make the benchmark fail
            }
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            Dispose();
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_testDirectory))
                {
                    Directory.Delete(_testDirectory, true);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in MangaProcessingBenchmarks.Cleanup: {ex.GetType().Name}: {ex.Message}");
            }
            GC.SuppressFinalize(this);
        }

        [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Error creating test file {Index}")]
        static partial void LogFileCreationError(Microsoft.Extensions.Logging.ILogger logger, int index, Exception ex);
    }

    public class BenchmarkConfig : ManualConfig
    {
        public BenchmarkConfig()
        {
            AddExporter(CsvExporter.Default);
            AddExporter(MarkdownExporter.GitHub);
            AddExporter(BenchmarkDotNet.Exporters.HtmlExporter.Default);

            AddDiagnoser(MemoryDiagnoser.Default);

            AddJob(Job.Default
                .WithWarmupCount(3)
                .WithIterationCount(5)
                .WithOutlierMode(Perfolizer.Mathematics.OutlierDetection.OutlierMode.RemoveAll)
                .WithMaxRelativeError(0.01)
            );

            // Allow running in Debug mode for easier testing
            WithOptions(ConfigOptions.DisableOptimizationsValidator);

            AddColumnProvider(
                DefaultColumnProviders.Descriptor,
                DefaultColumnProviders.Job,
                DefaultColumnProviders.Statistics,
                DefaultColumnProviders.Params,
                DefaultColumnProviders.Metrics
            );

            AddLogger(ConsoleLogger.Default);

            AddAnalyser(EnvironmentAnalyser.Default);
            AddAnalyser(OutliersAnalyser.Default);
            AddAnalyser(MinIterationTimeAnalyser.Default);

            SummaryStyle = BenchmarkDotNet.Reports.SummaryStyle.Default
                .WithSizeUnit(Perfolizer.Metrology.SizeUnit.KB)
                .WithTimeUnit(Perfolizer.Horology.TimeUnit.Microsecond)
                .WithRatioStyle(BenchmarkDotNet.Columns.RatioStyle.Trend);
        }
    }

    public class TestServiceProvider
    {
        public enum DatabaseType
        {
            InMemory,
            PostgresTestContainer
        }

        private static ServiceProvider? _serviceProvider;
        private static PostgreSqlContainer? _postgresContainer;
        private static ITestOutputHelper? _testOutputHelper;

        public static void SetTestOutputHelper(ITestOutputHelper outputHelper)
        {
            _testOutputHelper = outputHelper;
        }

        public static IServiceProvider GetServiceProvider(DatabaseType databaseType = DatabaseType.InMemory)
        {
            if (_serviceProvider != null)
            {
                return _serviceProvider;
            }

            var services = new ServiceCollection();
            ConfigureServices(services, databaseType);
            _serviceProvider = services.BuildServiceProvider();

            return _serviceProvider;
        }

        private static void ConfigureServices(IServiceCollection services, DatabaseType databaseType)
        {
            // Add logging with more detailed configuration
            services.AddLogging(builder =>
            {
                builder.AddConsole();
                builder.AddDebug();

                // Set minimum log level to Warning for better benchmark performance
                builder.SetMinimumLevel(LogLevel.Warning);

                // Add custom logger if test output helper is available
                if (_testOutputHelper != null)
                {
                    builder.AddProvider(new BenchmarkLoggerProvider(_testOutputHelper));
                }

                // Add file logging if needed
                // builder.AddFile("benchmark-logs-{Date}.txt");
            });

            // Configure database context based on type
            if (databaseType == DatabaseType.PostgresTestContainer)
            {
                // Start PostgreSQL container
                _postgresContainer = new PostgreSqlBuilder()
                    .WithImage("postgres:14")
                    .WithDatabase("mangareader_test")
                    .WithUsername("postgres")
                    .WithPassword("postgres")
                    .WithCleanUp(true)
                    .Build();

                _postgresContainer.StartAsync().GetAwaiter().GetResult();
                Console.WriteLine($"PostgreSQL container started with connection string: {_postgresContainer.GetConnectionString()}");

                // Add PostgreSQL DbContext
                services.AddDbContext<AppDbContext>(options =>
                {
                    options.UseNpgsql(_postgresContainer.GetConnectionString())
                          .EnableSensitiveDataLogging()
                          .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
                });

                // Add DbContextFactory for PostgreSQL
                services.AddDbContextFactory<AppDbContext>(options =>
                {
                    options.UseNpgsql(_postgresContainer.GetConnectionString())
                          .EnableSensitiveDataLogging()
                          .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
                });

                // Create and initialize the database schema
                var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
                optionsBuilder.UseNpgsql(_postgresContainer.GetConnectionString())
                             .EnableSensitiveDataLogging()
                             .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);

                using (var dbContext = new AppDbContext(optionsBuilder.Options))
                {
                    Console.WriteLine("Ensuring database is created...");
                    dbContext.Database.EnsureCreated();
                    Console.WriteLine("Database schema created successfully");
                }

                services.AddSingleton(_postgresContainer);
            }
            else
            {
                // Add in-memory DbContext
                services.AddDbContext<AppDbContext>(options =>
                {
                    options.UseInMemoryDatabase("MangaReaderBenchmarkDb");
                });

                // Add DbContextFactory for in-memory database
                services.AddDbContextFactory<AppDbContext>(options =>
                {
                    options.UseInMemoryDatabase("MangaReaderBenchmarkDb");
                });
            }

            // Add database query
            services.AddScoped(typeof(IDatabaseQuery<>), typeof(DatabaseQuery<>));

            // Add repositories
            services.AddScoped<IMangaRepository, MangaRepository>();
            services.AddScoped<IMangaRelationshipHandler, MangaRelationshipHandler>();

            // Add services
            services.AddScoped<IFileProcessingService, MockFileProcessingService>();
            services.AddScoped<IMangaFileScanner, MockMangaFileScanner>();
            services.AddScoped<IMangaMetadataReader, MockMangaMetadataReader>();
            services.AddScoped<IFileProcessingHelper, MockFileProcessingHelper>();

            // Add cache service
            services.AddSingleton<ICacheService>(new MockCacheService(disableCaching: true));

            // Add database initializer
            services.AddSingleton<IDatabaseInitializer, MockDatabaseInitializer>();

            // Add background job client
            services.AddSingleton<IBackgroundJobClient, MockBackgroundJobClient>();
        }
    }

    // Mock implementations for testing
    public class MockBackgroundJobClient : IBackgroundJobClient
    {
        public bool ChangeState(string jobId, Hangfire.States.IState state, string expectedState) => true;
        public string Create(Hangfire.Common.Job job, Hangfire.States.IState state) => Guid.NewGuid().ToString();
    }
    public class MockCacheService(bool disableCaching = true) : ICacheService
    {
        private readonly Dictionary<string, object> _cache = [];
        private readonly bool _disableCaching = disableCaching;

        public Task<T?> GetFromCacheAsync<T>(string key)
        {
            if (_disableCaching)
            {
                // Always return null to force database access during benchmarks
                return Task.FromResult<T?>(default);
            }

            if (_cache.TryGetValue(key, out var value) && value is T typedValue)
            {
                return Task.FromResult<T?>(typedValue);
            }
            return Task.FromResult<T?>(default);
        }

        public Task AddToCacheAsync<T>(string key, T item, TimeSpan? slidingExpiration = null)
        {
            if (_disableCaching)
            {
                // Don't actually cache anything during benchmarks
                return Task.CompletedTask;
            }

            _cache[key] = item!;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key)
        {
            if (!_disableCaching)
            {
                _cache.Remove(key);
            }
            return Task.CompletedTask;
        }

        public Task ClearCacheAsync()
        {
            if (!_disableCaching)
            {
                _cache.Clear();
            }
            return Task.CompletedTask;
        }

        public Task InvalidateCacheAsync()
        {
            if (!_disableCaching)
            {
                _cache.Clear();
            }
            return Task.CompletedTask;
        }

        public Task<int> InvalidateCachePatternAsync(string pattern)
        {
            if (_disableCaching)
            {
                return Task.FromResult(0);
            }

            var count = 0;
            var keysToRemove = _cache.Keys.Where(k => k.Contains(pattern)).ToList();
            foreach (var key in keysToRemove)
            {
                _cache.Remove(key);
                count++;
            }
            return Task.FromResult(count);
        }

        public Task<int> PruneCacheAsync(int maxItems = 1000)
        {
            if (_disableCaching)
            {
                return Task.FromResult(0);
            }

            if (_cache.Count <= maxItems)
                return Task.FromResult(0);

            var count = _cache.Count - maxItems;
            var keysToRemove = _cache.Keys.Take(count).ToList();
            foreach (var key in keysToRemove)
            {
                _cache.Remove(key);
            }
            return Task.FromResult(count);
        }

        public Task AddBytesToCacheAsync(string key, byte[] data, TimeSpan? slidingExpiration = null)
        {
            if (_disableCaching)
            {
                return Task.CompletedTask;
            }

            _cache[key] = data;
            return Task.CompletedTask;
        }

        public Task<byte[]?> GetBytesFromCacheAsync(string key)
        {
            if (_disableCaching)
            {
                return Task.FromResult<byte[]?>(null);
            }

            if (_cache.TryGetValue(key, out var value) && value is byte[] bytes)
            {
                return Task.FromResult<byte[]?>(bytes);
            }
            return Task.FromResult<byte[]?>(null);
        }
    }

    public class MockMangaFileScanner : IMangaFileScanner
    {
        public Task<(int processed, int added)> ScanDirectoryAsync(string directoryPath, CancellationToken cancellationToken = default)
        {
            var files = Directory.GetFiles(directoryPath, "*.zip");
            return Task.FromResult((files.Length, files.Length));
        }

        public Task<Manga?> ProcessMangaFileAsync(string filePath, CancellationToken cancellationToken = default)
        {
            return ProcessMangaFileAsync(filePath, false, false, null, cancellationToken);
        }

        public Task<Manga?> ProcessMangaFileAsync(string filePath, bool forceUpdate, bool deferSave = false, string? scanRootPath = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Manga?>(new Manga
            {
                MangaId = 1,
                Title = Path.GetFileNameWithoutExtension(filePath),
                FilePath = filePath,
                FileHash = Guid.NewGuid().ToString(),
                CreatedAt = DateTimeOffset.Now
            });
        }

        public Task ExtractMetadataForMangaAsync(int mangaId, string? filePath = null, bool forceUpdate = false, string? metadataPath = null)
        {
            return Task.CompletedTask;
        }
    }

    public class MockMangaMetadataReader : IMangaMetadataReader
    {
        public (Dictionary<string, object> Metadata, List<string> Tags) ProcessMetadataData(Dictionary<string, object> data)
        {
            return (new Dictionary<string, object>(), new List<string>());
        }

        public Task<Dictionary<string, object>> ReadMetadataAsync(Stream stream, string fileExtension)
        {
            return Task.FromResult(new Dictionary<string, object>());
        }

        public Task<Dictionary<string, object>> ExtractMetadataAsync(string filePath)
        {
            return Task.FromResult(new Dictionary<string, object>());
        }
    }

    public class MockFileProcessingService : IFileProcessingService
    {
        public static Task<byte[]> ExtractThumbnailAsync(string filePath)
        {
            return Task.FromResult(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 });
        }

        public Task<string> GenerateFileHashAsync(string filePath)
        {
            return Task.FromResult(Guid.NewGuid().ToString());
        }

        public Task<string> CalculateFileHashAsync(string filePath)
        {
            return GenerateFileHashAsync(filePath);
        }

        public static (List<string> Tags, string Title, string Circle, string Series) ParseFilename(string filePath)
        {
            return ([], Path.GetFileNameWithoutExtension(filePath), "", "");
        }

        public Task<MangaPage?> CreateMangaThumbnailAsync(Manga? mangaEntity)
        {
            return Task.FromResult<MangaPage?>(new MangaPage
            {
                MangaPageId = 1,
                MangaId = mangaEntity?.MangaId ?? 0,
                PageNumber = 1,
                PageImagePath = "test.jpg",
                ThumbnailImagePath = "thumbnail.jpg"
            });
        }

        public Task<MangaPage?> CreateThumbnailAsync(string? filePath)
        {
            return Task.FromResult<MangaPage?>(new MangaPage
            {
                MangaPageId = 1,
                MangaId = 0,
                PageNumber = 1,
                PageImagePath = "test.jpg",
                ThumbnailImagePath = "thumbnail.jpg"
            });
        }

        public Task<List<MangaPage>> CreateAllMangaThumbnailsAsync(Manga? mangaEntity)
        {
            var pages = new List<MangaPage>();
            for (int i = 0; i < 10; i++)
            {
                pages.Add(new MangaPage
                {
                    MangaPageId = i + 1,
                    MangaId = mangaEntity?.MangaId ?? 0,
                    PageNumber = i + 1,
                    PageImagePath = $"test_{i}.jpg",
                    ThumbnailImagePath = $"thumbnail_{i}.jpg"
                });
            }
            return Task.FromResult(pages);
        }

        public Task<string> SaveFileAsync(IFormFile file)
        {
            return Task.FromResult($"C:/test/uploads/{file.FileName}");
        }

        public Task<MangaPage?> CreateThumbnailFromContextAsync(ArchiveContext archiveContext)
        {
            return Task.FromResult<MangaPage?>(new MangaPage
            {
                MangaPageId = 1,
                MangaId = 0,
                PageNumber = 0,
                PageImagePath = "test.jpg",
                ThumbnailImagePath = "thumbnail.jpg"
            });
        }
    }

    public class MockFileProcessingHelper : IFileProcessingHelper
    {
        public string NormalizePath(string path) => path;
        public string SanitizeFilename(string filename) => filename;
    }

    public class MockDatabaseInitializer : IDatabaseInitializer
    {
        public Task InitializeDatabaseAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task MigrateDatabaseAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task SeedDatabaseAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<bool> NeedsMigrationAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<IEnumerable<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IEnumerable<string>>([]);
        }

        public Task<bool> CanConnectAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(true);
        }
    }

    public class TestDataGenerator
    {
        private readonly Random _random = new();

        public static void CreateTestZipWithImages(string zipPath, int imageCount)
        {
            using var fileStream = new FileStream(zipPath, FileMode.Create);
            using var archive = new ZipArchive(fileStream, ZipArchiveMode.Create);
            for (int i = 0; i < imageCount; i++)
            {
                var entry = archive.CreateEntry($"image_{i:000}.jpg");
                using var entryStream = entry.Open();
                // Create a simple test image (1x1 pixel)
                byte[] imageData = [0xFF, 0xD8, 0xFF, 0xE0]; // Simple JPEG header
                entryStream.Write(imageData, 0, imageData.Length);
            }
        }
    }

    // Custom logger implementation for detailed benchmark output
    public class DetailedConsoleLogger(ITestOutputHelper output) : BenchmarkDotNet.Loggers.ILogger
    {
        private readonly ITestOutputHelper _output = output;
        private readonly StringBuilder _buffer = new StringBuilder();
        private readonly LogLevel _minimumLevel = LogLevel.Warning; // Only log warnings and errors

        public string Id => "DetailedConsoleLogger";
        public int Priority => 0;

        public void Write(LogKind logKind, string text)
        {
            // Skip debug and info messages to reduce logging overhead
            if (ShouldSkipLogLevel(logKind))
                return;

            _buffer.Append(text);
            if (text.EndsWith(Environment.NewLine, StringComparison.Ordinal))
            {
                string line = _buffer.ToString().TrimEnd();
                Console.WriteLine(line);
                try
                {
                    _output.WriteLine(line);
                }
                catch
                {
                    // Ignore errors when writing to test output
                }
                _buffer.Clear();
            }
        }

        private bool ShouldSkipLogLevel(LogKind logKind)
        {
            // Map BenchmarkDotNet LogKind to Microsoft.Extensions.Logging.LogLevel
            switch (logKind)
            {
                case LogKind.Default:
                case LogKind.Info:
                case LogKind.Help:
                case LogKind.Hint:
                case LogKind.Statistic:
                    return _minimumLevel > LogLevel.Information;
                case LogKind.Error:
                    return _minimumLevel > LogLevel.Error;
                default:
                    return _minimumLevel > LogLevel.Debug;
            }
        }

        public void WriteLine() => Write(LogKind.Default, Environment.NewLine);

        public void WriteLine(LogKind logKind, string text) => Write(logKind, text + Environment.NewLine);

        public void Flush() { }
    }

    // Add a debug logger to capture more detailed information
    public class DebugLogger : BenchmarkDotNet.Loggers.ILogger
    {
        private readonly ITestOutputHelper _output;
        private readonly LogLevel _minimumLevel = LogLevel.Warning; // Only log warnings and errors

        public DebugLogger(ITestOutputHelper output)
        {
            _output = output;
        }

        public string Id => "DebugLogger";
        public int Priority => 100; // Higher priority than other loggers

        public void Write(LogKind logKind, string text)
        {
            // Skip debug and info messages to reduce logging overhead
            if (ShouldSkipLogLevel(logKind))
                return;

            try
            {
                _output.WriteLine($"[DEBUG] {logKind}: {text}");
                Console.WriteLine($"[DEBUG] {logKind}: {text}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in DebugLogger.Write: {ex.Message}");
            }
        }

        private bool ShouldSkipLogLevel(LogKind logKind)
        {
            // Map BenchmarkDotNet LogKind to Microsoft.Extensions.Logging.LogLevel
            switch (logKind)
            {
                case LogKind.Default:
                case LogKind.Info:
                case LogKind.Help:
                case LogKind.Hint:
                case LogKind.Statistic:
                    return _minimumLevel > LogLevel.Information;
                case LogKind.Error:
                    return _minimumLevel > LogLevel.Error;
                default:
                    return _minimumLevel > LogLevel.Debug;
            }
        }

        public void WriteLine() => Write(LogKind.Default, string.Empty);

        public void WriteLine(LogKind logKind, string text) => Write(logKind, text);

        public void Flush() { }
    }
}