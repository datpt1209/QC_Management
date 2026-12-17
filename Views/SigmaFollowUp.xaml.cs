using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;

namespace QC_Management.Views
{
    public sealed record SigmaChange(string Level, string Tea, string Before, string After, string Delta, string Note)
    {
        public override string ToString() => $"{Level} · TEa (%) {Tea} · σ {Before} → {After} · Δσ {Delta} · {Note}";
    }

    public sealed record SigmaAssessment(int SourceId, string ReportCode, string Period, string Ticket,
        string Action, DateTime Completed, List<SigmaChange> Changes, string Outcome, string Evidence)
    {
        public override string ToString() =>
            $"Phiếu {Ticket} · {ReportCode} · Kỳ gốc {Period}\n{Action} · Hoàn tất {Completed:dd/MM/yyyy}\n" +
            string.Join(Environment.NewLine, Changes) + $"\n{Outcome} — {Evidence}";
    }

    public partial class SigmaFollowUp : Window
    {
        private sealed record Source(SigmaReview Review, SigmaReportWindow.Plan Plan, List<SigmaReportItem> Rows)
        {
            public string Label => $"{Review.Period} · {Review.Code} · " +
                (string.IsNullOrWhiteSpace(Plan.Ticket) ? "Kế hoạch chưa có mã phiếu" : $"Phiếu {Plan.Ticket}");
        }

        private readonly List<SigmaReportItem> _current;
        private readonly SigmaAssessment? _original;
        private readonly DateTime _start;
        public SigmaAssessment? Result { get; private set; }

        public SigmaFollowUp(SigmaReportWindow.Plan plan, List<SigmaReportItem> current, DateTime start, DateTime end)
        {
            InitializeComponent();
            _current = current;
            _original = plan.Assessment;
            _start = start.Date;
            Heading.Text = $"{plan.Identity} · Kỳ sau {start:dd/MM/yyyy} – {end:dd/MM/yyyy}";
            Remove.IsEnabled = _original != null;
            Completed.DisplayDateEnd = start.Date.AddDays(-1);
            var options = FindSources(current.First(), _start);
            Sources.ItemsSource = options;
            Sources.SelectedItem = options.FirstOrDefault(x => x.Review.Id == _original?.SourceId) ?? options.FirstOrDefault();
            if (options.Count == 0)
                Details.Text = "Không có kế hoạch phù hợp. Kiểm tra kỳ, hồ sơ đã duyệt và hành động trong kỳ gốc.";
        }

        private static List<Source> FindSources(SigmaReportItem current, DateTime start)
        {
            using var db = new QcManagmentContext();
            var options = new List<Source>();
            var candidates = db.SigmaReviews.AsNoTracking().Where(r => r.State == ReviewStage.Approved &&
                r.PeriodEnd < start && !db.SigmaReviews.Any(v => v.FileId == r.FileId &&
                    v.State == ReviewStage.Approved && v.StepNo > r.StepNo))
                .OrderByDescending(r => r.PeriodEnd).ThenByDescending(r => r.Id);
            foreach (var row in candidates.AsEnumerable())
            {
                var data = JsonSerializer.Deserialize<SigmaSnapshot>(row.Payload);
                if (data == null) continue;
                var groups = data.Rows.GroupBy(i => i.Seq).ToArray();
                for (int i = 0; i < Math.Min(groups.Length, data.Plans.Count); i++)
                {
                    var first = groups[i].First();
                    bool match = current.DeviceId.HasValue && first.DeviceId.HasValue
                        ? first.DeviceId == current.DeviceId && first.TestId == current.TestId
                        : first.DeviceName == current.DeviceName && first.TestName == current.TestName;
                    if (data.Plans[i].Sequence is string seq && seq != groups[i].Key) continue;
                    if (!match || string.IsNullOrWhiteSpace(data.Plans[i].Action)) continue;
                    options.Add(new Source(row, data.Plans[i], groups[i].ToList()));
                }
            }
            return options;
        }

