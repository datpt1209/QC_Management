using Microsoft.EntityFrameworkCore;
using QC_Management.Views;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace QC_Management.ViewModels
{
    public sealed record SigmaResult(int ReviewId, string Source, DateTime Start, DateTime End,
        int DeviceId, int TestId, string Device, string Test, SigmaReportItem Item)
    {
        public string Period => $"{Start:dd/MM/yyyy} – {End:dd/MM/yyyy}";
        public string Level => Item.Level;
        public string LevelKey => Item.LevelId?.ToString() ?? "name:" + Level;
        public string Value => Item.Score?.ToString("0.##") ?? "—";
        public string Details => $"{Device} · {Test} · {Level} · σ {Value}\n{Period} · {Source}\n" +
            (Item.Score.HasValue ? $"TEa {Item.Tea}% · Bias {Item.Bias}% (n={Item.Eqa}) · CV {Item.Cv}% (n={Item.Iqc}) · QGI {Item.Qgi}"
                : Item.QcRules);
    }

    internal static class SigmaHistoryViewModel
    {
        private static int ReadId(int? id, string text)
        {
            if (id.HasValue) return id.Value;
            var suffix = Regex.Match(text, @"\(#(\d+)\)$");
            if (int.TryParse(suffix.Groups[1].Value, out int value)) return value;
            throw new InvalidOperationException($"Không xác định được mã trong hồ sơ Sigma: {text}");
        }

        public static async Task<List<SigmaResult>> Approved(QcManagmentContext db, DateTime? from = null, DateTime? to = null)
        {
            var query = db.SigmaReviews.AsNoTracking().Where(r => r.State == ReviewStage.Approved &&
                !db.SigmaReviews.Any(v => v.FileId == r.FileId && v.State == ReviewStage.Approved && v.StepNo > r.StepNo));
            if (from.HasValue) query = query.Where(r => r.PeriodEnd >= from.Value);
            if (to.HasValue) query = query.Where(r => r.PeriodEnd <= to.Value);
            var results = new List<SigmaResult>();
            await foreach (var r in query.OrderByDescending(r => r.Id).AsAsyncEnumerable().ConfigureAwait(false))
            {
                var snapshot = JsonSerializer.Deserialize<SigmaSnapshot>(r.Payload)
                    ?? throw new InvalidOperationException($"Không đọc được {r.Code}");
                foreach (var row in snapshot.Rows)
                    results.Add(new SigmaResult(r.Id, r.Code, r.PeriodStart, r.PeriodEnd,
                        ReadId(row.DeviceId, row.DeviceName), ReadId(row.TestId, row.TestName),
                        row.DeviceName, row.TestName, row));
            }
            return results;
        }

        // Select one complete snapshot per pair. Never fill a missing level from another approval.
        public static IEnumerable<SigmaResult> Latest(IEnumerable<SigmaResult> rows) =>
            rows.GroupBy(r => (r.DeviceId, r.TestId)).SelectMany(g =>
            {
                var pick = g.OrderByDescending(x => x.End).ThenByDescending(x => x.ReviewId).First();
                return g.Where(x => x.ReviewId == pick.ReviewId && x.Start == pick.Start && x.End == pick.End);
            });

        public static async Task<List<SigmaResult>> Legacy(QcManagmentContext db, DateTime? from, DateTime? to)
        {
            var devices = await db.Devices.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name);
            var tests = await db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name);
            var levels = await db.LevelQcs.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name);
            var query = db.SigmaMetrics.AsNoTracking();
            if (from.HasValue) query = query.Where(r => r.PeriodEnd >= from.Value);
            if (to.HasValue) query = query.Where(r => r.PeriodEnd < to.Value.AddDays(1));
            var metrics = await query.OrderByDescending(r => r.ComputedAt).ThenByDescending(r => r.Id).ToListAsync();
            return metrics.Select(m => new SigmaResult(0, "Cũ · chưa xác nhận", m.PeriodStart.Date, m.PeriodEnd.Date,
                m.IdDevice, m.IdTest, $"{devices.GetValueOrDefault(m.IdDevice)} (#{m.IdDevice})",
                $"{tests.GetValueOrDefault(m.IdTest)} (#{m.IdTest})", new SigmaReportItem
                {
                    LevelId = m.IdLevel, Level = m.IdLevel is int id ? levels.GetValueOrDefault(id) ?? $"#{id}" : "Chung",
                    Tea = $"{m.TEaPercent:0.####}", Bias = $"{m.BiasPercent:0.####}", Cv = $"{m.CvPercent:0.####}",
                    Iqc = m.CvN.ToString(), Eqa = m.BiasN.ToString(), Score = double.IsFinite(m.Sigma) ? m.Sigma : null,
                    Qgi = m.Qgi?.ToString("0.##") ?? "—", Grade = m.Grade ?? "—"
                })).ToList();
        }
    }
}
