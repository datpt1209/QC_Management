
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
            : $"{RoundCode} - {RoundName}";
}