        private static List<SigmaChange> Compare(List<SigmaReportItem> before, List<SigmaReportItem> after)
        {
            var rows = before.Concat(after).Where(r => r.Score.HasValue).ToArray();
            bool legacy = rows.Any(r => r.LevelId == null);
            string Key(SigmaReportItem r) => legacy ? r.Level.Trim() : r.LevelId.ToString()!;
            var changes = new List<SigmaChange>();
            foreach (var group in rows.GroupBy(Key))
            {
                var left = group.Where(before.Contains).ToArray();
                var right = group.Where(after.Contains).ToArray();
                var a = left.FirstOrDefault();
                var b = right.FirstOrDefault();
                string delta = "—";
                string note;
                if (left.Length > 1 || right.Length > 1) note = "Trùng Level, cần đối chiếu";
                else if (a == null || b == null) note = "Thiếu kết quả một kỳ";
                else if (string.IsNullOrWhiteSpace(a.Tea) || string.IsNullOrWhiteSpace(b.Tea))
                    note = "Thiếu TEa";
                else if (a.TeaValue.HasValue && b.TeaValue.HasValue ? a.TeaValue != b.TeaValue : a.Tea != b.Tea)
                    note = "TEa thay đổi";
                else
                {
                    double d = Math.Round(b.Score!.Value - a.Score!.Value, 2);
                    delta = d.ToString("+0.##;-0.##;0");
                    note = d > 0 ? "Tăng" : d < 0 ? "Giảm" : "Không đổi";
                    if (legacy) note += " · Ghép theo tên Level";
                }
                changes.Add(new SigmaChange((b ?? a)!.Level, $"{a?.Tea ?? "—"} / {b?.Tea ?? "—"}",
                    a?.Sigma ?? "—", b?.Sigma ?? "—", delta, note));
            }
            if (before.Concat(after).Any(r => !r.Score.HasValue))
                changes.Add(new SigmaChange("Thiếu dữ liệu", "—", "—", "—", "—", "Xem lý do trong hồ sơ gốc và kỳ sau"));
            return changes;
        }

        private void Choose(object sender, SelectionChangedEventArgs e)
        {
            if (Sources.SelectedItem is not Source source) return;
            Details.Text = $"{source.Plan.Action} · Phụ trách {source.Plan.Owner} · Hạn {source.Plan.Deadline}";
            Comparison.ItemsSource = Compare(source.Rows, _current);
            Completed.SelectedDate = null;
            bool gap = source.Review.PeriodEnd.AddDays(1) < _start;
            Completed.IsEnabled = gap;
            Completed.DisplayDateStart = gap ? source.Review.PeriodEnd.AddDays(1) : null;
            if (!gap) Details.Text += " · Không có ngày trống giữa hai kỳ. Chọn kỳ sau muộn hơn.";
            bool same = source.Review.Id == _original?.SourceId;
            if (same) Completed.SelectedDate = _original!.Completed;
            Outcome.SelectedItem = Outcome.Items.Cast<ComboBoxItem>().FirstOrDefault(x =>
                same && x.Content.ToString() == _original!.Outcome);
            Evidence.Text = same ? _original!.Evidence : "";
        }

        private void Inspect(object sender, RoutedEventArgs e)
        {
            if (Sources.SelectedItem is not Source source) return;
            var row = source.Review;
            var data = JsonSerializer.Deserialize<SigmaSnapshot>(row.Payload);
            if (data == null) return;
            var report = new SigmaReportWindow(data.Rows, row.Device, row.PeriodStart, row.PeriodEnd) { Owner = this };
            report.Restore(row, false, data);
            report.ShowDialog();
        }

        private void Apply(object sender, RoutedEventArgs e)
        {
            if (Sources.SelectedItem is not Source source || Completed.SelectedDate is not DateTime date ||
                date <= source.Review.PeriodEnd || date >= _start || date > DateTime.Today ||
                Outcome.SelectedItem is not ComboBoxItem choice || string.IsNullOrWhiteSpace(Evidence.Text))
            {
                MessageBox.Show(this, "Chọn hồ sơ, ngày hoàn tất hợp lệ, kết luận và nhập căn cứ đánh giá.");
                return;
            }
            var changes = Compare(source.Rows, _current);
            if (changes.All(c => c.Delta == "—") && Outcome.SelectedIndex != 0)
            {
                MessageBox.Show(this, "Chưa có Level so sánh được. Hãy chọn Cần theo dõi thêm.");
                return;
            }
            Result = new SigmaAssessment(source.Review.Id, source.Review.Code, source.Review.Period,
                string.IsNullOrWhiteSpace(source.Plan.Ticket) ? "chưa ghi mã" : source.Plan.Ticket,
                source.Plan.Action, date, changes, choice.Content.ToString()!, Evidence.Text.Trim());
            DialogResult = true;
        }

        private void Unlink(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
