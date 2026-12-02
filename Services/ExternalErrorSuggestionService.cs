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
            .Include(r => r.IdTestNavigation)
            .Include(r => r.IdDeviceNavigation)
            .Include(r => r.ExternalRound)
            .Include(r => r.ExternalProgram)
            .Where(r => r.IsDefect == true ||
                        r.Evaluation == "Không đạt" ||
                        r.Evaluation == "Xem xét")
            .Where(r => !db.ExternalErrors.Any(e =>
                e.ExternalResultId == r.Id))
            .Where(r => !db.ExternalResultReviews.Any(review =>
                review.ExternalResultId == r.Id && review.Decision == "Đã đóng - Đạt"));

        if (externalRoundId.HasValue)
            query = query.Where(r => r.ExternalRoundId == externalRoundId.Value);

        var results = await query
            .OrderByDescending(r => r.DateRun)
            .ToListAsync();

        // Nạp lịch sử theo cùng chương trình + xét nghiệm + thiết bị để mô tả
        // xu hướng ngay trong danh sách kết quả cần xử lý.
        var programIds = results.Select(r => r.ExternalProgramId).Distinct().ToList();
        var testIds = results.Select(r => r.IdTest).Distinct().ToList();
        var deviceIds = results.Where(r => r.IdDevice.HasValue)
            .Select(r => r.IdDevice!.Value).Distinct().ToList();

        if (results.Count > 0 && deviceIds.Count > 0)
        {
            var history = await db.ExternalResults
                .AsNoTracking()
                .Include(r => r.ExternalRound)
                .Where(r => r.ZScore.HasValue &&
                            r.ExternalRoundId.HasValue &&
                            r.IdDevice.HasValue &&
                            programIds.Contains(r.ExternalProgramId) &&
                            testIds.Contains(r.IdTest) &&
                            deviceIds.Contains(r.IdDevice.Value))
                .ToListAsync();

            foreach (var result in results)
            {
                if (!result.IdDevice.HasValue || !result.ExternalRoundId.HasValue)
                    continue;

                var currentRoundDate = result.ExternalRound?.RoundDate;
                var previous = history
                    .Where(h => h.ExternalProgramId == result.ExternalProgramId &&
                                h.IdTest == result.IdTest &&
                                h.IdDevice == result.IdDevice &&
                                h.ExternalRoundId != result.ExternalRoundId &&
                                (!currentRoundDate.HasValue ||
                                 (h.ExternalRound?.RoundDate ?? h.DateRun) < currentRoundDate.Value))
                    .GroupBy(h => h.ExternalRoundId)
                    .Select(g => g.OrderByDescending(h => h.ResultSavedAt ?? h.DateRun)
                                  .ThenByDescending(h => h.Id).First())
                    .OrderBy(h => h.ExternalRound?.RoundDate ?? h.DateRun)
                    .Select(h => h.ZScore!.Value)
                    .ToList();

                var values = previous.Concat(result.ZScore.HasValue
                    ? new[] { result.ZScore.Value }
                    : Array.Empty<double>()).ToList();

                if (values.Count >= 3)
                {
                    var last3 = values.TakeLast(3).ToList();
                    if (last3.Count(z => z > 2.0) >= 2)
                        result.TrendWarning = "EQA-2: lệch dương 2/3 vòng liên tiếp";
                    else if (last3.Count(z => z < -2.0) >= 2)
                        result.TrendWarning = "EQA-2: lệch âm 2/3 vòng liên tiếp";
                }

                if (string.IsNullOrWhiteSpace(result.TrendWarning) && values.Count >= 6)
                {
                    var last6 = values.TakeLast(6).ToList();
                    if (last6.All(z => z > 0))
                        result.TrendWarning = "EQA-3: 6 vòng liên tiếp lệch dương";
                    else if (last6.All(z => z < 0))
                        result.TrendWarning = "EQA-3: 6 vòng liên tiếp lệch âm";
                }
            }
        }

        return results;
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

        var result = await db.ExternalResults
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == externalResultId);

        if (result == null)
            throw new InvalidOperationException("Không tìm thấy kết quả ngoại kiểm.");

        var isReviewResult = string.Equals(
            result.Evaluation, "Xem xét", StringComparison.OrdinalIgnoreCase);

        if (result.IsDefect != true &&
            !string.Equals(result.Evaluation, "Không đạt",
                StringComparison.OrdinalIgnoreCase) &&
            !isReviewResult)
            throw new InvalidOperationException(
                "Chỉ có thể tạo hồ sơ lỗi từ kết quả Không đạt hoặc kết quả Xem xét đã được người dùng xác nhận là lỗi.");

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
            Description = description,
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
