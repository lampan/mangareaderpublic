using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace MangaReaderAPI.Data.Models;

[Index(nameof(Key), IsUnique = true)]
[Index(nameof(Category))]
public class SystemConfig
{
    public int Id { get; set; }

    [Required]
    [MaxLength(100)]
    public string Key { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string Category { get; set; } = string.Empty;

    [Required]
    public string Value { get; set; } = string.Empty;

    [Required]
    [MaxLength(20)]
    public string DataType { get; set; } = "String"; // Int, Bool, String, Cron

    public string? DefaultValue { get; set; }

    [Required]
    [MaxLength(500)]
    public string Description { get; set; } = string.Empty;

    public bool RequiresRestart { get; set; }

    /// <summary>
    /// JSON validation rule, e.g. {"min":1,"max":200}
    /// </summary>
    [MaxLength(500)]
    public string? ValidationRule { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    [MaxLength(256)]
    public string? UpdatedBy { get; set; }
}
