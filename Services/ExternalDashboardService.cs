using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;

namespace QC_Management.Services
{
    public sealed class ExternalDashboardRow
    {
        public ExternalResult Result { get; init; } = null!;
        public string Round => Result.ExternalRound?.DisplayName ?? Result.Batch ?? "Chưa có đợt";
        public DateTime Date => Result.ExternalRound?.RoundDate ?? Result.DateRun;
        public string OperatorName => !string.IsNullOrWhiteSpace(Result.RunBy) ? Result.RunBy
            : !string.IsNullOrWhiteSpace(Result.RunByUser?.DisplayName) ? Result.RunByUser.DisplayName : "—";
        // ResultSavedAt is written as UTC, while DateRun is entered in local time.
        public DateTime? SavedAtVietnam => Result.ResultSavedAt?.AddHours(7);
        public double? ZScore => Result.ZScore;
        public double? BiasPercent
        {
            get
            {
                if (Result.IdTestNavigation?.TestType != 2 || !string.IsNullOrWhiteSpace(Result.ReferenceText) ||
                    Result.ReferenceValue is not double target || !double.IsFinite(target) || target <= 0)
                    return null;
                var raw = Result.TempResult?.Trim();
                if (string.IsNullOrEmpty(raw)) return null;
                // Accept decimal comma or dot, but do not guess mixed/grouped separators.
                if (!System.Text.RegularExpressions.Regex.IsMatch(raw, @"^[+-]?(?:\d+(?:[.,]\d+)?|[.,]\d+)(?:[eE][+-]?\d+)?$"))
                    return null;
                if (!double.TryParse(raw.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var measured) || !double.IsFinite(measured))
                    return null;
                var bias = (measured - target) / target * 100;
                return double.IsFinite(bias) ? bias : null;
            }
        }
        public string Evaluation => Result.Evaluation ?? "Chưa đánh giá";
        public string Warning { get; set; } = "";
        public string Processing { get; init; } = "";
        public string Details { get; init; } = "";
        public string Value => Result.TempResult ?? "";
        public string Reference => Result.ReferenceText ?? Result.ReferenceValue?.ToString() ?? "";
    }

    public static class ExternalDashboardService
    {
        // Compare numeric parts by digit count then value, including codes like VEQAS-2026-2.
        private static string RoundKey(string code) =>
            System.Text.RegularExpressions.Regex.Replace(code.Trim(), "[0-9]+", match =>
            {
                var digits = match.Value.TrimStart('0');
                return digits.Length.ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + digits;
            });

        public static async Task<List<ExternalDashboardRow>> LoadAsync(int programId, int deviceId)
        {
            using var db = new QcManagmentContext();
            var results = await db.ExternalResults.AsNoTracking()
                .Include(x => x.RunByUser).Include(x => x.ExternalRound).Include(x => x.IdTestNavigation)
                .Where(x => x.ExternalProgramId == programId && x.IdDevice == deviceId)
                .ToListAsync();
            var errors = await db.ExternalErrors.AsNoTracking().Include(x => x.CorrectiveActions)
                .Where(x => x.ExternalResult.ExternalProgramId == programId && x.ExternalResult.IdDevice == deviceId)
                .ToListAsync();
            var reviews = await db.ExternalResultReviews.AsNoTracking()
                .Where(x => x.ExternalResult.ExternalProgramId == programId && x.ExternalResult.IdDevice == deviceId)
                .ToListAsync();
            var rows = results.Select(r =>
            {
                var related = errors.Where(e => e.ExternalResultId == r.Id).ToList();
                var review = reviews.Where(e => e.ExternalResultId == r.Id).OrderByDescending(e => e.ReviewedAt).FirstOrDefault();
                return new ExternalDashboardRow {
                    Result = r,
                    Processing = related.Any() ? string.Join("; ", related.Select(e => e.Status)) :
                        review?.Decision ?? (r.Evaluation == "Đạt" ? "Không cần xử lý" : "Chưa xử lý"),
                    Details = related.Any() ? string.Join("\n\n", related.Select(e =>
                        $"Lỗi #{e.Id}: {e.Description}\n{e.Status}\n" +
                        string.Join("\n", e.CorrectiveActions.OrderByDescending(a => a.Id).Select(a =>
                            $"Phiếu {a.ActionNumber} – {a.ApprovalStatus}\nNguyên nhân: {a.RootCause}\nKhắc phục: {a.CorrectiveActionText}\nBằng chứng: {a.EffectivenessEvidence}"))))
                        : review == null ? "" : $"{review.Decision}: {review.Comment}"
                };
            })
            // LINQ GroupBy preserves first occurrence order for charts, heatmap and warnings.
            .OrderBy(x => !x.Result.ExternalRoundId.HasValue)
            .ThenBy(x => RoundKey(x.Result.ExternalRound?.RoundCode ?? x.Round), StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Result.ExternalRoundId)
            .ThenBy(x => x.Result.ResultSavedAt ?? x.Result.DateRun)
            .ThenBy(x => x.Result.Id).ToList();
            foreach (var group in rows.Where(x => x.ZScore.HasValue && double.IsFinite(x.ZScore.Value) && x.Result.ExternalRoundId.HasValue).GroupBy(x => x.Result.IdTest))
            {
                var ordered = group.GroupBy(x => x.Result.ExternalRoundId)
                    .Select(g => g.OrderByDescending(x => x.Result.ResultSavedAt ?? x.Result.DateRun).ThenByDescending(x => x.Result.Id).First()).ToList();
                var scores = ordered.Select(x => x.ZScore!.Value).ToList();
                for (int i = 0; i < ordered.Count; i++)
                {
                    var row = ordered[i];
                    row.Warning = string.Join("; ", ExternalQualityRuleChecker.EvaluatePoint(scores, i));
                }
            }
            return rows;
        }
    }
}
