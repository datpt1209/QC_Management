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

        return await query
            .OrderByDescending(r => r.DateRun)
            .ToListAsync();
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

        if (result.IsDefect != true &&
            !string.Equals(result.Evaluation, "Không đạt",
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Kết quả hiện không được phần mềm đánh dấu Không đạt.");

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
