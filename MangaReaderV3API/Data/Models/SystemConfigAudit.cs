using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace MangaReaderAPI.Data.Models;

[Index(nameof(Key), nameof(ChangedAt))]
public class SystemConfigAudit
{
    public long Id { get; set; }

    [Required]
    [MaxLength(100)]
    public string Key { get; set; } = string.Empty;

    public string? OldValue { get; set; }

    [Required]
    public string NewValue { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string ChangedBy { get; set; } = string.Empty;

    public DateTimeOffset ChangedAt { get; set; }

    [MaxLength(500)]
    public string? ChangeReason { get; set; }
}
