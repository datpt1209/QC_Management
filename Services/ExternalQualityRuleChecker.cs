using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace QC_Management.Services
{
    /// <summary>
    /// Theo dõi xu hướng điểm z ngoại kiểm qua các vòng theo ISO 13528:2015,
    /// mục 10.8.2.2. Chỉ áp dụng cho kết quả định lượng có ZScore.
    /// </summary>
    public static class ExternalQualityRuleChecker
    {
        public static async Task<IReadOnlyList<string>> EvaluateSavedResultsAsync(
            QcManagmentContext db,
            IReadOnlyCollection<ExternalResult> savedResults)
        {
            var messages = new List<string>();

            if (savedResults == null || savedResults.Count == 0)
                return messages;

            var groups = savedResults
                .Where(x => x.ZScore.HasValue && x.ExternalRoundId.HasValue)
                .GroupBy(x => new
                {
                    x.ExternalProgramId,
                    x.IdTest,
                    x.IdDevice
                });

            foreach (var group in groups)
            {
                var currentRoundIds = group
                    .Select(x => x.ExternalRoundId!.Value)
                    .Distinct()
                    .ToHashSet();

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

                // Một xét nghiệm/thiết bị chỉ lấy một kết quả đại diện trong mỗi vòng.
                var rounds = history
                    .GroupBy(x => x.ExternalRoundId!.Value)
                    .Select(round => round
                        .OrderByDescending(x => x.ResultSavedAt ?? x.DateRun)
                        .ThenByDescending(x => x.Id)
                        .First())
                    .OrderBy(x => x.ExternalRound?.RoundDate ?? x.DateRun)
                    .ThenBy(x => x.ExternalRoundId)
                    .ToList();

                var currentResults = rounds
                    .Where(x => currentRoundIds.Contains(x.ExternalRoundId!.Value))
                    .ToList();

                if (currentResults.Count == 0)
                    continue;

                var testName = currentResults[0].IdTestNavigation?.Name
                    ?? $"Test ID {group.Key.IdTest}";
                var deviceName = currentResults[0].IdDeviceNavigation?.Name
                    ?? $"Device ID {group.Key.IdDevice}";

                foreach (var current in currentResults)
                {
                    var currentIndex = rounds.FindIndex(x => x.Id == current.Id);
                    if (currentIndex < 0)
                        continue;

                    var z = current.ZScore!.Value;
                    var roundName = current.ExternalRound?.RoundCode
                        ?? $"Round ID {current.ExternalRoundId}";

                    // EQA-1: một điểm vượt giới hạn hành động ±3.
                    if (Math.Abs(z) >= 3.0)
                    {
                        messages.Add(
                            $"{testName} – {deviceName} – {roundName}: " +
                            $"EQA-1: |z| = {Math.Abs(z):0.###} ≥ 3 (tín hiệu hành động).");
                    }

                    // EQA-2: 2/3 điểm liên tiếp vượt cùng một giới hạn cảnh báo.
                    if (currentIndex >= 2)
                    {
                        var last3 = rounds.Skip(currentIndex - 2).Take(3).ToList();
                        var positiveCount = last3.Count(x => x.ZScore!.Value > 2.0);
                        var negativeCount = last3.Count(x => x.ZScore!.Value < -2.0);

                        if (positiveCount >= 2 || negativeCount >= 2)
                        {
                            var side = positiveCount >= 2 ? "dương" : "âm";
                            messages.Add(
                                $"{testName} – {deviceName} – {roundName}: " +
                                $"EQA-2: {Math.Max(positiveCount, negativeCount)}/3 vòng gần nhất " +
                                $"có z vượt +2/-2 cùng phía ({side}).");
                        }
                    }

                    // EQA-3: 6 kết quả liên tiếp cùng dấu.
                    if (currentIndex >= 5)
                    {
                        var last6 = rounds.Skip(currentIndex - 5).Take(6).ToList();
                        var allPositive = last6.All(x => x.ZScore!.Value > 0);
                        var allNegative = last6.All(x => x.ZScore!.Value < 0);

                        if (allPositive || allNegative)
                        {
                            var side = allPositive ? "dương" : "âm";
                            messages.Add(
                                $"{testName} – {deviceName} – {roundName}: " +
                                $"EQA-3: 6 vòng liên tiếp có z cùng dấu ({side}), " +
                                "cần đánh giá xu hướng sai lệch hệ thống.");
                        }
                    }
                }
            }

            return messages;
        }
    }
}