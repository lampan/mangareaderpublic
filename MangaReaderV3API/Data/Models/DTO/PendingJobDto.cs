namespace MangaReaderAPI.Data.Models.DTO;

public class PendingJobDto
{
    public long Id { get; set; }
    public string JobType { get; set; } = string.Empty;
    public string ReferenceId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastUpdated { get; set; }
    public int RetryCount { get; set; }
}
