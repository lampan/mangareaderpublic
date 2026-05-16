using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.SignalR;
using MangaReaderAPI.Hubs;

namespace MangaReaderAPI.Services;

public class BackupService(
    IDbContextFactory<AppDbContext> contextFactory,
    IMangaRelationshipHandler relationshipHandler,
    IConfiguration configuration,
    ILogger<BackupService> logger,
    IHubContext<NotificationHub> hubContext) : IBackupService
{
    private static readonly SemaphoreSlim _operationLock = new(1, 1);
    private static readonly JsonWriterOptions IndentedWriterOptions = new() { Indented = true };
    private static readonly JsonSerializerOptions DefaultJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    private const int BatchSize = 1000; // Moved to class level for consistency, original was 1000

    public async Task<string> CreateBackupAsync()
    {
        if (!await _operationLock.WaitAsync(TimeSpan.Zero))
            throw new InvalidOperationException("Another backup or restore operation is already in progress");
        try
        {
        logger.LogInformation("Starting backup creation...");
        await hubContext.Clients.All.SendAsync("BackupProgress", 0, "Starting backup creation...");

        var backupDirectory = configuration.GetValue<string>("BackupSettings:Directory") ?? "Backups";
        Directory.CreateDirectory(backupDirectory);

        var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        var backupFileName = $"manga_backup_{timestamp}.json";
        var backupFilePath = Path.Combine(backupDirectory, backupFileName);

        await using var fileStream = File.Create(backupFilePath);
        await using var writer = new Utf8JsonWriter(fileStream, IndentedWriterOptions);

        writer.WriteStartObject();
        writer.WriteString("Version", "2.0");
        writer.WriteString("ExportedAt", DateTimeOffset.UtcNow);

        // Serialize Categories first (small dataset, can fetch all)
        await hubContext.Clients.All.SendAsync("BackupProgress", 5, "Exporting categories...");
        await using var context = await contextFactory.CreateDbContextAsync();
        var categories = await context.Categories.AsNoTracking().ToListAsync();

        writer.WriteStartArray("Categories");
        foreach (var category in categories)
        {
            JsonSerializer.Serialize(writer, new CategoryBackupDto
            {
                CategoryName = category.CategoryName,
                Description = category.Description
            }, DefaultJsonOptions);
        }
        writer.WriteEndArray();

        writer.WriteStartArray("Mangas");

        // Batched processing for Mangas to avoid OOM
        var lastMangaId = 0;
        const int BATCH_SIZE = 1000;
        bool hasMore = true;
        var mangaCount = 0;
        var totalManga = await context.Mangas.CountAsync();

        while (hasMore)
        {
            // Create a new context per batch to avoid tracking overhead/leaks
            await using var batchContext = await contextFactory.CreateDbContextAsync();

            var batch = await batchContext.Mangas
                .Where(m => m.MangaId > lastMangaId)
                .OrderBy(m => m.MangaId)
                .Take(BATCH_SIZE)
                .Include(m => m.MangaTags).ThenInclude(mt => mt.Tag)
                .Include(m => m.MangaAuthors).ThenInclude(ma => ma.Author)
                .Include(m => m.MangaArtists).ThenInclude(ma => ma.Artist)
                .Include(m => m.MangaEvents).ThenInclude(me => me.Event)
                .Include(m => m.MangaGroups).ThenInclude(mg => mg.Group)
                .Include(m => m.MangaSeries).ThenInclude(ms => ms.Series)
                .Include(m => m.MangaMagazines).ThenInclude(mm => mm.Magazine)
                .Include(m => m.MangaCharacters).ThenInclude(mc => mc.Character)
                .Include(m => m.Category)
                .AsSplitQuery() // Important for avoiding cartesian explosion with many includes
                .AsNoTracking()
                .ToListAsync();

            if (batch.Count == 0)
            {
                hasMore = false;
                break;
            }

            foreach (var m in batch)
            {
                var dto = new MangaBackupDto
                {
                    Title = m.Title,
                    Description = m.Description,
                    Publisher = m.Publisher,
                    Parodies = m.Parodies,
                    PublicationDate = m.PublicationDate,
                    FilePath = m.FilePath,
                    FileHash = m.FileHash,
                    FileSize = m.FileSize,
                    DateAdded = m.DateAdded,
                    DateUpdated = m.DateUpdated,
                    DateRead = m.DateRead,
                    Status = m.Status,
                    Source = m.Source,
                    SourceUrl = m.SourceUrl,
                    URL = m.URL,
                    TotalPages = m.TotalPages,
                    ExternalUrl = m.ExternalUrl,
                    Language = m.Language,
                    Locations = m.Locations,
                    ViewCount = m.ViewCount,
                    CategoryName = m.Category?.CategoryName,
                    Tags = m.MangaTags.Select(mt => new TagBackupDto { Name = mt.Tag?.TagName, Prefix = mt.Tag?.Prefix }).ToList(),
                    Authors = m.MangaAuthors.Select(ma => ma.Author?.Name).Where(n => n != null).ToList()!,
                    Artists = m.MangaArtists.Select(ma => ma.Artist?.Name).Where(n => n != null).ToList()!,
                    Groups = m.MangaGroups.Select(mg => mg.Group?.Name).Where(n => n != null).ToList()!,
                    Series = m.MangaSeries.Select(ms => ms.Series?.Name).Where(n => n != null).ToList()!,
                    Events = m.MangaEvents.Select(me => me.Event?.Name).Where(n => n != null).ToList()!,
                    Magazines = m.MangaMagazines.Select(mm => mm.Magazine?.Name).Where(n => n != null).ToList()!,
                    Characters = m.MangaCharacters.Select(mc => mc.Character?.Name).Where(n => n != null).ToList()!
                };

                JsonSerializer.Serialize(writer, dto, DefaultJsonOptions);
                lastMangaId = m.MangaId;
                mangaCount++;
            }

            var percent = totalManga > 0 ? 5 + (int)((double)mangaCount / totalManga * 90) : 100;
            await hubContext.Clients.All.SendAsync("BackupProgress", percent, $"Exporting manga... ({mangaCount}/{totalManga})");
            logger.LogInformation("Backed up {Count} manga...", mangaCount);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();

        await hubContext.Clients.All.SendAsync("BackupProgress", 100, "Backup creation complete!");
        logger.LogInformation("Backup created successfully at: {BackupFilePath} with {MangaCount} mangas",
            backupFilePath, mangaCount);

        return backupFilePath;
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public async Task<BackupResult> RestoreBackupAsync(string filePath)
    {
        logger.LogInformation("Starting restore from backup file: {FilePath}", filePath);

        if (!File.Exists(filePath))
        {
            return new BackupResult
            {
                Success = false,
                Message = $"Backup file not found: {filePath}"
            };
        }

        const long MaxBackupFileSize = 500 * 1024 * 1024; // 500MB
        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Length > MaxBackupFileSize)
        {
            return new BackupResult
            {
                Success = false,
                Message = $"Backup file exceeds maximum size of {MaxBackupFileSize / (1024 * 1024)}MB"
            };
        }

        if (!await _operationLock.WaitAsync(TimeSpan.Zero))
            throw new InvalidOperationException("Another backup or restore operation is already in progress");
        try
        {
            await using var stream = File.OpenRead(filePath);

            // We use Utf8JsonReader to traverse the JSON structure
            // effectively finding keys "Categories" and "Mangas" manually
            // and streaming the content.

            // Since deserializing the whole stream with Utf8JsonReader is complex, 
            // we will use specific lookups or JsonDocument for small parts (Categories)
            // and streaming logic for the array.

            // However, System.Text.Json doesn't have a simple "Stream this array" method without
            // lower-level code. For simplicity and robustness with standard .NET, let's use:
            // JsonSerializer.DeserializeAsyncEnumerable<MangaBackupDto> 
            // BUT that only works if the root is an array. Ours is an object { ..., "Mangas": [] }.
            // So we need to advance the stream to the start of "Mangas" array.

            // Alternative: Using System.Text.Json.Nodes or low level Reader.
            // Let's go with Utf8JsonReader loop.

            // Re-creating the buffer/logic for hybrid approach:

            await using var context = await contextFactory.CreateDbContextAsync();
            var processedCount = 0;
            var skippedCount = 0;
            var errors = new List<string>();

            // Setup category lookup
            var categoryMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            // For checking existing files efficiently, load all file paths into memory (HashSet)
            // 200k paths is about ~20-30MB of RAM, which is acceptable
            var existingFilePaths = await context.Mangas
                .AsNoTracking()
                .Select(m => m.FilePath)
                .Where(p => p != null)
                .ToHashSetAsync();

            using var doc = await JsonDocument.ParseAsync(stream);
            var root = doc.RootElement;

            // Validate backup JSON structure
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new BackupResult { Success = false, Message = "Invalid backup format: root must be a JSON object" };
            }

            // 1. Restore Categories
            if (root.TryGetProperty("Categories", out var categoriesElement) && categoriesElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var catEl in categoriesElement.EnumerateArray())
                {
                    var catDto = catEl.Deserialize<CategoryBackupDto>(DefaultJsonOptions);
                    if (catDto == null || string.IsNullOrEmpty(catDto.CategoryName)) continue;

                    var existing = await context.Categories
                         .FirstOrDefaultAsync(c => c.CategoryName == catDto.CategoryName);

                    if (existing == null)
                    {
                        var category = new Category { CategoryName = catDto.CategoryName, Description = catDto.Description };
                        context.Categories.Add(category);
                        await context.SaveChangesAsync();
                        categoryMap[catDto.CategoryName] = category.CategoryId;
                    }
                    else
                    {
                        categoryMap[catDto.CategoryName] = existing.CategoryId;
                    }
                }
            }

            // 2. Restore Mangas (Batched)
            if (root.TryGetProperty("Mangas", out var mangasElement) && mangasElement.ValueKind == JsonValueKind.Array)
            {
                const int BATCH_SIZE = 100;
                var currentBatch = new List<(Manga Manga, MangaRelations Relations)>();
                var totalMangas = mangasElement.GetArrayLength();
                var currentMangaIndex = 0;

                await hubContext.Clients.All.SendAsync("BackupProgress", 0, $"Restoring {totalMangas} manga...");

                foreach (var mangaEl in mangasElement.EnumerateArray())
                {
                    currentMangaIndex++;
                    try
                    {
                        var mangaDto = mangaEl.Deserialize<MangaBackupDto>(DefaultJsonOptions);
                        if (mangaDto == null) continue;

                        // Check existence
                        if (mangaDto.FilePath != null && existingFilePaths.Contains(mangaDto.FilePath))
                        {
                            skippedCount++;
                            continue;
                        }

                        var manga = new Manga
                        {
                            Title = mangaDto.Title,
                            Description = mangaDto.Description,
                            Publisher = mangaDto.Publisher,
                            Parodies = mangaDto.Parodies,
                            PublicationDate = mangaDto.PublicationDate,
                            FilePath = mangaDto.FilePath,
                            FileHash = mangaDto.FileHash,
                            FileSize = mangaDto.FileSize,
                            DateAdded = mangaDto.DateAdded ?? DateTimeOffset.UtcNow,
                            DateUpdated = mangaDto.DateUpdated,
                            DateRead = mangaDto.DateRead,
                            Status = mangaDto.Status ?? "pending",
                            Source = mangaDto.Source,
                            SourceUrl = mangaDto.SourceUrl,
                            URL = mangaDto.URL,
                            TotalPages = mangaDto.TotalPages,
                            ExternalUrl = mangaDto.ExternalUrl,
                            Language = mangaDto.Language,
                            Locations = mangaDto.Locations,
                            ViewCount = mangaDto.ViewCount,
                            CreatedAt = DateTimeOffset.UtcNow,
                            LastModified = DateTimeOffset.UtcNow
                        };

                        if (!string.IsNullOrEmpty(mangaDto.CategoryName) && categoryMap.TryGetValue(mangaDto.CategoryName, out var catId))
                        {
                            manga.CategoryId = catId;
                        }

                        var relations = BuildRelationsFromDto(mangaDto);
                        currentBatch.Add((manga, relations));

                        if (currentBatch.Count >= BATCH_SIZE)
                        {
                            await ProcessRestoreBatchAsync(context, [.. currentBatch], errors);
                            processedCount += currentBatch.Count;
                            currentBatch.Clear();

                            // Detach entities to keep context clean
                            context.ChangeTracker.Clear();

                            // Send progress update
                            var percent = (int)((double)currentMangaIndex / totalMangas * 100);
                            await hubContext.Clients.All.SendAsync("BackupProgress", percent, $"Restored {processedCount}/{totalMangas} manga...");
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"Error deserializing/staging manga: {ex.Message}");
                    }
                }

                // Process remaining
                if (currentBatch.Count > 0)
                {
                    await ProcessRestoreBatchAsync(context, [.. currentBatch], errors);
                    processedCount += currentBatch.Count;
                    context.ChangeTracker.Clear();
                }
            }

            await hubContext.Clients.All.SendAsync("BackupProgress", 100, "Restore completed!");

            return new BackupResult
            {
                Success = true,
                Message = $"Restore completed. Processed: {processedCount}, Skipped: {skippedCount}, Errors: {errors.Count}",
                ProcessedCount = processedCount,
                SkippedCount = skippedCount,
                ErrorCount = errors.Count,
                Errors = errors
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error restoring from backup file: {FilePath}", filePath);
            return new BackupResult
            {
                Success = false,
                Message = $"Error restoring backup: {ex.Message}"
            };
        }
        finally
        {
            _operationLock.Release();
        }
    }

    private async Task ProcessRestoreBatchAsync(AppDbContext context, List<(Manga Manga, MangaRelations Relations)> batch, List<string> errors)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            // 1. Bulk Insert Mangas
            context.Mangas.AddRange(batch.Select(b => b.Manga));
            await context.SaveChangesAsync();

            // 2. Bulk Process Relationships
            await relationshipHandler.ProcessBulkRelationshipsAsync(batch);

            await transaction.CommitAsync();
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            var msg = $"Batch processing failed: {ex.Message}";
            errors.Add(msg);
            logger.LogError(ex, "Error processing backup batch of {Count} items", batch.Count);
        }
    }

    public async Task<BackupResult> ImportFromOldBackupAsync(string filePath)
    {
        logger.LogInformation("Starting import from old backup file: {FilePath}", filePath);

        if (!File.Exists(filePath))
        {
            return new BackupResult
            {
                Success = false,
                Message = $"Backup file not found: {filePath}"
            };
        }

        var processedCount = 0;
        var skippedCount = 0;
        var errorCount = 0;
        var errors = new List<string>();

        if (!await _operationLock.WaitAsync(TimeSpan.Zero))
            throw new InvalidOperationException("Another backup or restore operation is already in progress");
        try
        {
            await using var context = await contextFactory.CreateDbContextAsync();

            // Build a lookup of existing manga by filename WITHOUT extension for matching
            // Database files have extensions (.zip, .cbz), backup filenames don't
            var existingMangaByFilename = await context.Mangas
                .AsNoTracking()
                .Select(m => new { m.MangaId, m.FilePath })
                .ToListAsync();

            var filenameLookup = existingMangaByFilename
                .Where(m => !string.IsNullOrEmpty(m.FilePath))
                .GroupBy(m => Path.GetFileNameWithoutExtension(m.FilePath!), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.First().MangaId, // If duplicate filenames exist, take the first one
                    StringComparer.OrdinalIgnoreCase);

            // Stream the JSON to avoid loading entire 20MB+ file into memory
            await using var stream = File.OpenRead(filePath);

            // Parse as wrapper object with "archives" array
            using var jsonDoc = await JsonDocument.ParseAsync(stream);

            if (!jsonDoc.RootElement.TryGetProperty("archives", out var archivesElement) ||
                archivesElement.ValueKind != JsonValueKind.Array)
            {
                logger.LogWarning("No 'archives' array found in the old backup file.");
                return new BackupResult
                {
                    Success = false,
                    Message = "Invalid backup format: 'archives' array not found."
                };
            }

            var archiveItems = archivesElement.EnumerateArray();
            var batch = new List<(Manga Manga, MangaRelations Relations)>();
            const int batchSize = 100;

            foreach (var entryElement in archiveItems)
            {
                try
                {
                    var entry = JsonSerializer.Deserialize<OldBackupEntry>(entryElement.GetRawText(), DefaultJsonOptions);
                    if (entry == null || string.IsNullOrEmpty(entry.Filename))
                    {
                        skippedCount++;
                        continue;
                    }

                    // Try to find matching manga by filename (backup has no extension)
                    if (!filenameLookup.TryGetValue(entry.Filename, out var mangaId))
                    {
                        skippedCount++;
                        continue;
                    }

                    // Get the manga entity (tracked by context)
                    var manga = await context.Mangas.FindAsync(mangaId);
                    if (manga == null)
                    {
                        skippedCount++;
                        continue;
                    }

                    // Parse tags and create relations
                    var parsedData = ParseOldBackupTags(entry.Tags);

                    // Update title if not already set
                    if (string.IsNullOrEmpty(manga.Title) && !string.IsNullOrEmpty(entry.Title))
                    {
                        manga.Title = entry.Title;
                    }

                    // Update language if parsed
                    if (string.IsNullOrEmpty(manga.Language) && !string.IsNullOrEmpty(parsedData.Language))
                    {
                        manga.Language = parsedData.Language;
                    }

                    // Update date added from Unix timestamp - prefer backup date if available
                    if (parsedData.DateAdded.HasValue)
                    {
                        manga.DateAdded = parsedData.DateAdded;
                    }

                    // Update parodies
                    if (parsedData.Parodies.Count > 0 && (manga.Parodies == null || manga.Parodies.Count == 0))
                    {
                        manga.Parodies = parsedData.Parodies;
                    }

                    // Update source URL
                    if (!string.IsNullOrEmpty(parsedData.SourceUrl) && string.IsNullOrEmpty(manga.SourceUrl))
                    {
                        manga.SourceUrl = parsedData.SourceUrl;
                    }

                    // Add to batch for relationship processing
                    batch.Add((manga, parsedData.Relations));
                    processedCount++;

                    if (batch.Count >= batchSize)
                    {
                        await ProcessImportBatchAsync(context, relationshipHandler, [.. batch]);
                        logger.LogInformation("Imported {Count} entries from old backup...", processedCount);
                        batch.Clear();

                        // Keep memory low
                        context.ChangeTracker.Clear();
                    }
                }
                catch (Exception ex)
                {
                    errorCount++;
                    var errorMsg = $"Error processing entry: {ex.Message}";
                    if (errors.Count < 50) errors.Add(errorMsg);
                    logger.LogError(ex, "Error processing old backup entry");
                }
            }

            // Process final batch
            if (batch.Count > 0)
            {
                await ProcessImportBatchAsync(context, relationshipHandler, [.. batch]);
                batch.Clear();
            }

            logger.LogInformation("Old backup import completed. Processed: {Processed}, Skipped: {Skipped}, Errors: {Errors}",
                processedCount, skippedCount, errorCount);

            return new BackupResult
            {
                Success = true,
                Message = $"Import completed. Processed: {processedCount}, Skipped: {skippedCount}, Errors: {errorCount}",
                ProcessedCount = processedCount,
                SkippedCount = skippedCount,
                ErrorCount = errorCount,
                Errors = errors
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error importing from old backup file: {FilePath}", filePath);
            return new BackupResult
            {
                Success = false,
                Message = $"Error importing old backup: {ex.Message}"
            };
        }
        finally
        {
            _operationLock.Release();
        }
    }

    private static async Task ProcessImportBatchAsync(AppDbContext context, IMangaRelationshipHandler relationshipHandler, List<(Manga Manga, MangaRelations Relations)> batch)
    {
        // Save changes for the main manga entities first
        await context.SaveChangesAsync();

        // Process bulk relationships for the batch
        await relationshipHandler.ProcessBulkRelationshipsAsync(batch);
    }

    private static ParsedOldBackupData ParseOldBackupTags(string? tags)
    {
        var result = new ParsedOldBackupData();

        if (string.IsNullOrEmpty(tags)) return result;

        // Tags are comma-separated key:value pairs or single values
        // Example: date_added:1622323892,series:fate grand order,romance,fantasy
        var tagParts = tags.Split(',', StringSplitOptions.RemoveEmptyEntries);

        foreach (var part in tagParts)
        {
            var colonIndex = part.IndexOf(':');
            string key;
            string value;

            if (colonIndex > 0)
            {
                key = part[..colonIndex].Trim().ToLowerInvariant();
                value = part[(colonIndex + 1)..].Trim();
            }
            else
            {
                // No prefix found, treat as generic tag with prefix "other"
                key = "other";
                value = part.Trim();
            }

            // Unescape forward slashes
            value = value.Replace("\\/", "/");

            if (string.IsNullOrEmpty(value)) continue;

            switch (key)
            {
                case "date_added":
                    if (long.TryParse(value, out var unixTimestamp))
                    {
                        result.DateAdded = DateTimeOffset.FromUnixTimeSeconds(unixTimestamp);
                    }
                    break;

                case "artist":
                    result.Relations.MangaArtists ??= [];
                    result.Relations.MangaArtists.Add(new MangaArtist
                    {
                        Artist = new Artist { Name = value }
                    });
                    break;

                case "author":
                    result.Relations.MangaAuthors ??= [];
                    result.Relations.MangaAuthors.Add(new MangaAuthor
                    {
                        Author = new Author { Name = value }
                    });
                    break;

                case "character":
                    result.Relations.MangaCharacters ??= [];
                    result.Relations.MangaCharacters.Add(new MangaCharacter
                    {
                        Character = new Character { Name = value }
                    });
                    break;

                case "group":
                    result.Relations.MangaGroups ??= [];
                    result.Relations.MangaGroups.Add(new MangaGroup
                    {
                        Group = new Group { Name = value }
                    });
                    break;

                case "series":
                    result.Relations.MangaSeries ??= [];
                    result.Relations.MangaSeries.Add(new MangaSeries
                    {
                        Series = new Series { Name = value }
                    });
                    break;

                case "parody":
                    result.Parodies.Add(value);
                    // Also add as series since parody often relates to a series
                    result.Relations.MangaSeries ??= [];
                    if (!result.Relations.MangaSeries.Any(ms =>
                        ms.Series?.Name?.Equals(value, StringComparison.OrdinalIgnoreCase) == true))
                    {
                        result.Relations.MangaSeries.Add(new MangaSeries
                        {
                            Series = new Series { Name = value }
                        });
                    }
                    break;

                case "event":
                    result.Relations.MangaEvents ??= [];
                    result.Relations.MangaEvents.Add(new MangaEvent
                    {
                        Event = new Event { Name = value }
                    });
                    break;

                case "magazine":
                    result.Relations.MangaMagazines ??= [];
                    result.Relations.MangaMagazines.Add(new MangaMagazine
                    {
                        Magazine = new Magazine { Name = value }
                    });
                    break;

                case "language":
                    // Take first language found (skip "translated" as it's not a language)
                    if (string.IsNullOrEmpty(result.Language) &&
                        !value.Equals("translated", StringComparison.OrdinalIgnoreCase))
                    {
                        result.Language = value;
                    }
                    break;

                case "category":
                    result.Category = value;
                    break;

                case "source":
                    if (string.IsNullOrEmpty(result.SourceUrl))
                    {
                        result.SourceUrl = value.StartsWith("http") ? value : $"https://{value}";
                    }
                    break;

                default:
                    // Add as generic tag with the key as prefix
                    result.Relations.MangaTags ??= [];
                    result.Relations.MangaTags.Add(new MangaTag
                    {
                        Tag = new Tag { TagName = value, Prefix = key }
                    });
                    break;
            }
        }

        return result;
    }

    private static MangaRelations BuildRelationsFromDto(MangaBackupDto dto)
    {
        var relations = new MangaRelations
        {
            MangaTags = dto.Tags?.Select(t => new MangaTag
            {
                Tag = new Tag { TagName = t.Name, Prefix = t.Prefix }
            }).ToList(),
            MangaAuthors = dto.Authors?.Select(a => new MangaAuthor
            {
                Author = new Author { Name = a }
            }).ToList(),
            MangaArtists = dto.Artists?.Select(a => new MangaArtist
            {
                Artist = new Artist { Name = a }
            }).ToList(),
            MangaGroups = dto.Groups?.Select(g => new MangaGroup
            {
                Group = new Group { Name = g }
            }).ToList(),
            MangaSeries = dto.Series?.Select(s => new MangaSeries
            {
                Series = new Series { Name = s }
            }).ToList(),
            MangaEvents = dto.Events?.Select(e => new MangaEvent
            {
                Event = new Event { Name = e }
            }).ToList(),
            MangaMagazines = dto.Magazines?.Select(m => new MangaMagazine
            {
                Magazine = new Magazine { Name = m }
            }).ToList(),
            MangaCharacters = dto.Characters?.Select(c => new MangaCharacter
            {
                Character = new Character { Name = c }
            }).ToList()
        };

        return relations;
    }

    // DTOs for backup serialization
    private class ParsedOldBackupData
    {
        public DateTimeOffset? DateAdded { get; set; }
        public string? Language { get; set; }
        public string? Category { get; set; }
        public string? SourceUrl { get; set; }
        public List<string> Parodies { get; } = [];
        public MangaRelations Relations { get; } = new();
    }
}

