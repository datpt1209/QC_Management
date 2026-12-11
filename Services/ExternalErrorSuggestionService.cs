using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace QC_Management.Services;

/// <summary>
/// Finds EQA results that should be reviewed. A suggestion is NOT an error
/// until an authorized user explicitly confirms it.
/// </summary>
public sealed class ExternalErrorSuggestionService
{
    public async Task<List<ExternalResult>> GetSuggestedResultsAsync(
        int? externalRoundId = null)
    {
        await using var db = new QcManagmentContext();

        var query = db.ExternalResults
            .AsNoTracking()
                    .Where(r => !r.IdDevice.HasValue || db.Devices.Any(d => d.Id == r.IdDevice && d.DeviceStatus == Device.Active))
            .Include(r => r.IdTestNavigation)
            .Include(r => r.IdDeviceNavigation)
            .Include(r => r.ExternalRound)
            .Include(r => r.ExternalProgram)
            .Where(r => !db.ExternalErrors.Any(e =>
                e.ExternalResultId == r.Id))
            .Where(r => !db.ExternalResultReviews.Any(review =>
                review.ExternalResultId == r.Id && review.Decision == "Đã đóng - Đạt"));

        if (externalRoundId.HasValue)
            query = query.Where(r => r.ExternalRoundId == externalRoundId.Value);

        var results = await query
            .OrderByDescending(r => r.DateRun)
            .ToListAsync();

        // Include passing results with longitudinal warnings, using the shared rule checker.
        var programIds = results.Select(r => r.ExternalProgramId).Distinct().ToList();
        var history = await db.ExternalResults.AsNoTracking().Include(r => r.ExternalRound)
            .Where(r => programIds.Contains(r.ExternalProgramId) && r.ZScore.HasValue &&
                r.ExternalRoundId.HasValue && r.IdDevice.HasValue).ToListAsync();
        var groups = history.GroupBy(r => (r.ExternalProgramId, r.IdTest, r.IdDevice))
            .ToDictionary(g => g.Key, g => g.GroupBy(r => r.ExternalRoundId)
                .Select(h => h.OrderByDescending(r => r.ResultSavedAt ?? r.DateRun).ThenByDescending(r => r.Id).First())
                .OrderBy(r => r.ExternalRound?.RoundDate ?? r.DateRun).ThenBy(r => r.ExternalRoundId).ToList());
        foreach (var result in results)
        {
            if (!result.ZScore.HasValue) continue;
            var scores = new List<double>();
            if (result.ExternalRoundId.HasValue && result.IdDevice.HasValue &&
                groups.TryGetValue((result.ExternalProgramId, result.IdTest, result.IdDevice), out var rounds))
            {
                var date = result.ExternalRound?.RoundDate ?? result.DateRun;
                scores.AddRange(rounds.Where(h => h.ExternalRoundId != result.ExternalRoundId &&
                    ((h.ExternalRound?.RoundDate ?? h.DateRun) < date ||
                    ((h.ExternalRound?.RoundDate ?? h.DateRun) == date && h.ExternalRoundId < result.ExternalRoundId)))
                    .Select(h => h.ZScore!.Value));
            }
            scores.Add(result.ZScore.Value);
            result.TrendWarning = string.Join("; ", ExternalQualityRuleChecker.EvaluatePoint(scores, scores.Count - 1));
        }
        results = results.Where(IsSuggestion).ToList();

        return results;
    }

    public static bool IsSuggestion(ExternalResult r) =>
        r.IsDefect == true || r.Evaluation == "Không đạt" || r.Evaluation == "Xem xét" ||
        !string.IsNullOrWhiteSpace(r.TrendWarning);

    public static string BuildDescription(ExternalResult r)
    {
        var parts = new List<string>();
        if (r.ZScore is double z && Math.Abs(z) >= 3)
            parts.Add($"Z-score = {z:+0.###;-0.###;0}, đạt hoặc vượt giới hạn hành động (±3).");
        else if (r.ZScore is double v && Math.Abs(v) > 2)
            parts.Add($"Z-score = {v:+0.###;-0.###;0}, vượt giới hạn cảnh báo (±2).");
        else if (r.IsDefect == true || r.Evaluation == "Không đạt")
            parts.Add(!string.IsNullOrWhiteSpace(r.ReferenceText) ? "Kết quả không phù hợp với giá trị ấn định." : "Kết quả ngoại kiểm không đạt.");
        else if (r.Evaluation == "Xem xét")
            parts.Add("Kết quả ngoại kiểm cần xem xét.");
        if (!string.IsNullOrWhiteSpace(r.TrendWarning)) parts.Add(r.TrendWarning.Trim());
        return string.Join(" ", parts);
    }

    /// <summary>
    /// Call only from the user's explicit "Xác nhận tạo lỗi" action.
    /// Returns false when another user/process has already created the error.
    /// </summary>
    public async Task<bool> ConfirmCreateErrorAsync(
        int externalResultId,
        string? confirmedBy,
        string? errorType = null,
        string? description = null)
    {
        await using var db = new QcManagmentContext();

        var result = (await GetSuggestedResultsAsync()).FirstOrDefault(r => r.Id == externalResultId);
        if (result == null)
        {
            if (await db.ExternalErrors.AnyAsync(e => e.ExternalResultId == externalResultId)) return false;
            throw new InvalidOperationException("Kết quả không còn thuộc danh sách cần xử lý hoặc xem xét.");
        }

        var exists = await db.ExternalErrors
            .AnyAsync(e => e.ExternalResultId == externalResultId);

        if (exists)
            return false;

        db.ExternalErrors.Add(new ExternalError
        {
            ExternalResultId = externalResultId,
            DetectedAt = DateTime.Now,
            DetectedBy = confirmedBy,
            ErrorType = errorType,
            Description = string.IsNullOrWhiteSpace(description) ? BuildDescription(result) : description,
            Status = "Chờ xử lý",
            CreatedAt = DateTime.Now
        });

        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            // Unique index protects against double-clicks/concurrent confirmation.
            if (await db.ExternalErrors.AnyAsync(e =>
                    e.ExternalResultId == externalResultId))
                return false;
            throw;
        }
    }
}
