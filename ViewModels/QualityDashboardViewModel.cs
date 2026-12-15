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
        public sealed record Bar(string Label, int Count, int Maximum, string? Detail = null, bool WarningOnly = false)
        {
            public Brush Color => WarningOnly ? Brushes.DarkOrange : Brushes.Crimson;
        }
        public enum State { Failed, Warning, Pending, Passed }
        public sealed record Column(string Name, int Passed, int Warning, int Failed, int Pending, string Last,
            double? Baseline, int FirstFailures, int Remaining, int Unconfirmed, int[] Bands)
        {
            public int Total => Passed + Warning + Failed + Pending;
            public int Evaluated => Total - Pending;
            public double? ErrorRate => Evaluated == 0 ? null : (double)Failed / Evaluated;
            public double WarningRate => Evaluated == 0 ? 0 : (double)Warning / Evaluated;
            public int Scored => Bands.Sum();
            public string Summary => Total == 0 ? Name + " · Chưa có kết quả" :
                $"{Name} · {Total} kết quả · Gần nhất {Last}\n{Passed} đạt · {Warning} cảnh báo · {Failed} không đạt · {Pending} chưa đánh giá";
        }

        public sealed record SigmaPoint(SigmaMetric Metric, string Device, string Test, string Level)
        {
            public string Details => $"{Device} · {Test} · {Level} · Sigma {Metric.Sigma:0.####}\n" +
                $"{Metric.PeriodStart:dd/MM/yyyy} – {Metric.PeriodEnd:dd/MM/yyyy} · TEa {Metric.TEaPercent:0.##}% · " +
                $"Bias {Metric.BiasPercent:0.##}% (n={Metric.BiasN}) · CV {Metric.CvPercent:0.##}% · QGI {Metric.Qgi?.ToString("0.##") ?? "—"}";
        }

        public sealed record SigmaPeriod(string Name, SigmaPoint[] Points, string[] Missing);
        public sealed record SigmaData(Dictionary<int, SigmaPeriod[]> Periods, string Count, string[] Details)
        {
            public static SigmaData Empty(string message) => new(new(), "—", new[] { message });
        }

        // Dashboard scope only. Keep maintenance and unassigned records visible.
        private static IQueryable<int> InactiveDeviceIds(QcManagmentContext db) =>
            db.Devices.Where(d => d.DeviceStatus == Device.Inactive).Select(d => d.Id);

        private static async Task<SigmaData> ReadSigmaAsync(QcManagmentContext db, Dictionary<int, string> devices, int? filter)
        {
            try
            {
                var inactive = InactiveDeviceIds(db);
                var metrics = await db.SigmaMetrics.AsNoTracking()
                    .Where(m => !inactive.Contains(m.IdDevice))
                    .Where(m => !filter.HasValue || m.IdDevice == filter.Value).ToListAsync();
                var tests = await db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name);
                var levels = await db.LevelQcs.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name);
                var mapped = await db.DeviceTests.AsNoTracking()
                    .Where(d => !inactive.Contains(d.IdDevice) && d.IdTestNavigation.TestType == 2 && (!filter.HasValue || d.IdDevice == filter.Value))
                    .Select(d => new { d.IdDevice, d.IdTest }).Distinct().ToListAsync();
                var byDevice = metrics.Where(m => double.IsFinite(m.Sigma)).ToLookup(m => m.IdDevice);
                var configured = mapped.ToLookup(d => d.IdDevice, d => d.IdTest);
                var periods = new Dictionary<int, SigmaPeriod[]>();
                var missing = new List<string>();
                foreach (var device in devices)
                {
                    string[] Missing(IEnumerable<int> present) => configured[device.Key].Except(present)
                        .Select(id => tests.GetValueOrDefault(id, $"#{id}")).OrderBy(n => n).ToArray();
                    var history = byDevice[device.Key].GroupBy(m => (Start: m.PeriodStart.Date, End: m.PeriodEnd.Date))
                        .OrderByDescending(g => g.Key.End).ThenByDescending(g => g.Max(m => m.ComputedAt))
                        .Select(g =>
                        {
                            var points = g.GroupBy(m => (m.IdTest, m.IdLevel))
                                .Select(set => set.OrderByDescending(m => m.ComputedAt).ThenByDescending(m => m.Id).First())
                                .Select(m => new SigmaPoint(m, device.Value, tests.GetValueOrDefault(m.IdTest, $"#{m.IdTest}"),
                                    m.IdLevel is int id ? levels.GetValueOrDefault(id, $"#{id}") : "Chung"))
                                .OrderBy(p => p.Test).ThenBy(p => p.Metric.IdLevel).ToArray();
                            return new SigmaPeriod($"{g.Key.Start:dd/MM/yyyy} – {g.Key.End:dd/MM/yyyy}", points,
                                Missing(points.Select(p => p.Metric.IdTest)));
                        }).ToArray();
                    periods[device.Key] = history;
                    var latest = history.FirstOrDefault();
                    var absent = latest?.Missing ?? Missing(Array.Empty<int>());
                    if (absent.Length > 0)
                        missing.Add($"{device.Value} · {latest?.Name ?? "Chưa có kỳ"} · {absent.Length} XN chưa có Sigma\n{string.Join(", ", absent)}");
                }
                var current = periods.Values.Where(p => p.Length > 0).SelectMany(p => p[0].Points).ToArray();
                var low = current.Where(p => p.Metric.Sigma < 3).OrderBy(p => p.Metric.Sigma).ToArray();
                var lines = low.Select(p => p.Details).ToList();
                if (current.Length == 0) lines.Add("Chưa có dữ liệu Sigma đã lưu.");
                else if (low.Length == 0) lines.Add("Không có kết quả Sigma dưới 3 trong các kỳ gần nhất.");
                if (missing.Count > 0) lines.Add("Xét nghiệm định lượng chưa có dữ liệu · Không tính vào Sigma < 3");
                lines.AddRange(missing);
                return new SigmaData(periods, current.Length == 0 ? "—" : low.Length.ToString(), lines.ToArray());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning(ex.ToString());
                return SigmaData.Empty("Không tải được dữ liệu Sigma.");
            }
        }

        public sealed record Dashboard(Column[] Columns, Bar[] Errors, int Waiting, int Approval,
            int WithoutForm, SeriesCollection Actions, int OpenCount, Bar[] ViolatingTests,
            SeriesCollection Trend, string[] Dates, ScoreDevice[] ScoreDevices, DateTime Day, SigmaData Sigma)
        {
            public string Coverage => $"{Columns.Count(c => c.Total > 0)}/{Columns.Length}";
            public string ErrorRate => Columns.Sum(c => c.Evaluated) == 0 ? "—" :
                $"{(double)Columns.Sum(c => c.Failed) / Columns.Sum(c => c.Evaluated):P1}";
            public int ErrorCount => Errors.Sum(e => e.Count);
            public int Forms => Waiting + Approval;
            public string Note => $" · {Columns.Length} máy · {Columns.Count(c => c.Total == 0)} chưa QC · {Columns.Sum(c => c.Pending)} kết quả chưa đánh giá";
        }

        public sealed record ScoreDevice(int? Id, string Name, Score[] Points);
        public sealed record Score(int Id, int TestId, string Test, int LevelId, string Level,
            int? ControlId, string? Lot, DateTime Run, int? RunIndex, double? Z, string? Rule);

        private sealed record QcRow(int DeviceId, DateTime Date, bool? OutOfRange, string? Rule, Score Point)
        {
            public State Status => Classify(OutOfRange, Rule);
        }

        private static State Classify(bool? outside, string? rule) =>
            outside == true ? State.Failed
            : !string.IsNullOrWhiteSpace(rule) ? (string.Equals(rule.Trim(), "1_2S",
                StringComparison.OrdinalIgnoreCase) ? State.Warning : State.Failed)
            : outside == false ? State.Passed : State.Pending;

        public DateTime SelectedDate { get; set; } = DateTime.Today;
        public DeviceFilter[] Devices { get; private set; } = new DeviceFilter[] { new(null, "Tất cả thiết bị") };
        public DeviceFilter? SelectedDevice { get; set; }
        public Dashboard? Snapshot { get; private set; }
        public string LotCount { get; private set; } = "—";
        public string RoundCount { get; private set; } = "—";
        public string[] OpenDetails { get; private set; } = Array.Empty<string>();
        public string[] ApprovalDetails { get; private set; } = Array.Empty<string>();
        public System.Windows.GridLength EqaPass { get; private set; }
        public System.Windows.GridLength EqaReview { get; private set; }
        public System.Windows.GridLength EqaFail { get; private set; }
        public System.Windows.GridLength EqaOther { get; private set; }

        private void SetEqaCounts(int passed, int review, int failed, int other)
        {
            System.Windows.GridLength Weight(int n) => new(n, System.Windows.GridUnitType.Star);
            EqaPass = Weight(passed);
            EqaReview = Weight(review);
            EqaFail = Weight(failed);
            EqaOther = Weight(other);
            OnPropertyChanged(nameof(EqaPass));
            OnPropertyChanged(nameof(EqaReview));
            OnPropertyChanged(nameof(EqaFail));
            OnPropertyChanged(nameof(EqaOther));
        }

        public string EqaResults { get; private set; } = "";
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
            SetEqaCounts(0, 0, 0, 0);
            LotCount = RoundCount = "—";
            EqaResults = LotSummary = EqaSummary = "";
            OnPropertyChanged(nameof(LotCount));
            OnPropertyChanged(nameof(RoundCount));
            OnPropertyChanged(nameof(EqaResults));
            OnPropertyChanged(nameof(CanChangeFilters));
            LoadStatus = "Đang tải dữ liệu QC…";
            OnPropertyChanged(nameof(LoadStatus));

            var deviceId = SelectedDevice?.Id;
            var start = SelectedDate.Date;
            var end = start.AddDays(1);

            try
            {
                using var db = new QcManagmentContext();
                var inactive = InactiveDeviceIds(db);
                var deviceList = await db.Devices.AsNoTracking()
                    .Where(d => !inactive.Contains(d.Id))
                    .OrderBy(d => d.Name).Select(d => new DeviceFilter(d.Id, d.Name)).ToListAsync();
                Devices = deviceList.Prepend(new DeviceFilter(null, "Tất cả thiết bị")).ToArray();
                SelectedDevice = Devices.FirstOrDefault(d => d.Id == deviceId) ?? Devices[0];
                OnPropertyChanged(nameof(Devices));
                OnPropertyChanged(nameof(SelectedDevice));

                deviceId = SelectedDevice?.Id;
                var resultsQuery = db.Results.AsNoTracking()
                    .Where(r => !inactive.Contains(r.IdDevice) && r.DateRun < end && r.IsExclude != true
                        && (r.Result1.HasValue || !string.IsNullOrWhiteSpace(r.QualitativeResult) || (r.TempResult != null && r.TempResult.Trim() != "")));
                if (deviceId is int id) resultsQuery = resultsQuery.Where(r => r.IdDevice == id);
                // Pooled failure rate over the preceding 30 calendar days, excluding the selected date.
                var since = start.AddDays(-30);
                var history = await resultsQuery.Where(r => r.DateRun >= since && r.DateRun < start)
                    .GroupBy(r => new { r.IdDevice, r.IsOutRange, r.WestgardRule })
                    .Select(g => new { g.Key.IdDevice, g.Key.IsOutRange, g.Key.WestgardRule, N = g.Count() })
                    .ToListAsync();
                var baseline = history.Select(h => new { h.IdDevice, h.N, Status = Classify(h.IsOutRange, h.WestgardRule) })
                    .Where(h => h.Status != State.Pending).GroupBy(h => h.IdDevice)
                    .ToDictionary(g => g.Key, g => (double?)g.Where(h => h.Status == State.Failed).Sum(h => h.N) / g.Sum(h => h.N));
                var results = await resultsQuery.Where(r => r.DateRun >= start).Select(r => new QcRow(r.IdDevice, r.DateRun,
                    r.IsOutRange, r.WestgardRule, new Score(r.Id, r.IdTest, r.IdTestNavigation.Name,
                        r.IdLevel, r.IdLevelNavigation.Name, r.IdControlDetail,
                        r.IdControlDetailNavigation!.Lot ?? r.IdControlDetailNavigation.IdControlInfoNavigation.Lot,
                        r.DateRun, r.IndexQc, r.ZScore, r.WestgardRule))).ToListAsync();
                var byDevice = results.ToLookup(r => r.DeviceId);
                var scope = deviceList.Where(d => deviceId == null || d.Id == deviceId).ToArray();
                var scoreDevices = scope.Select(d => new ScoreDevice(d.Id, d.Name,
                    byDevice[d.Id!.Value].Select(r => r.Point).ToArray())).ToArray();
                var columns = scope
                    .Select(d => BuildColumn(d.Name, byDevice[d.Id!.Value].ToArray(), baseline.GetValueOrDefault(d.Id.Value)))
                    .ToArray();

                var errors = db.InternalErrors.AsNoTracking()
                    .Where(e => !inactive.Any(retiredId => retiredId == (e.DeviceId ?? (int?)e.ErroneousResult!.IdDevice)));
                if (deviceId is int filter)
                    errors = errors.Where(e => (e.DeviceId ?? (int?)e.ErroneousResult!.IdDevice) == filter);
                var first = start.AddDays(-6);
                var week = await errors.Where(e => e.CreatedAt >= first && e.CreatedAt < end)
                    .Select(e => new { e.CreatedAt, Id = e.DeviceId ?? (int?)e.ErroneousResult!.IdDevice,
                        Name = e.Device!.Name ?? e.ErroneousResult!.IdDeviceNavigation.Name })
                    .ToListAsync();
                var dates = Enumerable.Range(0, 7).Select(i => first.AddDays(i)).ToArray();
                var trend = new SeriesCollection
                {
                    new LineSeries
                    {
                        Title = "Hồ sơ lỗi", LineSmoothness = 0, Stroke = Brushes.Crimson,
                        Fill = Brushes.Transparent, DataLabels = true,
                        Values = new ChartValues<int>(dates.Select(day => week.Count(e => e.CreatedAt.Date == day)))
                    }
                };
                // Count a result once even when multiple Westgard rules fired.
                var tests = results.Where(r => !string.IsNullOrWhiteSpace(r.Rule))
                    .GroupBy(r => r.Point.TestId)
                    .OrderByDescending(g => g.Count()).ThenBy(g => g.First().Point.Test).ToArray();
                var deviceNames = scope.ToDictionary(d => d.Id!.Value, d => d.Name);
                var testBars = tests.Select(group =>
                {
                    var name = group.First().Point.Test;
                    int warnings = group.Count(r => r.Status == State.Warning);
                    var details = group.GroupBy(r => r.DeviceId)
                        .Select(g => $"{deviceNames.GetValueOrDefault(g.Key)} · {g.Count()} KQ · " +
                            string.Join(", ", g.SelectMany(r => r.Rule!.Split(',',
                                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                                .Distinct(StringComparer.OrdinalIgnoreCase)));
                    string tip = $"{name} · {group.Count() - warnings} không đạt · {warnings} cảnh báo\n"
                        + string.Join("\n", details);
                    return new Bar(name, group.Count(), tests[0].Count(), tip, warnings == group.Count());
                }).ToArray();
                var groups = week.Where(e => e.CreatedAt >= start).GroupBy(e => e.Id).OrderByDescending(g => g.Count()).ToArray();
                var bars = groups.Select(g => new Bar(g.First().Name ?? "Chưa rõ thiết bị",
                    g.Count(), groups[0].Count())).ToArray();

                // Open work spans all dates. An error with no form is not a draft form.
                var open = errors.Where(e => !e.IsResolved);
                var incidents = await open.OrderByDescending(e => e.CreatedAt)
                    .Select(e => new { e.Id, e.CreatedAt, e.Status, e.Lot, e.WestgardDescription,
                        Device = e.Device!.Name ?? e.ErroneousResult!.IdDeviceNavigation.Name,
                        Test = e.Test!.Name ?? e.ErroneousResult!.IdTestNavigation.Name }).ToListAsync();
                var forms = await open.SelectMany(e => e.CorrectiveActions)
                    .Select(a => new { a.Id, a.InternalErrorId, a.ApprovalStatus }).ToListAsync();
                var linked = forms.Select(a => a.InternalErrorId).ToHashSet();
                var withoutForm = incidents.Count(e => !linked.Contains(e.Id));
                var waiting = forms.Count(a => a.ApprovalStatus == "Chưa gửi duyệt" || a.ApprovalStatus == "Yêu cầu bổ sung");
                var descriptions = incidents.ToDictionary(e => e.Id, e =>
                    $"{e.CreatedAt:dd/MM/yyyy HH:mm} · {e.Device} · {e.Test} · LOT {e.Lot} · {e.WestgardDescription} · {e.Status}");
                OpenDetails = incidents.Select(e => $"#{e.Id} · {descriptions[e.Id]}").ToArray();
                ApprovalDetails = forms.Where(a => a.ApprovalStatus == "Chờ phê duyệt")
                    .Select(a => $"Phiếu {a.Id:D4} · {descriptions.GetValueOrDefault(a.InternalErrorId)}").ToArray();
                var approval = ApprovalDetails.Length;
                var chart = new SeriesCollection();
                AddSlice(chart, "Chờ thực hiện", waiting, Brushes.DarkOrange);
                AddSlice(chart, "Chờ phê duyệt", approval, Brushes.DodgerBlue);
                Snapshot = new Dashboard(columns, bars, waiting, approval, withoutForm, chart,
                    incidents.Count, testBars, trend, dates.Select(d => d.ToString("dd/MM")).ToArray(), scoreDevices, start,
                    await ReadSigmaAsync(db, deviceNames, deviceId));
                OnPropertyChanged(nameof(Snapshot));
                LoadStatus = $"Kết quả ngày {start:dd/MM/yyyy} · Cập nhật {DateTime.Now:HH:mm:ss}" + Snapshot.Note;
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
            var inactive = InactiveDeviceIds(db);
            LotSummary = await ReadSummaryAsync(async () =>
            {
                var limit = today.AddDays(8);
                var lots = await db.ControlInfos.AsNoTracking().Where(lot =>
                    lot.Status && lot.ExpirationDate >= today && lot.ExpirationDate < limit
                    && lot.ControlInfoDetails.Any(d => d.Status == true
                        && (!d.IdDevice.HasValue || !inactive.Contains(d.IdDevice.Value))
                        && (!deviceId.HasValue || d.IdDevice == deviceId)))
                    .OrderBy(l => l.ExpirationDate).Select(l => new { l.Lot, l.ExpirationDate }).ToListAsync();
                LotCount = lots.Count.ToString();
                return lots.Count == 0 ? "Không có LOT sắp hết hạn" : string.Join("\n",
                    lots.Select(l => $"{l.Lot} · {l.ExpirationDate:dd/MM} · còn {(l.ExpirationDate.Date - today).Days} ngày"));
            });
            OnPropertyChanged(nameof(LotSummary));

            EqaSummary = await ReadSummaryAsync(async () =>
            {
                var limit = today.AddDays(15);
                var rounds = await db.ExternalRounds.AsNoTracking().Where(round =>
                    round.Status == 0 && round.SubmittedAt == null
                    && round.SubmissionDeadline >= today && round.SubmissionDeadline < limit)
                    .OrderBy(r => r.SubmissionDeadline)
                    .Select(r => new { r.ExternalProgram.Name, r.RoundCode, r.SubmissionDeadline }).ToListAsync();
                RoundCount = rounds.Count.ToString();
                return rounds.Count == 0 ? "Không có đợt sắp đến hạn" : string.Join("\n",
                    rounds.Select(r => $"{r.SubmissionDeadline:dd/MM} · {r.Name} · {r.RoundCode}"));
            });
            EqaResults = await ReadSummaryAsync(async () =>
            {
                var month = new DateTime(today.Year, today.Month, 1);
                var next = month.AddMonths(1);
                var values = await db.ExternalResults.AsNoTracking()
                    .Where(r => !r.IdDevice.HasValue || !inactive.Contains(r.IdDevice.Value))
                    .Where(r => r.DateRun >= month && r.DateRun < next)
                    .Select(r => r.Evaluation).ToListAsync();
                if (values.Count == 0) return "Chưa có kết quả";
                var passed = values.Count(v => v == "Đạt");
                var failed = values.Count(v => v == "Không đạt");
                var review = values.Count(v => v == "Xem xét");
                int other = values.Count - passed - failed - review;
                SetEqaCounts(passed, review, failed, other);
                return $"Đạt {passed} ({(double)passed / values.Count:P1}) · Xem xét {review} · Không đạt {failed}"
                    + (other > 0 ? $" · Khác hoặc chưa đánh giá {other}" : "");
            });
            OnPropertyChanged(nameof(EqaResults));
            OnPropertyChanged(nameof(LotCount));
            OnPropertyChanged(nameof(RoundCount));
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

        private static Column BuildColumn(string name, QcRow[] rows, double? baseline)
        {
            var counts = rows.ToLookup(r => r.Status);
            var bands = new int[4];
            foreach (var row in rows)
            {
                if (row.Point.Z is not double z || !double.IsFinite(z)) continue;
                double distance = Math.Abs(z);
                bands[distance <= 1 ? 0 : distance <= 2 ? 1 : distance <= 3 ? 2 : 3]++;
            }

            // Only follow groups whose first evaluated run failed. Do not pair unknown lots.
            int firstFailures = 0, remaining = 0, unconfirmed = 0;
            var series = rows.GroupBy(r => (r.Point.TestId, r.Point.LevelId, r.Point.ControlId,
                r.Point.Lot, Unknown: r.Point.ControlId == null ? r.Point.Id : 0));
            foreach (var group in series)
            {
                var ordered = group.OrderBy(r => r.Date).ThenBy(r => r.Point.RunIndex).ThenBy(r => r.Point.Id).ToArray();
                if (ordered.FirstOrDefault(r => r.Status != State.Pending)?.Status != State.Failed) continue;
                firstFailures++;
                if (ordered[^1].Status == State.Failed) remaining++;
                if (ordered[^1].Status is State.Pending or State.Warning) unconfirmed++;
            }
            return new Column(name, counts[State.Passed].Count(), counts[State.Warning].Count(),
                counts[State.Failed].Count(), counts[State.Pending].Count(),
                rows.Length == 0 ? "" : rows.Max(r => r.Date).ToString("HH:mm"),
                baseline, firstFailures, remaining, unconfirmed, bands);
        }

        private static void AddSlice(SeriesCollection chart, string title, int count, Brush fill)
        {
            if (count > 0)
                chart.Add(new PieSeries { Title = title, Values = new ChartValues<int> { count }, Fill = fill });
        }
    }
}
