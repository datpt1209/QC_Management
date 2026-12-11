using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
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

        public static string? ExpirationWarning(ControlInfo lot, DateTime runDate)
        {
            var days = (lot.ExpirationDate.Date - runDate.Date).Days;
            if (days < 0) return $"LOT {lot.Lot} hết hạn (HSD {lot.ExpirationDate:dd/MM/yyyy})";
            if (days <= 30) return $"LOT {lot.Lot} {(days == 0 ? "hết hạn hôm nay" : $"còn {days} ngày")} (HSD {lot.ExpirationDate:dd/MM/yyyy})";
            return null;
        }

        // Expiration is a warning, not a Westgard violation. Recheck persisted metadata at save.
        public static async Task<bool> ConfirmSaveAsync(QcManagmentContext db, IEnumerable<Result> results)
        {
            var warnings = new List<string>();
            var invalid = new List<string>();
            foreach (var result in results)
            {
                var detailId = result.IdControlDetail ?? result.IdControlDetailNavigation?.Id;
                var control = await db.ControlInfoDetails.AsNoTracking()
                    .Include(c => c.IdControlInfoNavigation)
                    .FirstOrDefaultAsync(c => c.Id == detailId);
                var lot = control?.IdControlInfoNavigation;
                var test = result.IdTestNavigation?.Name ?? result.IdTest.ToString();
                if (lot == null)
                    invalid.Add($"{test}: Không xác định LOT QC");
                else if (lot.ProductionDate.Date > result.DateRun.Date)
                    invalid.Add($"{test} - LOT {lot.Lot}: chưa đến ngày sản xuất");
                else if (result.DateRun.Date >= DateTime.Today && (control!.Status != true || !lot.Status))
                    invalid.Add($"{test} - LOT {lot.Lot}: không hoạt động");
                else if (ExpirationWarning(lot, result.DateRun) is string warning)
                    warnings.Add($"{test} - {warning}");
            }
            if (invalid.Count > 0)
            {
                MessageBox.Show("Không thể lưu kết quả QC:\n" + string.Join("\n", invalid.Distinct()),
                    "Thông tin LOT QC không hợp lệ", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            if (warnings.Count == 0) return true;
            return MessageBox.Show("Các kết quả QC có cảnh báo hạn sử dụng:\n" + string.Join("\n", warnings.Distinct())
                + "\n\nBạn có muốn lưu kết quả không?",
                "Xác nhận lưu kết quả QC", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }
    }
}
