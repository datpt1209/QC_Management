
using System;
using System.Collections.Generic;

namespace QC_Management.Models;

public class ExternalRound
{
    public int Id { get; set; }

    // Chương trình ngoại kiểm cha
    public int ExternalProgramId { get; set; }
    public virtual ExternalProgram ExternalProgram { get; set; } = null!;

    // Mã đợt: VEQAS-2026-01, Round 01...
    public string RoundCode { get; set; } = null!;

    // Tên hiển thị
    public string? RoundName { get; set; }

    // Kỳ kế hoạch có thể khác tháng/năm của hạn gửi (ví dụ đợt chuyển năm).
    public int? PlanYear { get; set; }
    public int? PlanMonth { get; set; }
    public DateTime? SubmissionDeadline { get; set; }
    // Null keeps the automatic three-calendar-day offset, including for older rounds.
    public DateTime? PlannedRunOverride { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public DateTime? PlannedRunDate => PlannedRunOverride?.Date ?? DefaultRunDate(SubmissionDeadline);
    public static DateTime? DefaultRunDate(DateTime? deadline) =>
        deadline.HasValue && deadline.Value.Date >= DateTime.MinValue.AddDays(3)
            ? deadline.Value.Date.AddDays(-3) : null;

    public DateTime? ExpectedReportDate { get; set; }
    public DateTime? SubmittedAt { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string ReportImportSummary { get; set; } = "Chưa ghi nhận";
    public DateTime? SchedulePerformedAt { get; set; }
    public string? SchedulePerformedBy { get; set; }
    public string? PlannedRunNote { get; set; }

    public DateTime? RoundDate { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public DateTime? ResultDate { get; set; }

    // 0: Đang mở, 1: Đã nhập kết quả,
    // 2: Hoàn tất, 3: Đã khóa
    public int Status { get; set; } = 0;

    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string? CreatedBy { get; set; }

    public virtual ICollection<ExternalResult> Results { get; set; }
        = new List<ExternalResult>();

    // Nội dung hiển thị trong ComboBox
    public string DisplayName =>
        string.IsNullOrWhiteSpace(RoundName)
            ? RoundCode
            : RoundName;
}
