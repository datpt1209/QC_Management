using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;

namespace QC_Management.Services
{
    public static class CalLotValidity
    {
        public static async Task<List<string>> CheckAsync(QcManagmentContext db, IEnumerable<CalResult> results, bool automatic)
        {
            var warnings = new List<string>();
            foreach (var result in results)
            {
                var detailId = result.IdCalDetail ?? result.IdCalDetailNavigation?.Id;
                var detail = await db.CalDetails.AsNoTracking().Include(c => c.IdCalInforNavigation)
                    .FirstOrDefaultAsync(c => c.Id == detailId);
                var lot = detail?.IdCalInforNavigation;
                var expired = lot != null && lot.ExpirationDate.Date < result.DateRun.Date;
                var inactive = lot != null && (!lot.Status || detail!.Status != true);
                var issue = lot == null ? "Không xác định LOT Calib" : expired ? "LOT Calib hết hạn"
                    : inactive && result.DateRun.Date >= DateTime.Today ? "LOT Calib không hoạt động" : null;
                if (issue == null) continue;
                var accepted = !automatic && expired && !inactive &&
                    result.AcceptedExpiredLotRunDate == result.DateRun.Date &&
                    result.AcceptedExpiredLotExpirationDate == lot!.ExpirationDate.Date;
                if (accepted || automatic)
                {
                    var note = accepted ? "LOT Calib hết hạn - người dùng đã xác nhận tiếp tục" : issue;
                    if (string.IsNullOrWhiteSpace(result.Comment)) result.Comment = note;
                    else if (!result.Comment.Contains(note)) result.Comment += "; " + note;
                    if (automatic) result.isOutOfRange = true;
                }
                if (!accepted) warnings.Add($"{result.IdTestNavigation?.Name ?? result.IdTest.ToString()} - LOT {lot?.CalLot ?? "?"}: {issue}");
            }
            return warnings.Distinct().ToList();
        }
    }
}
