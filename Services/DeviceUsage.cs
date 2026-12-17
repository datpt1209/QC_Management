using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace QC_Management
{
    internal static class DeviceUsage
    {
        private sealed record Daily(int DeviceId, int Count);

        // A full-day window keeps the same order across screens and historical report dates.
        private static IQueryable<Daily> Days(QcManagmentContext db)
        {
            var end = DateTime.Today;
            var start = end.AddDays(-30);
            return db.Results.AsNoTracking()
                .Where(r => r.DateRun >= start && r.DateRun < end && r.IsExclude != true &&
                    (r.Result1.HasValue || !string.IsNullOrWhiteSpace(r.QualitativeResult) ||
                     !string.IsNullOrWhiteSpace(r.TempResult)))
                .GroupBy(r => new { r.IdDevice, Day = r.DateRun.Date })
                .Select(g => new Daily(g.Key.IdDevice, g.Count()));
        }

        private static List<Device> Sort(IEnumerable<Device> devices, IEnumerable<Daily> days)
        {
            var totals = days.ToLookup(x => x.DeviceId);
            return devices.OrderBy(d => d.DeviceStatus == Device.Active ? 0 :
                    d.DeviceStatus == Device.Maintenance ? 1 : 2)
                .ThenByDescending(d => totals[d.Id].Count())
                .ThenByDescending(d => totals[d.Id].Sum(x => x.Count))
                .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(d => d.Id).ToList();
        }

        public static List<Device> Active(QcManagmentContext db) =>
            Sort(db.Devices.Where(d => d.DeviceStatus == Device.Active).ToList(), Days(db).ToList());

        public static async Task<List<Device>> LoadAsync(QcManagmentContext db,
            bool maintenance = false, bool retired = false)
        {
            var devices = await db.Devices.AsNoTracking().Where(d => d.DeviceStatus == Device.Active ||
                (maintenance && d.DeviceStatus == Device.Maintenance) ||
                (retired && d.DeviceStatus == Device.Inactive)).ToListAsync();
            return Sort(devices, await Days(db).ToListAsync());
        }

        public static async Task<Dictionary<int, int>> RanksAsync(QcManagmentContext db) =>
            (await LoadAsync(db, true, true)).Select((d, i) => (d.Id, Rank: i)).ToDictionary(x => x.Id, x => x.Rank);
    }
}
