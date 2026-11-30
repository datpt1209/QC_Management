using System;
using System.Collections.Generic;

namespace QC_Management.Models;

public class ExternalError
{
    public int Id { get; set; }
    public int ExternalResultId { get; set; }
    public virtual ExternalResult ExternalResult { get; set; } = null!;
    public DateTime DetectedAt { get; set; } = DateTime.Now;
    public string? DetectedBy { get; set; }
    public string? ErrorType { get; set; }
    public string? Description { get; set; }
    public string Status { get; set; } = "Chờ xử lý";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public virtual ICollection<ExternalCorrectiveAction> CorrectiveActions { get; set; } = new List<ExternalCorrectiveAction>();
}