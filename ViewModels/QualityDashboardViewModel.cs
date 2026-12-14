using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;

namespace QC_Management.ViewModels
{
    public sealed class QualityDashboardViewModel : BaseViewModel
    {
        public sealed record DeviceFilter(int? Id, string Name);
        public sealed record Bar(string Label, int Count, int Maximum);
        public enum State { Failed, Warning, Pending, Missing, Passed }
        public sealed record Segment(double Height, Brush Color, string Label);
        public sealed record Column(string Name, State Status, Segment[] Parts, string Summary);
        public sealed record Dashboard(Column[] Columns, Bar[] Errors, int Waiting, int Approval,
            int WithoutForm, SeriesCollection Actions)
        {
            public int Total => Columns.Length;
            public int Passed => Columns.Count(c => c.Status == State.Passed);
            public int Failed => Columns.Count(c => c.Status == State.Failed);
            public int Warning => Columns.Count(c => c.Status == State.Warning);
            public int Missing => Columns.Count(c => c.Status == State.Missing);
            public int Pending => Columns.Count(c => c.Status == State.Pending);
            public int ErrorCount => Errors.Sum(e => e.Count);
            public int Forms => Waiting + Approval;
            public string PendingNote => Pending == 0 ? "" : $" · {Pending} máy chưa đánh giá đủ";
        }

        private sealed record QcRow(int DeviceId, DateTime Date, bool? OutOfRange, string? Rule)
        {
            public State Status => OutOfRange == true ? State.Failed
                : !string.IsNullOrWhiteSpace(Rule) ? (string.Equals(Rule.Trim(), "1_2S",
                    StringComparison.OrdinalIgnoreCase) ? State.Warning : State.Failed)
                : OutOfRange == false ? State.Passed : State.Pending;
        }

        public DateTime SelectedDate { get; set; } = DateTime.Today;
        public DeviceFilter[] Devices { get; private set; } = new DeviceFilter[] { new(null, "Tất cả thiết bị") };
        public DeviceFilter? SelectedDevice { get; set; }
        public Dashboard? Snapshot { get; private set; }
        public string LotSummary { get; private set; } = "";
        public string EqaSummary { get; private set; } = "";
        public string LoadStatus { get; private set; } = "";
        public bool CanChangeFilters => !_loading;
        public ICommand LoadCommand { get; }
        private bool _loading;

        public QualityDashboardViewModel()
        {
            SelectedDevice = Devices[0];
            LoadCommand = new RelayCommand<object>(_ => true, async _ => await LoadAsync());
        }

        private async Task LoadAsync()
        {
            if (_loading) return;
            _loading = true;
            OnPropertyChanged(nameof(CanChangeFilters));
            LoadStatus = "Đang tải dữ liệu QC…";
            OnPropertyChanged(nameof(LoadStatus));

            var deviceId = SelectedDevice?.Id;
            var start = SelectedDate.Date;
            var end = start.AddDays(1);

            try
            {
                using var db = new QcManagmentContext();
                var deviceList = await db.Devices.AsNoTracking()
                    .OrderBy(d => d.Name).Select(d => new DeviceFilter(d.Id, d.Name)).ToListAsync();
                Devices = deviceList.Prepend(new DeviceFilter(null, "Tất cả thiết bị")).ToArray();
                SelectedDevice = Devices.FirstOrDefault(d => d.Id == deviceId) ?? Devices[0];
                OnPropertyChanged(nameof(Devices));
                OnPropertyChanged(nameof(SelectedDevice));

                deviceId = SelectedDevice?.Id;
                var resultsQuery = db.Results.AsNoTracking()
                    .Where(r => r.DateRun >= start && r.DateRun < end && r.IsExclude != true
                        && (r.Result1.HasValue || !string.IsNullOrWhiteSpace(r.QualitativeResult) || (r.TempResult != null && r.TempResult.Trim() != "")));
                if (deviceId is int id) resultsQuery = resultsQuery.Where(r => r.IdDevice == id);
                var results = await resultsQuery.Select(r => new QcRow(r.IdDevice, r.DateRun,
                    r.IsOutRange, r.WestgardRule)).ToListAsync();
                var byDevice = results.ToLookup(r => r.DeviceId);
                var columns = deviceList.Where(d => deviceId == null || d.Id == deviceId)
                    .Select(d => BuildColumn(d.Name, byDevice[d.Id!.Value].ToArray()))
                    .OrderBy(c => c.Status).ThenBy(c => c.Name).ToArray();

                var errors = db.InternalErrors.AsNoTracking();
                if (deviceId is int filter)
                    errors = errors.Where(e => (e.DeviceId ?? (int?)e.ErroneousResult!.IdDevice) == filter);
                var daily = await errors.Where(e => e.CreatedAt >= start && e.CreatedAt < end)
                    .Select(e => new { Id = e.DeviceId ?? (int?)e.ErroneousResult!.IdDevice,
                        Name = e.Device!.Name ?? e.ErroneousResult!.IdDeviceNavigation.Name })
                    .ToListAsync();
                var groups = daily.GroupBy(e => e.Id).OrderByDescending(g => g.Count()).ToArray();
                var bars = groups.Select(g => new Bar(g.First().Name ?? "Chưa rõ thiết bị",
                    g.Count(), groups[0].Count())).ToArray();

                // Open work spans all dates. An error with no form is not a draft form.
                var open = errors.Where(e => !e.IsResolved);
                var withoutForm = await open.CountAsync(e => !e.CorrectiveActions.Any());
                var forms = await open.SelectMany(e => e.CorrectiveActions)
                    .Select(a => a.ApprovalStatus).ToListAsync();
                var waiting = forms.Count(a => a == "Chưa gửi duyệt" || a == "Yêu cầu bổ sung");
                var approval = forms.Count(a => a == "Chờ phê duyệt");
                var chart = new SeriesCollection();
                AddSlice(chart, "Chờ thực hiện", waiting, Brushes.DarkOrange);
                AddSlice(chart, "Chờ phê duyệt", approval, Brushes.DodgerBlue);
                Snapshot = new Dashboard(columns, bars, waiting, approval, withoutForm, chart);
                OnPropertyChanged(nameof(Snapshot));
                LoadStatus = $"Kết quả ngày {start:dd/MM/yyyy} · Cập nhật {DateTime.Now:HH:mm:ss}" + Snapshot.PendingNote;
                await LoadSecondaryAsync(db, DateTime.Today, deviceId);
            }
            catch (Exception ex)
            {
                Snapshot = null;
                LotSummary = "";
                EqaSummary = "";
                LoadStatus = "Không tải được dữ liệu QC. Hãy kiểm tra kết nối và chọn Làm mới.";
                System.Diagnostics.Trace.TraceError(ex.ToString());
                OnPropertyChanged(nameof(Snapshot));
                OnPropertyChanged(nameof(LotSummary));
                OnPropertyChanged(nameof(EqaSummary));
            }
            finally
            {
                _loading = false;
                OnPropertyChanged(nameof(CanChangeFilters));
                OnPropertyChanged(nameof(LoadStatus));
            }
        }

