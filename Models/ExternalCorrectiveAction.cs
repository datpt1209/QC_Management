using System;

namespace QC_Management.Models;

public class ExternalCorrectiveAction
{
    public int Id { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string ActionNumber => Id.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
    public int ExternalErrorId { get; set; }
    public virtual ExternalError ExternalError { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string? CreatedBy { get; set; }
    public string? RootCause { get; set; }
    public string? ImmediateCorrection { get; set; }
    public string? CorrectiveActionText { get; set; }
    public string? PreventiveAction { get; set; }
    public string? EffectivenessEvidence { get; set; }
    public string Status { get; set; } = "Đang xử lý";
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedBy { get; set; }
    public string ApprovalStatus { get; set; } = "Chưa gửi duyệt";
    public string? ReviewComment { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
}