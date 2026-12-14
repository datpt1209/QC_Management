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
        public sealed record PeriodFilter(int Days, string Name);
        public sealed record Bar(string Label, int Count, int Maximum);
        public sealed record DeviceBar(string Name, int Passed, int Failed, int Pending)
        {
            public int Evaluated => Passed + Failed;
            public int Total => Evaluated + Pending;
            public string Summary => $"{Passed} đạt · {Failed} có lỗi · {Pending} chưa đánh giá";
        }

        public sealed record Dashboard(
            int Total, string PassRate, int OpenIncidents,
            int Passed, int Failed, int Pending,
            SeriesCollection Outcome, SeriesCollection Trend, string[] Dates,
            DeviceBar[] Devices, Bar[] Tests, Bar[] Rules, Bar[] Statuses, string Hint);

        private sealed record QcRow(int DeviceId, string Device, int TestId, string Test,
            DateTime Date, bool? OutOfRange, string? Westgard)
        {
            public bool Failed => OutOfRange == true || !string.IsNullOrWhiteSpace(Westgard);
            public bool Passed => OutOfRange == false && !Failed;
        }

        public DeviceFilter[] Devices { get; private set; } = new DeviceFilter[] { new(null, "Tất cả thiết bị") };
        public PeriodFilter[] Periods { get; } = new PeriodFilter[] { new(7, "7 ngày"), new(14, "14 ngày"), new(30, "30 ngày") };
        public DeviceFilter? SelectedDevice { get; set; }
        public PeriodFilter? SelectedPeriod { get; set; }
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
            SelectedPeriod = Periods[0];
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
            var days = SelectedPeriod?.Days ?? 7;
            var today = DateTime.Today;
            var start = today.AddDays(1 - days);
            var end = today.AddDays(1);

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
                        && (r.Result1.HasValue || (r.TempResult != null && r.TempResult.Trim() != "")));
                if (deviceId is int id) resultsQuery = resultsQuery.Where(r => r.IdDevice == id);
                var results = await resultsQuery.Select(r => new QcRow(r.IdDevice, r.IdDeviceNavigation.Name, r.IdTest,
                        r.IdTestNavigation.Name, r.DateRun, r.IsOutRange, r.WestgardRule))
                    .ToListAsync();
                var openQuery = db.InternalErrors.AsNoTracking().Where(e => !e.IsResolved);
                if (deviceId is int openDeviceId)
                    openQuery = openQuery.Where(e => (e.DeviceId ?? (int?)e.ErroneousResult!.IdDevice) == openDeviceId);
                var openStatuses = await openQuery.Select(e => e.Status).ToListAsync();

                Snapshot = BuildDashboard(results, openStatuses, today, start, days);
                OnPropertyChanged(nameof(Snapshot));
                LoadStatus = "";
                await LoadSecondaryAsync(db, today, deviceId);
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

        private static Dashboard BuildDashboard(List<QcRow> results, List<string?> openStatuses,
            DateTime today, DateTime start, int days)
        {
            var todayRows = results.Where(r => r.Date.Date == today).ToArray();
            var failed = todayRows.Count(r => r.Failed);
            var passed = todayRows.Count(r => r.Passed);
            var pending = todayRows.Length - failed - passed;
            var failures = results.Where(r => r.Failed).ToArray();
            var dailyFailures = failures.GroupBy(r => r.Date.Date)
                .ToDictionary(group => group.Key, group => group.Count());
            var dates = Enumerable.Range(0, days).Select(offset => start.AddDays(offset)).ToArray();
            var trend = new SeriesCollection
            {
                new LineSeries
                {
                    Title = "Lượt QC có lỗi",
                    Values = new ChartValues<int>(dates.Select(date => dailyFailures.GetValueOrDefault(date))),
                    Stroke = Brushes.MediumVioletRed,
                    Fill = Brushes.Transparent,
                    LineSmoothness = 0
                }
            };

            var outcome = new SeriesCollection();
            AddSlice(outcome, "Đạt", passed, Brushes.Teal);
            AddSlice(outcome, "Có lỗi", failed, Brushes.MediumVioletRed);
            AddSlice(outcome, "Chưa đánh giá", pending, Brushes.LightSlateGray);

            var byDevice = todayRows.GroupBy(r => new { r.DeviceId, r.Device })
                .OrderBy(group => group.Key.Device)
                .Select(group =>
                {
                    var devicePassed = group.Count(r => r.Passed);
                    var deviceFailed = group.Count(r => r.Failed);
                    return new DeviceBar(group.Key.Device, devicePassed, deviceFailed,
                        group.Count() - devicePassed - deviceFailed);
                }).ToArray();

            var tests = failures.GroupBy(r => new { r.TestId, r.Test })
                .Select(group => (Label: group.Key.Test, Count: group.Count()));
            var rules = failures.SelectMany(r => (r.Westgard ?? "").Split(',',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase))
                .GroupBy(rule => rule, StringComparer.OrdinalIgnoreCase)
                .Select(group => (Label: group.Key, Count: group.Count()));
            var statuses = openStatuses.GroupBy(status => string.IsNullOrWhiteSpace(status)
                    ? "Đang chờ" : status.Trim())
                .Select(group => (Label: group.Key, Count: group.Count()));

            return new Dashboard(todayRows.Length,
                passed + failed == 0 ? "—" : $"{(double)passed / (passed + failed):P1}",
                openStatuses.Count, passed, failed, pending, outcome, trend,
                dates.Select(date => date.ToString("dd/MM")).ToArray(),
                byDevice, BuildBars(tests, 5), BuildBars(rules, int.MaxValue),
                BuildBars(statuses, int.MaxValue),
                results.Count == 0 ? "Chưa có kết quả IQC trong phạm vi đã chọn." : "");
        }

        private static Bar[] BuildBars(IEnumerable<(string Label, int Count)> counts, int limit)
        {
            var ranked = counts.OrderByDescending(item => item.Count).ThenBy(item => item.Label)
                .Take(limit).ToArray();
            return ranked.Select(item => new Bar(item.Label, item.Count, ranked[0].Count)).ToArray();
        }

        private static void AddSlice(SeriesCollection chart, string title, int count, Brush fill)
        {
            if (count > 0)
                chart.Add(new PieSeries { Title = title, Values = new ChartValues<int> { count }, Fill = fill });
        }
    }
}