        private async Task LoadSecondaryAsync(QcManagmentContext db, DateTime today, int? deviceId)
        {
            LotSummary = await ReadSummaryAsync(async () =>
            {
                var limit = today.AddDays(8);
                var count = await db.ControlInfos.AsNoTracking().CountAsync(lot =>
                    lot.Status && lot.ExpirationDate >= today && lot.ExpirationDate < limit
                    && lot.ControlInfoDetails.Any(d => d.Status == true
                        && (!deviceId.HasValue || d.IdDevice == deviceId)));
                return $"{count} LOT hết hạn trong 7 ngày tới";
            });
            OnPropertyChanged(nameof(LotSummary));

            EqaSummary = await ReadSummaryAsync(async () =>
            {
                var limit = today.AddDays(15);
                var count = await db.ExternalRounds.AsNoTracking().CountAsync(round =>
                    round.Status == 0 && round.SubmittedAt == null
                    && round.SubmissionDeadline >= today && round.SubmissionDeadline < limit);
                return $"{count} đợt sắp tới hạn gửi trong 14 ngày tới · Toàn khoa";
            });
            OnPropertyChanged(nameof(EqaSummary));
        }

        private static async Task<string> ReadSummaryAsync(Func<Task<string>> load)
        {
            try { return await load(); }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning(ex.ToString());
                return "Chưa tải được dữ liệu";
            }
        }

        private static Column BuildColumn(string name, QcRow[] rows)
        {
            const double height = 200;
            if (rows.Length == 0)
                return new Column(name, State.Missing,
                    new[] { new Segment(height, Brushes.SlateGray, "Chưa QC") }, name + " · Chưa có kết quả");

            var counts = rows.ToLookup(r => r.Status);
            var parts = new List<Segment>();
            void Add(State state, Brush color)
            {
                double ratio = (double)counts[state].Count() / rows.Length;
                if (ratio > 0)
                    parts.Add(new Segment(height * ratio, color, ratio >= 0.09 ? $"{ratio:P0}" : ""));
            }
            Add(State.Failed, Brushes.Crimson);
            Add(State.Warning, Brushes.DarkOrange);
            Add(State.Pending, Brushes.SteelBlue);
            Add(State.Passed, Brushes.SeaGreen);
            var summary = $"{name} · {rows.Length} kết quả · Gần nhất {rows.Max(r => r.Date):HH:mm}\n"
                + $"{counts[State.Passed].Count()} đạt · {counts[State.Warning].Count()} cảnh báo · "
                + $"{counts[State.Failed].Count()} không đạt · {counts[State.Pending].Count()} chưa đánh giá";
            return new Column(name, counts.OrderBy(g => g.Key).First().Key, parts.ToArray(), summary);
        }

        private static void AddSlice(SeriesCollection chart, string title, int count, Brush fill)
        {
            if (count > 0)
                chart.Add(new PieSeries { Title = title, Values = new ChartValues<int> { count }, Fill = fill });
        }
    }
}
