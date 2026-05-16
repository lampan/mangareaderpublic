using MangaReaderAPI.Controllers;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Services.Interfaces
{
    public interface IJobHistoryService
    {
        Task<long> StartJobAsync(string jobName, string? jobId = null, string? jobType = null, string? referenceId = null, string? referenceName = null, string? details = null);
        Task CompleteJobAsync(long historyId, string? details = null, string? referenceName = null);
        Task FailJobAsync(long historyId, string errorMessage, string? details = null, string? referenceName = null);
        Task UpdateJobDetailsAsync(long historyId, string? status = null, string? details = null);
        Task<List<JobHistory>> GetJobHistoryAsync(int limit = 50);
        Task<PagedResult<JobHistory>> GetJobHistoryPagedAsync(JobHistoryFilterRequest request);
        Task<JobHistory?> GetLatestByJobTypeAsync(string jobType);
        Task<int> PurgeOldJobHistoryAsync(int daysToKeep = 90);
    }
}
