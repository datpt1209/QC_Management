using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace QC_Management.Models;

public class ExternalResult
{
    public int Id { get; set; }
    public int ExternalProgramId { get; set; }
    public virtual ExternalProgram ExternalProgram { get; set; } = null!;
    public int? ExternalRoundId { get; set; }
    public virtual ExternalRound? ExternalRound { get; set; }
    public string? Batch { get; set; }
    public DateTime DateRun { get; set; }
    public int? IdDevice { get; set; }
    public virtual Device? IdDeviceNavigation { get; set; }
    public int IdTest { get; set; }
    public virtual Test IdTestNavigation { get; set; } = null!;

    public string? TempResult { get; set; }
    public double? ReferenceValue { get; set; }
    public double? SigmaP { get; set; }

    public double? ZScore { get; set; }
    public bool? IsDefect { get; set; }

    public string? EvaluatedBy { get; set; }

    // Nhân viên thực tế được chọn khi nhập kết quả
    public int? RunByUserId { get; set; }
    public virtual User? RunByUser { get; set; }

    // Giữ lại để tương thích báo cáo và dữ liệu cũ
    public string? RunBy { get; set; }

    public string? Notes { get; set; }
    public string? Evaluation { get; set; }
    public string? Sample { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public DateTime? ResultSavedAt { get; set; }
    public string? ReferenceText { get; set; }

    // Chỉ dùng hiển thị trên màn hình quản lý, không lưu xuống CSDL.
    [NotMapped]
    public string? TrendWarning { get; set; }

    /// <summary>
    /// Evaluate ZScore / acceptance using user-supplied SigmaP or direct comparison for qualitative tests.
    /// - Quantitative (TestType == 2): ZScore = (Result - Reference) / SigmaP. If parsing fails or sigma==0 => ZScore=null.
    ///   IsDefect = |ZScore| >= defectZThreshold (default 2.0).
    /// - Qualitative (other types): ZScore = null; IsDefect = TempResult.Trim() != ReferenceValue.Trim() (case-insensitive).
    /// </summary>
    public void ApplyReferenceEvaluation(double defectZThreshold = 3.0)
    {
        IsDefect = null;

        int? testType = IdTestNavigation?.TestType;

        var isTextEvaluation =
            !string.IsNullOrWhiteSpace(ReferenceText);

        if (testType == 2 && !isTextEvaluation)
        {
            Evaluation = null;
            ZScore = null;

            if (double.TryParse(
                    TempResult,
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.CurrentCulture,
                    out var result)
                && double.TryParse(
                    ReferenceValue?.ToString(),
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.CurrentCulture,
                    out var reference)
                && double.TryParse(
                    SigmaP?.ToString(),
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.CurrentCulture,
                    out var sigma)
                && Math.Abs(sigma) > double.Epsilon)
            {
                var zScore = (result - reference) / sigma;

                ZScore = Math.Round(zScore, 3);

                var absoluteZScore = Math.Abs(zScore);

                Evaluation = absoluteZScore >= 3
                    ? "Không đạt"
                    : absoluteZScore > 2
                        ? "Xem xét"
                        : "Đạt";

                IsDefect = absoluteZScore >= 3;
            }

            return;
        }

        // Định tính: giữ lại ZScore và Evaluation đã đọc từ PDF/database.
        if (!string.IsNullOrWhiteSpace(TempResult) &&
            !string.IsNullOrWhiteSpace(ReferenceText))
        {
            var resultValue = NormalizeQualitativeValue(TempResult);
            var referenceValue = NormalizeQualitativeValue(ReferenceText);

            IsDefect = !string.Equals(
                resultValue,
                referenceValue,
                StringComparison.CurrentCultureIgnoreCase);

            if (string.IsNullOrWhiteSpace(Evaluation))
            {
                Evaluation = IsDefect == true
                    ? "Không đạt"
                    : "Đạt";
            }
        }
        else
        {
            IsDefect = null;
        }
    }

    private static string NormalizeQualitativeValue(string value)
    {
        return System.Text.RegularExpressions.Regex.Replace(
            value.Trim(),
            @"\s*\([^)]*\)\s*$",
            string.Empty);
    }
}
