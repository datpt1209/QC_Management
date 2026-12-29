using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace QC_Management.Services
{
    /// <summary>
    /// Theo dõi xu hướng điểm z ngoại kiểm qua các vòng.
    /// Các luật được tham khảo từ ISO 13528:2015, mục 10.8.2.2.
    /// </summary>
    public static class ExternalQualityRuleChecker
    {
        public static async Task<IReadOnlyList<string>> EvaluateSavedResultsAsync(
            QcManagmentContext db,
            IReadOnlyCollection<ExternalResult> savedResults)
        {
            var alerts = new List<string>();
            if (savedResults == null || savedResults.Count == 0)
                return alerts;

            var groups = savedResults
                .Where(x => x.ZScore.HasValue && x.ExternalRoundId.HasValue && x.IdDevice.HasValue)
                .GroupBy(x => new { x.ExternalProgramId, x.IdTest, x.IdDevice });

            foreach (var group in groups)
            {
                var savedIds = group.Select(x => x.Id).ToHashSet();

                var history = await db.ExternalResults
                    .AsNoTracking()
                    .Include(x => x.ExternalRound)
                    .Include(x => x.IdTestNavigation)
                    .Include(x => x.IdDeviceNavigation)
                    .Where(x =>
                        x.ExternalProgramId == group.Key.ExternalProgramId &&
                        x.IdTest == group.Key.IdTest &&
                        x.IdDevice == group.Key.IdDevice &&
                        x.ZScore.HasValue &&
                        x.ExternalRoundId.HasValue)
                    .ToListAsync();

                // Mỗi xét nghiệm/thiết bị lấy một kết quả mới nhất trong mỗi vòng.
                var rounds = history
                    .GroupBy(x => x.ExternalRoundId!.Value)
                    .Select(g => g
                        .OrderByDescending(x => x.ResultSavedAt ?? x.DateRun)
                        .ThenByDescending(x => x.Id)
                        .First())
                    .OrderBy(x => x.ExternalRound?.RoundDate ?? x.DateRun)
                    .ThenBy(x => x.ExternalRoundId)
                    .ToList();

                var testName = rounds.FirstOrDefault()?.IdTestNavigation?.Name
                    ?? $"Xét nghiệm ID {group.Key.IdTest}";
                var deviceName = rounds.FirstOrDefault()?.IdDeviceNavigation?.Name
                    ?? $"Thiết bị ID {group.Key.IdDevice}";

                foreach (var current in rounds.Where(x => savedIds.Contains(x.Id)))
                {
                    int index = rounds.FindIndex(x => x.Id == current.Id);
                    if (index < 0) continue;

                    double z = current.ZScore!.Value;
                    string roundName = current.ExternalRound?.DisplayName
                        ?? $"Đợt ID {current.ExternalRoundId}";

                    foreach (var warning in EvaluatePoint(rounds.Select(x => x.ZScore!.Value).ToList(), index))
                        alerts.Add($"{testName} – {deviceName} – {roundName}: {warning}");
                }
            }

            return alerts;
        }
        public static IReadOnlyList<string> EvaluatePoint(IReadOnlyList<double> scores, int index)
        {
            var alerts = new List<string>();
            if (index < 0 || index >= scores.Count) return alerts;
            double z = scores[index];
            if (Math.Abs(z) >= 3.0)
            {
                alerts.Add($"EQA-1, |z| ≥ 3 (tín hiệu hành động).");
            }

            if (index >= 2)
            {
                var last3 = scores.Skip(index - 2).Take(3).ToList();
                int highPositive = last3.Count(x => x > 2.0);
                int highNegative = last3.Count(x => x < -2.0);
                // Chỉ phát cảnh báo tại đợt hiện tại nếu chính kết quả hiện tại
                // vẫn vượt ngưỡng cùng phía. Khi kết quả đảo chiều hoặc trở về
                // trong giới hạn, không lặp lại tín hiệu của các đợt trước.
                if (z > 2.0 && highPositive >= 2)
                {
                    alerts.Add($"EQA-2, lệch dương 2/3 vòng (kết quả hiện tại vẫn vượt +2).");
                }
                else if (z < -2.0 && highNegative >= 2)
                {
                    alerts.Add($"EQA-2, lệch âm 2/3 vòng (kết quả hiện tại vẫn dưới -2).");
                }
            }

            if (index >= 5)
            {
                var last6 = scores.Skip(index - 5).Take(6).ToList();
                bool allPositive = last6.All(x => x > 0);
                bool allNegative = last6.All(x => x < 0);
                if (allPositive || allNegative)
                {
                    string side = allPositive ? "dương" : "âm";
                    alerts.Add($"EQA-3, 6 vòng liên tiếp có z cùng dấu ({side}).");
                }
            }
            return alerts;
        }
    }
}