// Old backup format wrapper (top-level object)
public class OldBackupWrapper
{
    [JsonPropertyName("archives")]
    public List<OldBackupEntry>? Archives { get; set; }
}

// Old backup format entry
public class OldBackupEntry
{
    [JsonPropertyName("arcid")]
    public string? ArcId { get; set; }

    [JsonPropertyName("filename")]
    public string? Filename { get; set; }

    [JsonPropertyName("tags")]
    public string? Tags { get; set; }

    [JsonPropertyName("thumbhash")]
    public string? ThumbHash { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }
}

// Current backup format DTOs
public class BackupData
{
    public DateTimeOffset ExportedAt { get; set; }
    public string Version { get; set; } = "2.0";
    public List<MangaBackupDto> Mangas { get; set; } = [];
    public List<CategoryBackupDto> Categories { get; set; } = [];
}

public class MangaBackupDto
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? Publisher { get; set; }
    public List<string>? Parodies { get; set; }
    public DateTimeOffset? PublicationDate { get; set; }
    public string? FilePath { get; set; }
    public string? FileHash { get; set; }
    public long FileSize { get; set; }
    public DateTimeOffset? DateAdded { get; set; }
    public DateTimeOffset? DateUpdated { get; set; }
    public DateTimeOffset? DateRead { get; set; }
    public string? Status { get; set; }
    public string? Source { get; set; }
    public string? SourceUrl { get; set; }
    public string? URL { get; set; }
    public int? TotalPages { get; set; }
    public string? ExternalUrl { get; set; }
    public string? Language { get; set; }
    public List<string>? Locations { get; set; }
    public int ViewCount { get; set; }
    public string? CategoryName { get; set; }
    public List<TagBackupDto> Tags { get; set; } = [];
    public List<string> Authors { get; set; } = [];
    public List<string> Artists { get; set; } = [];
    public List<string> Groups { get; set; } = [];
    public List<string> Series { get; set; } = [];
    public List<string> Events { get; set; } = [];
    public List<string> Magazines { get; set; } = [];
    public List<string> Characters { get; set; } = [];
}

public class TagBackupDto
{
    public string? Name { get; set; }
    public string? Prefix { get; set; }
}

public class CategoryBackupDto
{
    public string? CategoryName { get; set; }
    public string? Description { get; set; }
}
