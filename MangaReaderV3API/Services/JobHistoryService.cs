using MangaReaderAPI.Controllers;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace MangaReaderAPI.Services
{
    public class JobHistoryService : IJobHistoryService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<JobHistoryService> _logger;

        public JobHistoryService(IServiceScopeFactory scopeFactory, ILogger<JobHistoryService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        public async Task<long> StartJobAsync(string jobName, string? jobId = null, string? jobType = null, string? referenceId = null, string? referenceName = null, string? details = null)
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var history = new JobHistory
            {
                JobName = jobName,
                JobId = jobId ?? Guid.NewGuid().ToString(),
                Status = "Started",
                StartedAt = DateTime.UtcNow,
                JobType = jobType,
                ReferenceId = referenceId,
                ReferenceName = referenceName,
                Details = details
            };

            context.JobHistory.Add(history);
            await context.SaveChangesAsync();

            return history.Id;
        }

        public async Task CompleteJobAsync(long historyId, string? details = null, string? referenceName = null)
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var history = await context.JobHistory.FindAsync(historyId);
            if (history != null)
            {
                history.Status = "Completed";
                history.CompletedAt = DateTime.UtcNow;
                history.DurationMs = (long)(history.CompletedAt.Value - history.StartedAt).TotalMilliseconds;
                if (!string.IsNullOrEmpty(details))
                    history.Details = details;
                if (!string.IsNullOrEmpty(referenceName))
                    history.ReferenceName = referenceName;
                await context.SaveChangesAsync();
            }
        }

        public async Task FailJobAsync(long historyId, string errorMessage, string? details = null, string? referenceName = null)
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var history = await context.JobHistory.FindAsync(historyId);
            if (history != null)
            {
                history.Status = "Failed";
                history.CompletedAt = DateTime.UtcNow;
                history.DurationMs = (long)(history.CompletedAt.Value - history.StartedAt).TotalMilliseconds;
                history.ErrorMessage = errorMessage;
                if (!string.IsNullOrEmpty(details))
                    history.Details = details;
                if (!string.IsNullOrEmpty(referenceName))
                    history.ReferenceName = referenceName;
                await context.SaveChangesAsync();
            }
        }

        public async Task UpdateJobDetailsAsync(long historyId, string? status = null, string? details = null)
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var history = await context.JobHistory.FindAsync(historyId);
            if (history != null)
            {
                if (!string.IsNullOrEmpty(status))
                {
                    history.Status = status;
                }
                if (!string.IsNullOrEmpty(details))
                {
                    history.Details = details;
                }
                await context.SaveChangesAsync();
            }
        }

        public async Task<List<JobHistory>> GetJobHistoryAsync(int limit = 50)
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            return await context.JobHistory
                .OrderByDescending(j => j.StartedAt)
                .Take(limit)
                .ToListAsync();
        }

        public async Task<PagedResult<JobHistory>> GetJobHistoryPagedAsync(JobHistoryFilterRequest request)
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var pageSize = Math.Clamp(request.PageSize, 1, 200);
            var pageNumber = Math.Max(request.PageNumber, 1);

            IQueryable<JobHistory> query = context.JobHistory;

            if (!string.IsNullOrWhiteSpace(request.Status))
                query = query.Where(j => j.Status == request.Status);

            if (!string.IsNullOrWhiteSpace(request.JobType))
                query = query.Where(j => j.JobType == request.JobType);

            if (!string.IsNullOrWhiteSpace(request.SearchText))
            {
                var search = request.SearchText.ToLower();
                query = query.Where(j =>
                    (j.ReferenceName != null && j.ReferenceName.ToLower().Contains(search)) ||
                    (j.Details != null && j.Details.ToLower().Contains(search)) ||
                    (j.JobId != null && j.JobId.ToLower().Contains(search)) ||
                    j.JobName.ToLower().Contains(search));
            }

            var totalCount = await query.CountAsync();

            query = request.SortBy?.ToLower() switch
            {
                "durationms" => request.Descending ? query.OrderByDescending(j => j.DurationMs) : query.OrderBy(j => j.DurationMs),
                "jobname" => request.Descending ? query.OrderByDescending(j => j.JobName) : query.OrderBy(j => j.JobName),
                "status" => request.Descending ? query.OrderByDescending(j => j.Status) : query.OrderBy(j => j.Status),
                _ => request.Descending ? query.OrderByDescending(j => j.StartedAt) : query.OrderBy(j => j.StartedAt)
            };

            var items = await query
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return new PagedResult<JobHistory>
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
            };
        }

        public async Task<JobHistory?> GetLatestByJobTypeAsync(string jobType)
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            return await context.JobHistory
                .Where(j => j.JobType == jobType)
                .OrderByDescending(j => j.StartedAt)
                .FirstOrDefaultAsync();
        }

        public async Task<int> PurgeOldJobHistoryAsync(int daysToKeep = 90)
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var cutoff = DateTime.UtcNow.AddDays(-daysToKeep);

            var count = await context.JobHistory
                .Where(j => j.StartedAt < cutoff)
                .ExecuteDeleteAsync();

            if (count > 0)
            {
                _logger.LogInformation("Purged {Count} job history entries older than {Days} days", count, daysToKeep);
            }

            return count;
        }
    }
}
