using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using QC_Management.Views;

namespace QC_Management
{
    public sealed record SigmaDistribution(string Label, int Total, int Valid, int Missing, int Partial,
        int Low, int Three, int Four, int Five, int Six, string Rate);
    public sealed record SigmaSummaryLine(string Device, string Test, string Level, string Score,
        string Issue, string Period, string Source);
    public sealed record SigmaActionLine(string Device, string Test, string Ticket, string Action,
        string Owner, string Outcome, string Source);

    internal sealed class SigmaSummary
    {
        private sealed record Entry(int Id, string Code, DateTime Start, DateTime End, string DeviceKey,
            string TestKey, SigmaReportItem Row, string Issue, SigmaReportWindow.Plan? Plan)
        {
            public double? Score => Row.Score;
            public string Period => $"{Start:dd/MM/yyyy} – {End:dd/MM/yyyy}";
        }

        private readonly List<Entry> _entries = new();
        private readonly DateTime _start;
        private readonly int _months;
        public string Label { get; }
        public Dictionary<string, string> Devices => _entries.OrderByDescending(x => x.End).ThenByDescending(x => x.Id)
            .GroupBy(x => x.DeviceKey).OrderBy(g => g.First().Row.DeviceName)
            .ToDictionary(g => g.Key, g => g.First().Row.DeviceName);

        // Older snapshots include the numeric ID only as a suffix in the printed name.
        private static string Key(int? id, string name)
        {
            var suffix = Regex.Match(name, @"\(#(\d+)\)$");
            return id?.ToString() ?? (suffix.Success ? suffix.Groups[1].Value : "name:" + name);
        }

        public SigmaSummary(int year, int quarter)
        {
            _months = quarter == 0 ? 12 : 3;
            _start = new DateTime(year, quarter == 0 ? 1 : 3 * quarter - 2, 1);
            Label = quarter == 0 ? $"Năm {year}" : $"Quý {quarter} năm {year}";
        }

        public void Load()
        {
            var from = _start.AddMonths(-_months);
            var until = _start.AddMonths(_months);
            using var db = new QcManagmentContext();
            var reviews = db.SigmaReviews.AsNoTracking().Where(r => r.State == ReviewStage.Approved &&
                r.PeriodEnd >= from && r.PeriodEnd < until &&
                !db.SigmaReviews.Any(v => v.FileId == r.FileId && v.State == ReviewStage.Approved && v.StepNo > r.StepNo));
            foreach (var review in reviews.AsEnumerable())
            {
                var snapshot = JsonSerializer.Deserialize<SigmaSnapshot>(review.Payload)
                    ?? throw new InvalidOperationException($"Không đọc được {review.Code}");
                int index = 0;
                foreach (var group in snapshot.Rows.GroupBy(x => x.Seq))
                {
                    var row = group.OrderBy(x => !x.Score.HasValue).ThenBy(x => x.Score).First();
                    var issue = string.Join(" · ", group.Where(x => !x.Score.HasValue)
                        .Select(x => string.IsNullOrWhiteSpace(x.QcRules) ? "Thiếu dữ liệu" : x.QcRules));
                    var plan = snapshot.Plans.FirstOrDefault(p => p.Sequence == group.Key);
                    if (plan == null && snapshot.Plans.ElementAtOrDefault(index) is { Sequence: null } old &&
                        old.Identity == $"{group.Key}. {row.DeviceName} · {row.TestName}") plan = old;
                    index++;
                    _entries.Add(new Entry(review.Id, review.Code, review.PeriodStart, review.PeriodEnd,
                        Key(row.DeviceId, row.DeviceName), Key(row.TestId, row.TestName), row, issue, plan));
                }
            }
        }

        private static Entry[] Latest(IEnumerable<Entry> entries) => entries
            .GroupBy(x => (x.DeviceKey, x.TestKey))
            .Select(g => g.OrderByDescending(x => x.End).ThenByDescending(x => x.Id).First()).ToArray();

        private static SigmaDistribution Stats(string label, IEnumerable<Entry> entries)
        {
            var rows = Latest(entries);
            int valid = rows.Count(x => x.Score.HasValue);
            int low = rows.Count(x => x.Score < 3);
            return new SigmaDistribution(label, rows.Length, valid, rows.Length - valid,
                rows.Count(x => x.Score.HasValue && x.Issue.Length > 0), low,
                rows.Count(x => x.Score is >= 3 and < 4), rows.Count(x => x.Score is >= 4 and < 5),
                rows.Count(x => x.Score is >= 5 and < 6), rows.Count(x => x.Score >= 6),
                valid == 0 ? "—" : $"{100.0 * low / valid:0.#}%");
        }

        public (List<SigmaDistribution> Stats, List<SigmaSummaryLine> Lines, List<SigmaActionLine> Actions, string Overview)
            Build(string device)
        {
            var selected = _entries.Where(x => device == "" || x.DeviceKey == device).ToArray();
            var period = selected.Where(x => x.End >= _start).ToArray();
            var current = Latest(period);
            var previous = _start.AddMonths(-_months);
            var stats = new List<SigmaDistribution>
            {
                Stats(Label, current),
                Stats($"Kỳ trước ({previous:MM/yyyy} – {_start.AddDays(-1):MM/yyyy})", selected.Where(x => x.End < _start))
            };
            int step = _months == 12 ? 3 : 1;
            for (int i = 0; i < _months; i += step)
            {
                var start = _start.AddMonths(i);
                stats.Add(Stats(step == 3 ? $"Quý {i / 3 + 1}" : $"Tháng {start:MM/yyyy}",
                    period.Where(x => x.End >= start && x.End < start.AddMonths(step))));
            }
            foreach (var g in current.GroupBy(x => x.DeviceKey).OrderBy(g => g.First().Row.DeviceName))
                stats.Add(Stats(g.OrderByDescending(x => x.End).First().Row.DeviceName, g));

            var lines = current.OrderBy(x => x.Score).ThenBy(x => x.Row.DeviceName).ThenBy(x => x.Row.TestName)
                .Select(x => new SigmaSummaryLine(x.Row.DeviceName, x.Row.TestName, x.Row.Level,
                    x.Score?.ToString("0.##") ?? "—", string.Join(" · ", new[] { x.Row.Grade, x.Issue }
                        .Where(t => !string.IsNullOrWhiteSpace(t))), x.Period, x.Code)).ToList();
            var actions = new List<SigmaActionLine>();
            foreach (var x in period.OrderBy(x => x.End).ThenBy(x => x.Id))
            {
                var p = x.Plan;
                if (p == null) continue;
                if (p.HasInput) actions.Add(new SigmaActionLine(x.Row.DeviceName, x.Row.TestName, p.Ticket,
                    p.Action, $"{p.Owner} {p.Deadline}".Trim(), "Kế hoạch", x.Code));
                if (p.Assessment is SigmaAssessment a) actions.Add(new SigmaActionLine(x.Row.DeviceName,
                    x.Row.TestName, a.Ticket, a.Action, a.Completed.ToString("dd/MM/yyyy"), a.Outcome, x.Code + " / gốc " + a.ReportCode));
            }
            string overview = $"{period.Select(x => x.Id).Distinct().Count()} hồ sơ đã duyệt    |    " +
                $"{stats[0].Valid}/{stats[0].Total} cặp máy–xét nghiệm có Sigma    |    {stats[0].Low} dưới 3σ    |    " +
                $"{period.Count(x => x.Plan?.HasInput == true)} kế hoạch    |    {period.Count(x => x.Plan?.Assessment != null)} lượt đánh giá lại";
            return (stats, lines, actions, overview);
        }
    }
}
