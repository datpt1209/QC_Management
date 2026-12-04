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
        public string Round => Result.ExternalRound?.RoundCode ?? Result.Batch ?? "Chưa có đợt";
        public DateTime Date => Result.ExternalRound?.RoundDate ?? Result.DateRun;
        public double? ZScore => Result.ZScore;
        public string Evaluation => Result.Evaluation ?? "Chưa đánh giá";
        public string Warning { get; set; } = "";
        public string Processing { get; init; } = "";
        public string Details { get; init; } = "";
        public string Value => Result.TempResult ?? "";
        public string Reference => Result.ReferenceText ?? Result.ReferenceValue?.ToString() ?? "";
    }

    public static class ExternalDashboardService
    {
        public static async Task<List<ExternalDashboardRow>> LoadAsync(int programId, int deviceId)
        {
            using var db = new QcManagmentContext();
            var results = await db.ExternalResults.AsNoTracking()
                .Include(x => x.ExternalRound).Include(x => x.IdTestNavigation)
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
            }).ToList();
            foreach (var group in rows.Where(x => x.ZScore.HasValue && double.IsFinite(x.ZScore.Value) && x.Result.ExternalRoundId.HasValue).GroupBy(x => x.Result.IdTest))
            {
                var ordered = group.GroupBy(x => x.Result.ExternalRoundId)
                    .Select(g => g.OrderByDescending(x => x.Result.ResultSavedAt ?? x.Result.DateRun).ThenByDescending(x => x.Result.Id).First())
                    .OrderBy(x => x.Date).ThenBy(x => x.Result.ExternalRoundId).ToList();
                var scores = ordered.Select(x => x.ZScore!.Value).ToList();
                for (int i = 0; i < ordered.Count; i++)
                {
                    var row = ordered[i];
                    row.Warning = string.Join("; ", ExternalQualityRuleChecker.EvaluatePoint(scores, i));
                }
            }
            return rows.OrderBy(x => x.Date).ThenBy(x => x.Result.ExternalRoundId).ThenBy(x => x.Result.Id).ToList();
        }
    }
}
