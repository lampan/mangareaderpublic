using System.ComponentModel.DataAnnotations;

namespace MangaReaderAPI.Data.Models
{
    public class JobHistory
    {
        public long Id { get; set; }

        [Required]
        [MaxLength(100)]
        public string JobName { get; set; } = string.Empty;

        [Required]
        [MaxLength(20)]
        public string Status { get; set; } = string.Empty;

        public DateTime StartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public long? DurationMs { get; set; }

        public string? ErrorMessage { get; set; }
        public string? JobId { get; set; } // Correlation ID

        // New context fields
        [MaxLength(100)]
        public string? JobType { get; set; } // e.g., "ProcessMangaFile"

        [MaxLength(2000)]
        public string? ReferenceId { get; set; } // e.g., MangaId

        [MaxLength(255)]
        public string? ReferenceName { get; set; } // e.g., Manga Title

        public string? Details { get; set; } // JSON or text details
    }
}
