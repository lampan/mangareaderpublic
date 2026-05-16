using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace MangaReaderAPI.Data.Models
{
    [Index(nameof(JobType), nameof(ReferenceId), IsUnique = true)]
    [Index(nameof(Status))]
    [Index(nameof(CreatedAt))]
    public class PendingJob
    {
        public long Id { get; set; }

        [Required]
        [MaxLength(100)]
        public string JobType { get; set; } = string.Empty;

        [Required]
        [MaxLength(500)]
        public string ReferenceId { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string Status { get; set; } = "Queued"; // Queued, Running, Stale

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset LastUpdated { get; set; } = DateTimeOffset.UtcNow;

        public int RetryCount { get; set; }

        [System.ComponentModel.DataAnnotations.Schema.Column("xmin")]
        [ConcurrencyCheck]
        public uint Version { get; set; }
    }
}
