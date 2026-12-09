using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;

namespace QC_Management.Services
{
    public static class QcLotValidity
    {
        public static bool IsValid(ControlInfo lot, DateTime runDate)
            => lot != null && lot.ProductionDate.Date <= runDate.Date && lot.ExpirationDate.Date >= runDate.Date;

        public static IQueryable<ControlInfoDetail> ManualCandidates(QcManagmentContext db, int device, int level, DateTime runDate)
        {
            var day = runDate.Date;
            var nextDay = day.AddDays(1);
            var historical = day < DateTime.Today;
            return db.ControlInfoDetails.Include(c => c.IdControlInfoNavigation)
                .Where(c => c.IdDevice == device && c.IdLevel == level
                    && c.IdControlInfoNavigation.ProductionDate < nextDay
                    && ((c.IdControlInfoNavigation.ExpirationDate >= day && historical)
                        || (c.Status == true && c.IdControlInfoNavigation.Status)));
        }

        // Always re-read persisted LOT metadata before saving; do not rely on stale UI entities.
        public static async Task<List<string>> CheckAsync(QcManagmentContext db, IEnumerable<Result> results, bool automatic)
        {
            var warnings = new List<string>();
            foreach (var result in results)
            {
                var detailId = result.IdControlDetail ?? result.IdControlDetailNavigation?.Id;
                var control = await db.ControlInfoDetails.AsNoTracking()
                    .Include(c => c.IdControlInfoNavigation)
                    .FirstOrDefaultAsync(c => c.Id == detailId);
                var lot = control?.IdControlInfoNavigation;
                string? issue = lot == null ? "Không xác định LOT QC"
                    : lot.ExpirationDate.Date < result.DateRun.Date ? "LOT QC hết hạn"
                    : lot.ProductionDate.Date > result.DateRun.Date ? "LOT QC chưa đến ngày sản xuất"
                    : result.DateRun.Date >= DateTime.Today && (control!.Status != true || !lot.Status)
                        ? "LOT QC không hoạt động" : null;
                if (issue == null) continue;
                var acceptedExpiry = !automatic && issue == "LOT QC hết hạn"
                    && lot != null && control?.Status == true && lot.Status
                    && lot.ProductionDate.Date <= result.DateRun.Date
                    && result.AcceptedExpiredLotRunDate == result.DateRun.Date
                    && result.AcceptedExpiredLotExpirationDate == lot.ExpirationDate.Date;
                if (acceptedExpiry)
                {
                    // Keep the result, but record the authorized exception for traceability.
                    const string note = "LOT QC hết hạn - người dùng đã xác nhận tiếp tục";
                    if (string.IsNullOrWhiteSpace(result.Comment)) result.Comment = note;
                    else if (!result.Comment.Contains(note)) result.Comment += "; " + note;
                    continue;
                }
                warnings.Add($"{result.IdTestNavigation?.Name ?? result.IdTest.ToString()} - LOT {lot?.Lot ?? "?"}: {issue}");
                if (automatic)
                {
                    result.WestgardRule = string.IsNullOrWhiteSpace(result.WestgardRule) ? issue
                        : result.WestgardRule.Contains(issue) ? result.WestgardRule : result.WestgardRule + ", " + issue;
                    result.IsOutRange = true;
                    result.IsCorrected = false;
                }
            }
            return warnings.Distinct().ToList();
        }
    }
}
