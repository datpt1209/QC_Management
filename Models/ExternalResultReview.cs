using System;

namespace QC_Management.Models;

/// <summary>Audit record for a reviewed EQA result that was not escalated to an error.</summary>
public class ExternalResultReview
{
    public int Id { get; set; }
    public int ExternalResultId { get; set; }
    public virtual ExternalResult ExternalResult { get; set; } = null!;
    public string Decision { get; set; } = "Đã đóng - Đạt";
    public string Comment { get; set; } = null!;
    public string? ReviewedBy { get; set; }
    public DateTime ReviewedAt { get; set; }
}
