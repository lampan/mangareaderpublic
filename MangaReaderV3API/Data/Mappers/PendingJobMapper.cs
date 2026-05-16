using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Data.Mappers;

public static class PendingJobMapper
{
    public static PendingJobDto ToDto(this PendingJob pendingJob)
    {
        return new PendingJobDto
        {
            Id = pendingJob.Id,
            JobType = pendingJob.JobType,
            ReferenceId = pendingJob.ReferenceId,
            Status = pendingJob.Status,
            CreatedAt = pendingJob.CreatedAt,
            LastUpdated = pendingJob.LastUpdated,
            RetryCount = pendingJob.RetryCount
        };
    }

    public static List<PendingJobDto> ToDto(this IEnumerable<PendingJob> pendingJobs)
    {
        return pendingJobs.Select(x => x.ToDto()).ToList();
    }
}
