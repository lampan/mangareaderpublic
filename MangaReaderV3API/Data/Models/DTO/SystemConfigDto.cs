namespace MangaReaderAPI.Data.Models.DTO;

public class SystemConfigDto
{
    public int Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string DataType { get; set; } = "String";
    public string? DefaultValue { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool RequiresRestart { get; set; }
    public string? ValidationRule { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

public class UpdateSystemConfigRequest
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string? ChangeReason { get; set; }
}

public class BatchUpdateSystemConfigRequest
{
    public List<UpdateSystemConfigRequest> Updates { get; set; } = [];
}

public class SystemConfigAuditDto
{
    public long Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string? OldValue { get; set; }
    public string NewValue { get; set; } = string.Empty;
    public string ChangedBy { get; set; } = string.Empty;
    public DateTimeOffset ChangedAt { get; set; }
    public string? ChangeReason { get; set; }
}
