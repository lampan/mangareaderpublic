using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Services
{
    /// <summary>
    /// Service for fetching and applying external API metadata to manga
    /// </summary>
    public class MangaApiMetadataService : IMangaApiMetadataService
    {
        private readonly ILogger<MangaApiMetadataService> _logger;
        private readonly IMangaRepository _mangaRepository;
        private readonly HttpClient _httpClient;
        private readonly IMangaFileScanner _mangaFileScanner;
        private readonly IEnumerable<IMetadataProvider> _metadataProviders;
        private readonly ISystemConfigService _configService;
        private readonly bool _isTestEnvironment;

        public MangaApiMetadataService(
            ILogger<MangaApiMetadataService> logger,
            IMangaRepository mangaRepository,
            HttpClient httpClient,
            IMangaFileScanner mangaFileScanner,
            IEnumerable<IMetadataProvider> metadataProviders,
            ISystemConfigService configService,
            IConfiguration configuration)
        {
            _logger = logger;
            _mangaRepository = mangaRepository;
            _httpClient = httpClient;
            _mangaFileScanner = mangaFileScanner;
            _metadataProviders = metadataProviders;
            _configService = configService;
            _isTestEnvironment = configuration.GetValue<bool>("AppSettings:IsTestEnvironment");
        }

        /// <summary>
        /// Fetches metadata from external APIs for a manga
        /// </summary>
        /// <summary>
        /// Fetches metadata from external APIs for a manga
        /// </summary>
        public async Task<Dictionary<string, object>> FetchApiMetadataAsync(Manga manga)
        {
            _logger.LogInformation("Fetching API metadata for manga: {Title}", manga.Title);

            var metadata = new Dictionary<string, object>();

            try
            {
                if (!string.IsNullOrEmpty(manga.Title))
                {
                    var searchResults = await SearchMangaAsync(manga.Title);

                    // clear simple logic: pick the first high confidence match
                    var bestMatch = searchResults
                        .Where(r => r.Score > 0.8)
                        .OrderByDescending(r => r.Score)
                        .FirstOrDefault();

                    if (bestMatch != null)
                    {
                        // Convert result to dictionary for legacy compatibility
                        metadata = ConvertResultToDictionary(bestMatch);
                    }
                }

                _logger.LogInformation("Successfully fetched {Count} metadata fields for manga: {Title}",
                    metadata.Count, manga.Title);

                return metadata;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to fetch API metadata for manga: {Title}", manga.Title);
                // Return null to indicate failure, allowing caller to handle it appropriately (e.g. retry later)
                // instead of assuming "no data found"
                return null;
            }
        }

        public async Task<List<MangaMetadataResult>> SearchMangaAsync(string query)
        {
            _logger.LogInformation("Searching for manga metadata with query: {Query}", query);

            if (string.IsNullOrWhiteSpace(query))
                return [];

            if (_isTestEnvironment)
                return GetMockSearchResults(query);

            var results = new List<MangaMetadataResult>();

            foreach (var provider in _metadataProviders)
            {
                if (!_configService.GetValue(provider.EnabledConfigKey, false))
                    continue;

                try
                {
                    var providerResults = await provider.SearchAsync(query);
                    _logger.LogInformation("Provider {Provider} returned {Count} results for query '{Query}'.", provider.ProviderName, providerResults.Count, query);
                    foreach (var r in providerResults)
                    {
                        results.Add(new MangaMetadataResult
                        {
                            Id = r.SourceId ?? r.MatchedTitle,
                            Title = r.MatchedTitle,
                            OriginalTitle = r.MatchedTitle,
                            ImageUrl = r.CoverImageUrl,
                            Source = provider.ProviderName,
                            Score = r.Score,
                            Description = r.Description,
                            Url = r.SourceUrl,
                            Artists = r.Artists?.ToList(),
                            Characters = r.Characters?.ToList(),
                            Parodies = r.Parodies?.ToList(),
                            Circles = r.Circles?.ToList(),
                            Tags = r.Tags?.ToList(),
                            Language = r.Language,
                            PublishedOn = r.PublishedOn
                        });
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Provider {Provider} threw during search for '{Query}': {Message}", provider.ProviderName, query, ex.Message);
                }
            }

            return results.OrderByDescending(r => r.Score).ToList();
        }

        public async Task<bool> ApplyMetadataResultAsync(Manga manga, MangaMetadataResult result)
        {
            try
            {
                var metadata = ConvertResultToDictionary(result);
                return await ApplyApiMetadataAsync(manga, metadata, result.Source);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to apply metadata result for manga {Title}", manga.Title);
                return false;
            }
        }

        private static Dictionary<string, object> ConvertResultToDictionary(MangaMetadataResult result)
        {
            var dict = new Dictionary<string, object>();

            // Basic fields
            if (!string.IsNullOrEmpty(result.Description))
                dict["description"] = result.Description;

            // Map score to rating (0.0-1.0 to 0.0-10.0)
            dict["rating"] = result.Score * 10.0;

            // Extended fields
            if (result.Tags != null && result.Tags.Count > 0)
                dict["tags"] = result.Tags;

            if (result.Artists != null && result.Artists.Count > 0)
                dict["artists"] = result.Artists;

            if (result.Characters != null && result.Characters.Count > 0)
                dict["characters"] = result.Characters;

            if (result.Parodies != null && result.Parodies.Count > 0)
                dict["parodies"] = result.Parodies;

            if (result.Circles != null && result.Circles.Count > 0)
                dict["circles"] = result.Circles;

            if (!string.IsNullOrEmpty(result.Language))
                dict["language"] = result.Language;

            if (!string.IsNullOrEmpty(result.Category))
                dict["category"] = result.Category;

            if (result.PublishedOn.HasValue)
                dict["publication_date"] = result.PublishedOn.Value;

            if (!string.IsNullOrEmpty(result.Url))
                dict["source_url"] = result.Url;

            if (!string.IsNullOrEmpty(result.ImageUrl))
                dict["cover_image_url"] = result.ImageUrl;

            return dict;
        }

        /// <summary>
        /// Applies API metadata to a manga entity
        /// </summary>
        public async Task<bool> ApplyApiMetadataAsync(Manga manga, Dictionary<string, object> metadata, string apiSource)
        {
            try
            {
                _logger.LogInformation("Applying API metadata from {ApiSource} to manga: {Title}", apiSource, manga.Title);

                // Apply common API metadata fields
                if (metadata.TryGetValue("description", out var description) && description is string desc)
                {
                    manga.Description = desc;
                }

                if (metadata.TryGetValue("rating", out var rating))
                {
                    // Handle both integer and double rating values
                    if (rating is int intRating)
                    {
                        manga.Rating = intRating;
                    }
                    else if (rating is double doubleRating)
                    {
                        manga.Rating = (int?)Math.Round(doubleRating);
                    }
                }

                if (metadata.TryGetValue("publication_date", out var pubDate) && pubDate is DateTime publishDate)
                {
                    manga.PublicationDate = publishDate;
                }

                // Apply language
                if (metadata.TryGetValue("language", out var lang) && lang is string language && !string.IsNullOrEmpty(language))
                {
                    manga.Language = language;
                }

                // Apply source URL (provider-agnostic key; stored in ExternalUrl field for DB compatibility)
                if (metadata.TryGetValue("source_url", out var sourceUrl) && sourceUrl is string url && !string.IsNullOrEmpty(url))
                {
                    manga.ExternalUrl = url;
                }

                // Apply circles as publisher
                if (metadata.TryGetValue("circles", out var circles) && circles is List<string> circleList && circleList.Count > 0)
                {
                    manga.Publisher = string.Join(", ", circleList);
                }

                // Apply characters
                if (metadata.TryGetValue("characters", out var chars) && chars is List<string> characterList && characterList.Count > 0)
                {
                    manga.Characters = characterList;
                }

                // Apply parodies
                if (metadata.TryGetValue("parodies", out var parodiesObj) && parodiesObj is List<string> parodyList && parodyList.Count > 0)
                {
                    manga.Parodies = parodyList;
                }

                // Apply tags
                if (metadata.TryGetValue("tags", out var tags) && tags is List<string> tagList)
                {
                    foreach (var tagName in tagList)
                    {
                        AddApiTagToManga(manga, tagName);
                    }
                }

                // Apply artists as MangaArtist relationships
                if (metadata.TryGetValue("artists", out var artistsObj) && artistsObj is List<string> artistList)
                {
                    foreach (var artistName in artistList)
                    {
                        AddApiArtistToManga(manga, artistName);
                    }
                }

                // Mark as API processed
                manga.IsApiProcessed = true;
                manga.LastApiProcessed = DateTime.UtcNow;
                manga.ApiSource = apiSource;
                manga.ApiProcessingFailed = false;
                manga.ApiProcessingError = null;

                // Update in database
                await _mangaRepository.UpdateAsync(manga);

                _logger.LogInformation("Successfully applied API metadata from {ApiSource} to manga: {Title}",
                    apiSource, manga.Title);

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to apply API metadata from {ApiSource} to manga: {Title}",
                    apiSource, manga.Title);

                // Mark as failed
                await MarkAsApiProcessedAsync(manga.MangaId, apiSource, false, ex.Message);

                return false;
            }
        }

        /// <summary>
        /// Adds an artist from API source to manga
        /// </summary>
        private void AddApiArtistToManga(Manga manga, string artistName)
        {
            try
            {
                manga.MangaArtists ??= new List<MangaArtist>();

                // Check if manga already has this artist
                if (!manga.MangaArtists.Any(ma => ma.Artist?.Name != null &&
                    ma.Artist.Name.Equals(artistName, StringComparison.OrdinalIgnoreCase)))
                {
                    var artist = new Artist { Name = artistName };
                    manga.MangaArtists.Add(new MangaArtist
                    {
                        Artist = artist,
                        Manga = manga
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to add API artist {ArtistName} to manga {Title}", artistName, manga.Title);
            }
        }

        /// <summary>
        /// Gets unprocessed manga that need API metadata fetching
        /// </summary>
        public async Task<List<Manga>> GetUnprocessedMangaAsync(int limit = 10)
        {
            try
            {
                // Get manga that haven't been API processed or failed processing more than 24 hours ago
                var cutoffDate = DateTime.UtcNow.AddHours(-24);

                // Get all manga DTOs from repository
                var allMangaDto = await _mangaRepository.GetAllAsync();

                // Filter for unprocessed manga and convert to entities
                var unprocessedManga = allMangaDto
                    .Where(m => !m.IsApiProcessed ||
                               (m.ApiProcessingFailed && m.LastApiProcessed < cutoffDate))
                    .Take(limit)
                    .Select(dto => new Manga
                    {
                        MangaId = dto.MangaId,
                        Title = dto.Title,
                        Description = dto.Description,
                        FilePath = dto.FilePath,
                        FileHash = dto.FileHash,
                        ThumbnailPath = dto.ThumbnailPath,
                        FileSize = dto.FileSize,
                        TotalPages = dto.TotalPages,
                        ViewCount = dto.ViewCount,
                        SearchCount = dto.SearchCount,
                        Status = dto.Status,
                        Language = dto.Language,
                        DateAdded = dto.DateAdded,
                        DateUpdated = dto.DateUpdated,
                        LastViewed = dto.LastViewed,
                        LastSearched = dto.LastSearched,
                        Rating = dto.Rating,
                        Source = dto.Source,
                        SourceId = dto.SourceId,
                        SourceUrl = dto.SourceUrl,
                        URL = dto.URL,
                        ExternalUrl = dto.ExternalUrl,
                        Publisher = dto.Publisher,
                        Characters = dto.Characters,
                        Parodies = dto.Parodies,
                        Locations = dto.Locations,
                        PublicationDate = dto.PublicationDate,
                        IsApiProcessed = dto.IsApiProcessed,
                        LastApiProcessed = dto.LastApiProcessed,
                        ApiSource = dto.ApiSource,
                        ApiProcessingFailed = dto.ApiProcessingFailed,
                        ApiProcessingError = dto.ApiProcessingError
                    })
                    .ToList();

                _logger.LogDebug("Found {Count} unprocessed manga for API metadata fetching", unprocessedManga.Count);

                return unprocessedManga;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to get unprocessed manga for API processing");
                return new List<Manga>();
            }
        }

        /// <summary>
        /// Marks a manga as API processed
        /// </summary>
        public async Task MarkAsApiProcessedAsync(int mangaId, string apiSource, bool success, string? errorMessage = null)
        {
            try
            {
                var mangaDto = await _mangaRepository.GetByIdAsync(mangaId);
                if (mangaDto == null)
                {
                    _logger.LogWarning("Cannot mark API processing status - manga not found: {MangaId}", mangaId);
                    return;
                }

                // Convert DTO to entity for updating
                var manga = new Manga
                {
                    MangaId = mangaDto.MangaId,
                    Title = mangaDto.Title,
                    Description = mangaDto.Description,
                    FilePath = mangaDto.FilePath,
                    FileHash = mangaDto.FileHash,
                    ThumbnailPath = mangaDto.ThumbnailPath,
                    FileSize = mangaDto.FileSize,
                    TotalPages = mangaDto.TotalPages,
                    ViewCount = mangaDto.ViewCount,
                    SearchCount = mangaDto.SearchCount,
                    Status = mangaDto.Status,
                    Language = mangaDto.Language,
                    DateAdded = mangaDto.DateAdded,
                    DateUpdated = mangaDto.DateUpdated,
                    LastViewed = mangaDto.LastViewed,
                    LastSearched = mangaDto.LastSearched,
                    Rating = mangaDto.Rating,
                    Source = mangaDto.Source,
                    SourceId = mangaDto.SourceId,
                    SourceUrl = mangaDto.SourceUrl,
                    URL = mangaDto.URL,
                    ExternalUrl = mangaDto.ExternalUrl,
                    Publisher = mangaDto.Publisher,
                    Characters = mangaDto.Characters,
                    Parodies = mangaDto.Parodies,
                    Locations = mangaDto.Locations,
                    PublicationDate = mangaDto.PublicationDate,
                    IsApiProcessed = success,
                    LastApiProcessed = DateTime.UtcNow,
                    ApiSource = apiSource,
                    ApiProcessingFailed = !success,
                    ApiProcessingError = errorMessage
                };

                await _mangaRepository.UpdateAsync(manga);

                _logger.LogDebug("Marked manga {MangaId} as API processed: {Success} from {ApiSource}",
                    mangaId, success, apiSource);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to mark manga {MangaId} as API processed", mangaId);
            }
        }

        #region Private Helper Methods

        /// <summary>
        /// Searches for manga using external API
        /// </summary>
        private Task<List<Dictionary<string, object>>> SearchMangaApiAsync(string title)
        {
            // Placeholder for actual API implementation
            // You would implement calls to real manga APIs like:
            // - MyAnimeList API
            // - AniList API
            // - MangaDex API
            // - Kitsu API
            // etc.

            _logger.LogDebug("Searching for manga title: {Title} in external APIs", title);

            // Return empty results for now - implement actual API calls here
            return Task.FromResult(new List<Dictionary<string, object>>());
        }

        /// <summary>
        /// Fetches detailed metadata for a specific manga ID
        /// </summary>
        private Task<Dictionary<string, object>> FetchDetailedMetadataAsync(string apiId)
        {
            // Placeholder for actual API implementation
            _logger.LogDebug("Fetching detailed metadata for API ID: {ApiId}", apiId);

            // Return empty metadata for now - implement actual API calls here
            return Task.FromResult(new Dictionary<string, object>());
        }

        /// <summary>
        /// Adds a tag from API source to manga
        /// </summary>
        private void AddApiTagToManga(Manga manga, string tagName)
        {
            try
            {
                // Get existing tags for the manga
                manga.MangaTags ??= new List<MangaTag>();

                // Check if manga already has this tag
                if (!manga.MangaTags.Any(mt => mt.Tag?.TagName != null && mt.Tag.TagName.Equals(tagName, StringComparison.OrdinalIgnoreCase)))
                {
                    // Parse tag name for prefix (e.g. "female:prostitution" -> Prefix: "female", Name: "prostitution")
                    string? prefix = null;
                    string name = tagName;

                    if (tagName.Contains(':'))
                    {
                        var parts = tagName.Split(':', 2);
                        if (parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[0]) && !string.IsNullOrWhiteSpace(parts[1]))
                        {
                            prefix = parts[0].Trim();
                            name = parts[1].Trim();
                        }
                    }

                    // Create a new tag - the repository will handle getting or creating it
                    var tag = new Tag
                    {
                        TagName = name,
                        Prefix = prefix
                    };

                    manga.MangaTags.Add(new MangaTag
                    {
                        Tag = tag,
                        Manga = manga
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to add API tag {TagName} to manga {Title}", tagName, manga.Title);
            }
        }

        /// <summary>
        /// Returns mock search results for E2E testing
        /// </summary>
        private List<MangaMetadataResult> GetMockSearchResults(string query)
        {
            var results = new List<MangaMetadataResult>();

            if (query.Equals("NoMatch", StringComparison.OrdinalIgnoreCase))
            {
                // Return empty list for "NoMatch" query
                return results;
            }

            if (query.Contains("One Piece", StringComparison.OrdinalIgnoreCase))
            {
                results.Add(new MangaMetadataResult
                {
                    Id = "12345",
                    Title = "One Piece",
                    OriginalTitle = "ONE PIECE",
                    Source = "MockSource",
                    Score = 0.99,
                    Description = "Gold Roger was known as the 'Pirate King', the strongest and most infamous being to have sailed the Grand Line...",
                    ImageUrl = "https://cdn.myanimelist.net/images/manga/2/253146.jpg",
                    Url = "https://myanimelist.net/manga/13/One_Piece"
                });
            }
            else if (query.Contains("Naruto", StringComparison.OrdinalIgnoreCase))
            {
                results.Add(new MangaMetadataResult
                {
                    Id = "11",
                    Title = "Naruto",
                    Source = "MockSource",
                    Score = 0.98,
                    Description = "Naruto Uzumaki, a hyperactive and knuckleheaded ninja...",
                    ImageUrl = "https://cdn.myanimelist.net/images/manga/3/243.jpg"
                });
            }
            else
            {
                // Generic results for other queries
                results.Add(new MangaMetadataResult
                {
                    Id = "999",
                    Title = query,
                    Source = "MockSource",
                    Score = 0.85,
                    Description = $"Description for {query}. This is a mock result.",
                    ImageUrl = "https://via.placeholder.com/150"
                });

                results.Add(new MangaMetadataResult
                {
                    Id = "888",
                    Title = $"{query} (Alternate)",
                    Source = "MockSource",
                    Score = 0.60,
                    Description = $"Alternate description for {query}.",
                    ImageUrl = "https://via.placeholder.com/150"
                });
            }

            return results;
        }

        #endregion
    }
}