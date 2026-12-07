using System;

namespace QC_Management.Models
{
    public class CorrectiveAction
    {
        public int Id { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public string ActionNumber => Id.ToString("D4");
        public string ApprovalStatus { get; set; } = "Chưa gửi duyệt";
        public DateTime? SubmittedAt { get; set; }
        public string? SubmittedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ReviewedAt { get; set; }
        public string? ReviewedBy { get; set; }
        public string? ReviewComment { get; set; }
        public string? EffectivenessEvidence { get; set; }

        // Required link to the internal error being addressed
        public int InternalErrorId { get; set; }
        public InternalError? InternalError { get; set; }

        // Optional link to a resolving Result (existing saved Result)
        public int? ResolvingResultId { get; set; }
        public Result? ResolvingResult { get; set; }

        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public string ResolvingResultDisplay => ResolvingResult?.Result1?.ToString("0.###")
            ?? (string.IsNullOrWhiteSpace(ResolvingResult?.TempResult) ? "Chưa có kết quả" : ResolvingResult.TempResult);

        public string? ActionDescription { get; set; }
        public string? ActionOwner { get; set; }
        public DateTime? ActionCompletedAt { get; set; }
        public string? Outcome { get; set; } // e.g. "Pass", "Fail", "Resolved"

        // Note: Reason moved to InternalError.Cause (root cause stored on InternalError).
        // CorrectiveAction no longer stores Reason.

        // New: preventive action description (phòng ngừa)
        public string? PreventiveAction { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? CreatedBy { get; set; }
    }
}