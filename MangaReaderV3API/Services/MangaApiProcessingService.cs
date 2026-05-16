using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hangfire;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MangaReaderAPI.Services
{
    /// <summary>
    /// Service that processes manga for API metadata fetching
    /// </summary>
    public class MangaApiProcessingService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<MangaApiProcessingService> _logger;

        public MangaApiProcessingService(
            IServiceProvider serviceProvider,
            ILogger<MangaApiProcessingService> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        [AutomaticRetry(Attempts = 0)] // Don't retry immediately on failure, let the schedule handle it
        public Task ProcessUnprocessedMangaAsync(CancellationToken cancellationToken)
        {
            // Automatic API processing is currently disabled by user request.
            // This prevents unwanted external API calls during scanning/imports.
            _logger.LogDebug("Automatic API processing is disabled. Skipping.");
            return Task.CompletedTask;
        }

        private async Task ProcessSingleMangaAsync(Manga manga, IMangaApiMetadataService apiMetadataService)
        {
            _logger.LogInformation("Processing API metadata for manga: {Title} (ID: {MangaId})",
                manga.Title, manga.MangaId);

            // Fetch metadata from external APIs
            var apiMetadata = await apiMetadataService.FetchApiMetadataAsync(manga);

            if (apiMetadata == null)
            {
                 // Failure (e.g. rate limit, network error) - Log and exit without updating IsApiProcessed
                 _logger.LogWarning("Aborting metadata processing for {Title} due to API failure.", manga.Title);
                 return;
            }

            if (apiMetadata.Count > 0)
            {
                // Apply the metadata to the manga
                var success = await apiMetadataService.ApplyApiMetadataAsync(manga, apiMetadata, "auto-discovery");

                if (success)
                {
                    _logger.LogInformation("Successfully applied API metadata to manga: {Title}", manga.Title);
                }
                else
                {
                    _logger.LogWarning("Failed to apply API metadata to manga: {Title}", manga.Title);
                }
            }
            else
            {
                // No metadata found, mark as processed so we don't keep trying
                await apiMetadataService.MarkAsApiProcessedAsync(manga.MangaId, "auto-discovery", true, "No metadata found");
                _logger.LogDebug("No API metadata found for manga: {Title}", manga.Title);
            }
        }
    }
}