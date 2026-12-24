using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using QC_Management.Services;
using QC_Management.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Controls = System.Windows.Controls;
using System.Windows.Media;
using System.Text.Json;

namespace QC_Management.ViewModels
{
    public class SixSigmaViewModel : BaseViewModel
    {
        public ObservableCollection<Device> Devices { get; } = new();

        public ObservableCollection<Test> Tests { get; } = new();

        public ObservableCollection<SigmaMetricRow> Metrics { get; } = new();

        private Device? _selectedDevice;

        public Device? SelectedDevice
        {
            get => _selectedDevice;
            set
            {
                if (_selectedDevice == value)
                    return;

                _selectedDevice = value;
                ResetResults();
                OnPropertyChanged();

                SelectedTest = null;
                _ = LoadTestsForDeviceAsync(value?.Id);
            }
        }

        private Test? _selectedTest;

        public Test? SelectedTest
        {
            get => _selectedTest;
            set
            {
                if (_selectedTest == value)
                    return;

                _selectedTest = value;
                ResetResults();
                OnPropertyChanged();   
            }
        }

        private DateTime _periodStart = new(
            DateTime.Today.Year,
            DateTime.Today.Month,
            1);

        public DateTime PeriodStart
        {
            get => _periodStart;
            set
            {
                if (_periodStart == value)
                    return;

                _periodStart = value.Date;
                Period = 0;
                ResetResults();
                OnPropertyChanged();
            }
        }

        private DateTime _periodEnd = DateTime.Today;

        public DateTime PeriodEnd
        {
            get => _periodEnd;
            set
            {
                if (_periodEnd == value)
                    return;

                _periodEnd = value.Date;
                if (Period != 0) SetPeriodStart(Period);
                ResetResults();
                OnPropertyChanged();
            }
        }

        public sealed record MissingRow(int DeviceId, int TestId, string Device, string Test,
            string Reason, string Advice, int ValidLevels)
        {
            public string Coverage => ValidLevels == 0 ? "Chưa tính được" : $"Đã tính {ValidLevels} Level";
        }

        private MissingRow? _selectedMissing;
        public MissingRow? SelectedMissing
        {
            get => _selectedMissing;
            set
            {
                if (!SetProperty(ref _selectedMissing, value)) return;
                CommandManager.InvalidateRequerySuggested();
            }
        }
        public ICommand ShowLevelsCommand { get; }
        private (int Device, int Test)? _focus;
        private static (int Device, int Test) Pair(SigmaMetricRow row) => (row.Metric.IdDevice, row.Metric.IdTest);
        private string _search = "";
        public string Search
        {
            get => _search;
            set { if (SetProperty(ref _search, value ?? "")) UpdatePage(0); }
        }
        private bool Matches(string test, string device) =>
            test.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase) ||
            device.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase);

        private void ShowLevels()
        {
            if (Mode == 2 && SelectedMissing != null)
                _focus = (SelectedMissing.DeviceId, SelectedMissing.TestId);
            else if (SelectedMetric != null)
                _focus = Pair(SelectedMetric);
            else return;
            _mode = 1;
            _band = -1;
            _search = "";
            OnPropertyChanged(nameof(Search));
            OnPropertyChanged(nameof(Mode));
            UpdatePage(0);
        }
        public ICommand ClearScope { get; }
        public Visibility DrillVisibility => _focus.HasValue ? Visibility.Collapsed : Visibility.Visible;
        public Visibility FocusVisibility => _focus.HasValue ? Visibility.Visible : Visibility.Collapsed;
        public string MissingSummary => _missing.Count == 0 ? "Không có xét nghiệm thiếu dữ liệu" :
            $"{_missing.Count(m => m.ValidLevels == 0)} chưa tính được · {_missing.Count(m => m.ValidLevels > 0)} thiếu một phần";
        public sealed record Tile(string Title, int Count, int Band, Brush Color);
        public string[] Periods { get; } = new[] { "Tùy chọn", "1 tháng", "3 tháng", "6 tháng", "12 tháng" };
        private int _period;
        public int Period
        {
            get => _period;
            set
            {
                if (value < 0 || !SetProperty(ref _period, value) || value == 0) return;
                SetPeriodStart(value);
                ResetResults();
            }
        }

        private void SetPeriodStart(int index)
        {
            int months = new[] { 0, 1, 3, 6, 12 }[index];
            _periodStart = PeriodEnd.AddDays(1).AddMonths(-months);
            OnPropertyChanged(nameof(PeriodStart));
        }

        private readonly List<MissingRow> _missing = new();
        private readonly Dictionary<(int, int), string> _rules = new();
        private SigmaMetricRow[] _summary = Array.Empty<SigmaMetricRow>();
        public Tile[] Tiles { get; private set; } = Array.Empty<Tile>();
        public SigmaMetricRow[] Rows { get; private set; } = Array.Empty<SigmaMetricRow>();
        public MissingRow[] Missing { get; private set; } = Array.Empty<MissingRow>();
        public SigmaMetricRow[] Levels { get; private set; } = Array.Empty<SigmaMetricRow>();
        public double BarLimit => Math.Max(6, Levels.Select(l => l.Metric.Sigma).DefaultIfEmpty().Max());
        public SigmaMetricRow? Worst => Levels.OrderBy(r => r.Metric.Sigma).FirstOrDefault();
        public string CurrentRules => SelectedMetric == null ? "" :
            _rules.GetValueOrDefault((SelectedMetric.Metric.IdDevice, SelectedMetric.Metric.IdTest), "Chưa cấu hình");
        public string[] Modes { get; } = new[] { "Tổng hợp", "Chi tiết", "Thiếu dữ liệu" };
        private int _mode, _page, _band = -1;
        private const int PageSize = 10;
        public int Mode
        {
            get => _mode;
            set
            {
                if (value < 0 || !SetProperty(ref _mode, value)) return;
                _band = -1;
                _focus = null;
                UpdatePage(0);
            }
        }
        public Visibility ResultsVisibility => Mode == 2 ? Visibility.Collapsed : Visibility.Visible;
        public Visibility MissingVisibility => Mode == 2 ? Visibility.Visible : Visibility.Collapsed;
        public bool CanBack => _page > 0;
        public bool CanNext { get; private set; }
        public string PageText { get; private set; } = "";
        public ICommand FilterCommand { get; }
        public ICommand PageCommand { get; }
        public ICommand ClearDevice { get; }
        public ICommand ClearTest { get; }

        private void ResetResults()
        {
            _focus = null;
            _search = "";
            OnPropertyChanged(nameof(Search));
            Metrics.Clear();
            _missing.Clear();
            _rules.Clear();
            UpdateSummary();
        }

        private void UpdateSummary()
        {
            _summary = Metrics.OrderBy(r => r.Metric.Sigma).ThenBy(r => r.TestName)
                .GroupBy(r => (r.Metric.IdDevice, r.Metric.IdTest)).Select(g => g.First()).ToArray();
            Tile Bucket(int band, string label, Brush color) =>
                new(label, _summary.Count(r => r.Band == band), band, color);
            Tiles = new[]
            {
                new Tile("Tổng xét nghiệm", _summary.Length + _missing.Count(m => m.ValidLevels == 0), -1, Brushes.MidnightBlue),
                Bucket(6, "σ ≥ 6", Brushes.SeaGreen), Bucket(5, "5 ≤ σ < 6", Brushes.RoyalBlue),
                Bucket(4, "4 ≤ σ < 5", Brushes.DarkGoldenrod), Bucket(3, "3 ≤ σ < 4", Brushes.DarkOrange),
                Bucket(2, "σ < 3", Brushes.Crimson), new Tile("Thiếu dữ liệu", _missing.Count, 0, Brushes.SlateGray)
            };
            OnPropertyChanged(nameof(Tiles));
            OnPropertyChanged(nameof(MissingSummary));
            _mode = _summary.Length == 0 && _missing.Count > 0 ? 2 : 0;
            _band = -1;
            OnPropertyChanged(nameof(Mode));
            UpdatePage(0);
        }

        private void UpdatePage(int page)
        {
            IEnumerable<SigmaMetricRow> candidates = Mode == 1
                ? Metrics.OrderBy(r => r.Metric.Sigma).ThenBy(r => r.TestName)
                : _summary.Where(r => _band < 0 || r.Band == _band);
            var source = candidates.Where(r => (!_focus.HasValue || Pair(r) == _focus.Value)
                && Matches(r.TestName, r.DeviceName)).ToArray();
            _scopeRows = Mode == 2 ? Array.Empty<SigmaMetricRow>() : source;
            var issues = _missing.Where(m => Matches(m.Test, m.Device))
                .OrderBy(m => m.ValidLevels > 0).ThenBy(m => m.Test).ThenBy(m => m.Device).ToArray();
            int total = Mode == 2 ? issues.Length : source.Length;
            _page = Math.Clamp(page, 0, Math.Max(0, (total - 1) / PageSize));
            int skip = _page * PageSize;
            CanNext = skip + PageSize < total;
            Rows = Mode == 2 ? Array.Empty<SigmaMetricRow>() : source.Skip(skip).Take(PageSize).ToArray();
            Missing = issues.Skip(skip).Take(PageSize).ToArray();
            var filter = _band > 0 ? Tiles.First(t => t.Band == _band).Title + " · " : "";
            PageText = total == 0 ? "Không có kết quả" : $"{filter}{skip + 1}–{Math.Min(skip + PageSize, total)} / {total}";
            foreach (string key in new[] { nameof(Rows), nameof(Missing), nameof(FocusVisibility), nameof(DrillVisibility), nameof(CanBack), nameof(CanNext),
                nameof(PageText), nameof(ResultsVisibility), nameof(MissingVisibility) }) OnPropertyChanged(key);
            SelectedMetric = Rows.FirstOrDefault();
            RefreshChart();
            SelectedMissing = Mode == 2 ? Missing.FirstOrDefault() : null;
            CommandManager.InvalidateRequerySuggested();
        }

        public sealed record DecisionData(SigmaMetricRow[] Points, SigmaMetricRow? Selected,
            Action<SigmaMetricRow> Select)
        {
            private static readonly string[] Markers = { "●", "■", "◆", "▲" };
            public int?[] LevelIds { get; } = Points.Select(r => r.Metric.IdLevel).Distinct().OrderBy(id => id).ToArray();
            public string LevelLegend => string.Join("    ", LevelIds.Select((id, i) =>
                $"{Markers[i % Markers.Length]} {Points.First(p => p.Metric.IdLevel == id).DisplayLevel}"));
        }
        private SigmaMetricRow[] _scopeRows = Array.Empty<SigmaMetricRow>();
        private bool _onlySelectedTest;
        public bool OnlySelectedTest
        {
            get => _onlySelectedTest;
            set { if (SetProperty(ref _onlySelectedTest, value)) RefreshChart(); }
        }

        public DecisionData? Decision { get; private set; }
        public string ChartSummary { get; private set; } = "";
        private void RefreshChart()
        {
            var source = OnlySelectedTest ? Levels : _scopeRows;
            var valid = source.Where(r => r.CanPlot).ToArray();
            int omitted = source.Length - valid.Length;
            Decision = new DecisionData(valid, SelectedMetric, SelectPoint);
            ChartSummary = $"{valid.Length} điểm · " + (OnlySelectedTest ? "Các Level của XN đang chọn" :
                Mode == 0 ? "Level có Sigma thấp nhất · mọi trang" : "Chi tiết · mọi trang");
            if (omitted > 0) ChartSummary += $" · {omitted} điểm không hợp lệ";
            OnPropertyChanged(nameof(Decision));
            OnPropertyChanged(nameof(ChartSummary));
        }

        private void SelectPoint(SigmaMetricRow row)
        {
            if (!Metrics.Contains(row)) return;
            int index = Array.IndexOf(_scopeRows, row);
            if (index < 0)
            {
                // A non-minimum level is not a row in the summary.
                _focus = Pair(row);
                _mode = 1;
                _band = -1;
                OnPropertyChanged(nameof(Mode));
                UpdatePage(0);
                index = Array.IndexOf(_scopeRows, row);
            }
            if (index < 0) return;
            if (index / PageSize != _page) UpdatePage(index / PageSize);
            SelectedMetric = row;
        }

        public ICommand SelectLevelCommand { get; }

        private SigmaMetricRow? _selectedMetric;

        public SigmaMetricRow? SelectedMetric
        {
            get => _selectedMetric;
            set
            {
                if (_selectedMetric == value)
                    return;

                _selectedMetric = value;
                Levels = value == null ? Array.Empty<SigmaMetricRow>() :
                    Metrics.Where(r => r.Metric.IdTest == value.Metric.IdTest && r.Metric.IdDevice == value.Metric.IdDevice)
                        .OrderBy(r => r.Metric.IdLevel).ToArray();
                OnPropertyChanged(nameof(BarLimit));
                OnPropertyChanged(nameof(Levels));
                OnPropertyChanged(nameof(Worst));
                OnPropertyChanged(nameof(CurrentRules));
                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedPointVisibility));
                RefreshChart();

                CommandManager.InvalidateRequerySuggested();
            }
        }

        public ICommand CalculateCommand { get; }



        public ICommand RefreshCommand { get; }

        public ICommand ApplySuggestedRulesCommand { get; }

        public ICommand ViewReportCommand { get; }

        public SixSigmaViewModel()
        {
            SelectLevelCommand = new RelayCommand<SigmaMetricRow>(row => row != null, SelectPoint);
            CalculateCommand = new RelayCommand<object>(
                parameter => true,
                parameter => Calculate());
            ViewReportCommand = new RelayCommand<object>(
                parameter => _scopeRows.Length > 0 || ((Mode == 2 || (_band < 0 && !_focus.HasValue))
                    && _missing.Any(m => Matches(m.Test, m.Device))),
                parameter => ViewReport());

            ShowLevelsCommand = new RelayCommand<object>(_ => Mode == 2 ? SelectedMissing?.ValidLevels > 0 : SelectedMetric != null, _ => ShowLevels());
            ClearScope = new RelayCommand<object>(_ => true, _ => { _focus = null; UpdatePage(0); });
            ClearDevice = new RelayCommand<object>(_ => true, _ => SelectedDevice = null);
            ClearTest = new RelayCommand<object>(_ => true, _ => SelectedTest = null);
            PageCommand = new RelayCommand<object>(_ => true, p => UpdatePage(_page + ((string)p == "Next" ? 1 : -1)));
            FilterCommand = new RelayCommand<Tile>(t => t != null, t =>
            {
                _focus = null;
                _search = "";
                OnPropertyChanged(nameof(Search));
                _mode = t.Band == 0 || (t.Band < 0 && _summary.Length == 0 && _missing.Count > 0) ? 2 : 0;
                _band = t.Band;
                OnPropertyChanged(nameof(Mode));
                UpdatePage(0);
            });
            UpdateSummary();

            RefreshCommand = new RelayCommand<object>(
                parameter => true,
                async parameter => await LoadLookupsAsync());

            ApplySuggestedRulesCommand = new RelayCommand<object>(
                parameter => SelectedMetric != null,
                parameter => ApplySuggestedRules());

            // Không truy cập database khi Visual Studio đang mở XAML Designer.
            if (!DesignerProperties.GetIsInDesignMode(new DependencyObject()))
                _ = LoadLookupsAsync();
        }

        private async Task LoadLookupsAsync()
        {
            try
            {
                using var db = new QcManagmentContext();

                var devices = await DeviceUsage.LoadAsync(db);

                var selectedDeviceId = SelectedDevice?.Id;

                Devices.Clear();

                foreach (var device in devices)
                    Devices.Add(device);

                var selectedDevice = Devices.FirstOrDefault(
                    device => device.Id == selectedDeviceId);

                if (!ReferenceEquals(_selectedDevice, selectedDevice))
                {
                    _selectedDevice = selectedDevice;
                    OnPropertyChanged(nameof(SelectedDevice));
                }

                await LoadTestsForDeviceAsync(selectedDevice?.Id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Không thể tải danh sách thiết bị: {ex.Message}",
                    "Six Sigma",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void Calculate()
        {
            try
            {
                if (PeriodEnd < PeriodStart)
                {
                    MessageBox.Show(
                        "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.",
                        "Six Sigma",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);

                    return;
                }

                using var db = new QcManagmentContext();

                var deviceId = SelectedDevice?.Id;
                var testId = SelectedTest?.Id;
                var deviceTests = db.DeviceTests
                    .AsNoTracking()
                    .Where(mapping => db.Devices.Any(d => d.Id == mapping.IdDevice && d.DeviceStatus == Device.Active))
                    .Where(mapping =>
                        (!deviceId.HasValue || mapping.IdDevice == deviceId) &&
                        (!testId.HasValue || mapping.IdTest == testId))
                    .Select(mapping => new
                    {
                        mapping.IdDevice,
                        mapping.IdTest,
                        Name = mapping.IdTestNavigation.Name,
                        Type = mapping.IdTestNavigation.TestType,
                        mapping.WestgardRulesJson
                    })
                    .OrderBy(mapping => mapping.IdDevice)
                    .ThenBy(mapping => mapping.IdTest)
                    .ToList();

                ResetResults();
                var levels = db.LevelQcs.AsNoTracking().ToDictionary(l => l.Id, l => l.Name);

                var toExclusive = PeriodEnd.Date.AddDays(1);

                // Configuration supplies missing levels only. Actual historical runs remain eligible.
                var catalog = TestTeaCatalog.Load(db);
                var controls = db.ControlInfoDetails.AsNoTracking()
                    .Where(c => c.Status == true && c.IdDevice.HasValue && c.IdControlInfoNavigation.Status
                        && (!deviceId.HasValue || c.IdDevice == deviceId) && (!testId.HasValue || c.IdTest == testId)
                        && c.IdControlInfoNavigation.ProductionDate < toExclusive
                        && c.IdControlInfoNavigation.ExpirationDate >= PeriodStart.Date)
                    .Select(c => new { c.IdDevice, c.IdTest, c.IdLevel })
                    .Distinct().ToList().ToLookup(c => (c.IdDevice!.Value, c.IdTest), c => c.IdLevel);
                foreach (var deviceTest in deviceTests.DistinctBy(t => (t.IdDevice, t.IdTest)))
                {
                    if (deviceTest.Type != 2) continue;
                    var name = Devices.FirstOrDefault(d => d.Id == deviceTest.IdDevice)?.Name ?? $"#{deviceTest.IdDevice}";
                    var key = (deviceTest.IdDevice, deviceTest.IdTest);
                    if (!string.IsNullOrWhiteSpace(deviceTest.WestgardRulesJson))
                    {
                        try
                        {
                            var saved = JsonSerializer.Deserialize<string[]>(deviceTest.WestgardRulesJson);
                            if (saved?.Length > 0) _rules[key] = string.Join(", ", saved);
                        }
                        catch (JsonException) { _rules[key] = "Không đọc được cấu hình"; }
                    }
                    var issues = new List<string>();
                    var sources = new Dictionary<SigmaMetric, SigmaInputs>();
                    var calculated = SigmaCalculator.Compute(db, key.IdDevice, key.IdTest, PeriodStart.Date, toExclusive,
                        (level, reason) => issues.Add(level is int levelId
                            ? $"{levels.GetValueOrDefault(levelId, $"Level {levelId}")} · {reason}" : reason), controls[key],
                        (metric, inputs) =>
                        {
                            var options = catalog.GetValueOrDefault(key.IdTest)?.ToArray() ?? Array.Empty<TeaOption>();
                            // A device override has no implicit bibliographic source, even for equal percentages.
                            sources.Add(metric, inputs with
                            {
                                Options = options,
                                Choice = inputs.OverrideTea.HasValue ? null :
                                    options.FirstOrDefault(o => o.IsDefault && o.Percent == metric.TEaPercent)
                            });
                        });
                    string note = string.Join(Environment.NewLine, issues);
                    if (issues.Count > 0)
                    {
                        string advice = note.Contains("TEa") ? "Kiểm tra TEa của xét nghiệm và cấu hình riêng trên thiết bị."
                            : note.Contains("EQA") ? "Kiểm tra kết quả ngoại kiểm, giá trị ấn định và ngày chạy trong kỳ."
                            : "Đối chiếu kỳ đánh giá, Level, LOT và các kết quả IQC bị loại.";
                        _missing.Add(new MissingRow(key.IdDevice, key.IdTest, name, deviceTest.Name,
                            note, advice, calculated.Count));
                    }
                    foreach (var metric in calculated)
                        Metrics.Add(new SigmaMetricRow(metric, name, deviceTest.Name)
                        {
                            Inputs = sources[metric],
                            MissingNote = note,
                            LevelName = metric.IdLevel is int id ? levels.GetValueOrDefault(id) : null
                        });
                }

                UpdateSummary();
            }
            catch (Exception ex)
            {
                ResetResults();
                MessageBox.Show(
                    $"Tính Six Sigma thất bại: {ex.Message}",
                    "Six Sigma",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void ApplySuggestedRules()
        {
            if (SelectedMetric == null)
                return;

            var metric = SelectedMetric.Metric;
            var rules = SigmaCalculator.SuggestRules(metric.Sigma);

            var ruleText = string.Join(
                ", ",
                rules.Select(rule => rule.Replace("_", "-")));

            var confirmResult = MessageBox.Show(
                $"Áp dụng các Rule sau cho xét nghiệm " +
                $"{SelectedMetric.TestName} trên thiết bị " +
                $"{SelectedMetric.DeviceName}?\n\n{ruleText}",
                "Xác nhận áp dụng Rule",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirmResult != MessageBoxResult.Yes)
                return;

            try
            {
                using var db = new QcManagmentContext();

                var deviceTest = db.DeviceTests
                    .FirstOrDefault(item =>
                        item.IdDevice == metric.IdDevice &&
                        item.IdTest == metric.IdTest);

                if (deviceTest == null)
                {
                    MessageBox.Show(
                        "Không tìm thấy cấu hình thiết bị và xét nghiệm tương ứng.",
                        "Six Sigma",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);

                    return;
                }

                // Lưu key chuẩn để LeveyJenningsChecker có thể đọc được.
                deviceTest.WestgardRulesJson =
                    JsonSerializer.Serialize(rules);

                db.SaveChanges();
                _rules[(metric.IdDevice, metric.IdTest)] = string.Join(", ", rules);
                OnPropertyChanged(nameof(CurrentRules));

                MessageBox.Show(
                    $"Đã áp dụng Rule cho {SelectedMetric.TestName}:\n{ruleText}",
                    "Six Sigma",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Không thể áp dụng Rule đề xuất: {ex.Message}",
                    "Six Sigma",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private int _lookupVersion;
        private async Task LoadTestsForDeviceAsync(int? deviceId)
        {
            int version = ++_lookupVersion;
            Tests.Clear();
            SelectedTest = null;

            try
            {
                using var db = new QcManagmentContext();

                var testIds = db.DeviceTests
                    .AsNoTracking()
                    .Where(mapping => mapping.IdDeviceNavigation.DeviceStatus == Device.Active &&
                        (!deviceId.HasValue || mapping.IdDevice == deviceId.Value))
                    .Select(mapping => mapping.IdTest)
                    .Distinct();

                var tests = await db.Tests
                    .AsNoTracking()
                    .Where(test =>
                        test.TestType == 2 &&
                        testIds.Contains(test.Id))
                    .OrderBy(test => test.Index)
                    .ThenBy(test => test.Name)
                    .ToListAsync();

                if (version != _lookupVersion || SelectedDevice?.Id != deviceId) return;
                foreach (var test in tests)
                    Tests.Add(test);

                OnPropertyChanged(nameof(Tests));
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Không thể tải danh sách xét nghiệm theo thiết bị: {ex.Message}",
                    "Six Sigma",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        public void ApplyInputs(SigmaMetricRow selected, SigmaInputs draft)
        {
            var used = draft.Eqa.Where(x => x.Used).ToArray();
            if (used.Length == 0 || draft.Eqa.Any(x => x.Excluded && string.IsNullOrWhiteSpace(x.Reason)))
                throw new InvalidOperationException("Cần giữ ít nhất một EQA hợp lệ và ghi lý do cho từng mẫu bị loại.");
            foreach (var x in draft.Eqa) x.Reason = x.Excluded ? x.Reason.Trim() : "";
            double mean = used.Average(x => x.Bias!.Value);
            double bias = Math.Abs(mean);
            var tea = draft.Choice?.Percent ?? draft.OverrideTea ?? draft.DefaultTea;
            if (!tea.HasValue || !double.IsFinite(tea.Value) || tea.Value <= 0 || !double.IsFinite(mean))
                throw new InvalidOperationException("Kiểm tra giá trị TEa và Bias.");
            var key = Pair(selected);
            var time = DateTime.Now;
            for (int i = 0; i < Metrics.Count; i++)
            {
                var row = Metrics[i];
                if (Pair(row) != key || row.Inputs == null) continue;
                var m = row.Metric;
                m.TEaPercent = tea.Value;
                m.BiasPercent = bias;
                m.BiasN = used.Length;
                m.ComputedAt = time;
                m.ComputedBy = UserManager.Instance?.CurrentUser?.DisplayName;
                var raw = (tea.Value - bias) / m.CvPercent;
                m.Sigma = Math.Round(raw, 2);
                m.Grade = SigmaCalculator.Grade(raw);
                m.Qgi = Math.Round(bias / (1.5 * m.CvPercent), 2);
                Metrics[i] = new SigmaMetricRow(m, row.DeviceName, row.TestName)
                {
                    Inputs = row.Inputs with { Eqa = draft.Eqa, MeanBias = mean, Choice = draft.Choice },
                    LevelName = row.LevelName, MissingNote = row.MissingNote
                };
            }
            UpdateSummary();
            var minimum = _summary.FirstOrDefault(r => Pair(r) == key);
            if (minimum != null) SelectPoint(minimum);
        }

        private int? ChooseReportDevice(int[] ids)
        {
            if (ids.Length == 1) return ids[0];
            var dialog = new Window
            {
                Title = "Lập báo cáo Six Sigma",
                Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive),
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = 440, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                Background = Brushes.White
            };
            var panel = new Controls.StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(new Controls.TextBlock
            {
                Text = "Chọn một thiết bị để lập hồ sơ", FontSize = 16, FontWeight = FontWeights.SemiBold
            });
            var list = new Controls.ComboBox
            {
                ItemsSource = ids.Select(id => new
                {
                    Id = id, Label = $"{Devices.FirstOrDefault(d => d.Id == id)?.Name ?? "Thiết bị"} (#{id})"
                }).OrderBy(x => x.Label).ToArray(),
                DisplayMemberPath = "Label", SelectedValuePath = "Id",
                Margin = new Thickness(0, 12, 0, 18), MinHeight = 40, MaxDropDownHeight = 300
            };
            list.SetResourceReference(FrameworkElement.StyleProperty, "MaterialDesignOutlinedComboBox");
            panel.Children.Add(list);
            var actions = new Controls.StackPanel { Orientation = Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Controls.Button { Content = "Hủy", IsCancel = true, MinWidth = 72 };
            cancel.SetResourceReference(FrameworkElement.StyleProperty, "QC.ActionButton");
            var open = new Controls.Button { Content = "Lập báo cáo", IsDefault = true, IsEnabled = false };
            open.SetResourceReference(FrameworkElement.StyleProperty, "QC.Button");
            list.SelectionChanged += (_, _) => open.IsEnabled = list.SelectedValue is int;
            open.Click += (_, _) => dialog.DialogResult = true;
            actions.Children.Add(cancel);
            actions.Children.Add(open);
            panel.Children.Add(actions);
            dialog.Content = panel;
            return dialog.ShowDialog() == true ? list.SelectedValue as int? : null;
        }

        private void ViewReport()
        {
            // Use all pages. A band filter selects device/test pairs by their lowest valid level.
            var issues = _missing.Where(m => Matches(m.Test, m.Device)).ToArray();
            var keys = _scopeRows.Select(Pair).ToHashSet();
            if (Mode == 2 || (_band < 0 && !_focus.HasValue))
                foreach (var issue in issues) keys.Add((issue.DeviceId, issue.TestId));

            if (keys.Count == 0)
            {
                MessageBox.Show("Không có dữ liệu trong phạm vi đang chọn.", "Báo cáo Six Sigma",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var deviceId = ChooseReportDevice(keys.Select(k => k.Device).Distinct().ToArray());
            if (!deviceId.HasValue) return;
            keys.RemoveWhere(k => k.Device != deviceId.Value);
            var groups = Metrics.Where(r => keys.Contains(Pair(r))).ToLookup(Pair);
            var missing = issues.ToDictionary(m => (m.DeviceId, m.TestId));
            var minima = _summary.Where(r => keys.Contains(Pair(r))).ToArray();
            string Distribution(int band)
            {
                if (minima.Length == 0) return "0   ·   —";
                int n = minima.Count(r => r.Band == band);
                return $"{n}   ·   {100.0 * n / minima.Length:0.#}%";
            }

            var counts = Enumerable.Range(2, 5).ToDictionary(i => i, Distribution);
            int partial = keys.Count(k => missing.TryGetValue(k, out var m) && m.ValidLevels > 0);
            string coverage = $"{keys.Count} xét nghiệm    |    Tính được {minima.Length} " +
                $"(trong đó thiếu Level {partial})    |    Chưa tính được {keys.Count - minima.Length}";
            string scope = Mode == 2 ? "Thiếu dữ liệu" : _focus.HasValue ? "Xét nghiệm đang chọn" :
                _band >= 0 ? Tiles.First(t => t.Band == _band).Title : "Tất cả nhóm Sigma";
            if (!string.IsNullOrWhiteSpace(Search)) scope += $" · Tìm “{Search.Trim()}”";
            if (SelectedTest != null) scope += $" · {SelectedTest.Name}";
            var first = Metrics.Where(r => keys.Contains(Pair(r))).OrderByDescending(r => r.Metric.ComputedAt).FirstOrDefault()?.Metric;
            string trace = first == null ? "Không có kết quả Sigma hợp lệ trong kỳ" :
                $"Lần tính {first.ComputedAt:dd/MM/yyyy HH:mm}    ·    Người tính {first.ComputedBy ?? "—"}";

            var items = new List<SigmaReportItem>();
            int sequence = 0;
            foreach (var key in keys.OrderBy(k => k.Device).ThenBy(k => k.Test))
            {
                sequence++;
                var rows = groups[key].OrderBy(r => r.Metric.IdLevel).ToArray();
                missing.TryGetValue(key, out var issue);
                var device = rows.FirstOrDefault()?.DeviceName ?? issue!.Device;
                var test = rows.FirstOrDefault()?.TestName ?? issue!.Test;
                SigmaReportItem Create() => new SigmaReportItem
                {
                    DeviceId = key.Device, TestId = key.Test,
                    Seq = sequence.ToString(), DeviceName = $"{device} (#{key.Device})",
                    TestName = $"{test} (#{key.Test})", Scope = scope, Trace = trace, Coverage = coverage,
                    Excellent = counts[6], VeryGood = counts[5], Good = counts[4],
                    Fair = counts[3], Low = counts[2]
                };
                var configured = _rules.GetValueOrDefault(key, "Chưa cấu hình");
                foreach (var row in rows)
                {
                    var item = Create();
                    var m = row.Metric;
                    item.LevelId = m.IdLevel;
                    item.TeaValue = m.TEaPercent;
                    item.Level = row.DisplayLevel;
                    item.Tea = $"{m.TEaPercent:0.####}";
                    item.Source = row.Inputs?.Choice?.Reference ?? (row.Inputs?.OverrideTea.HasValue == true ? "Máy" : "Danh mục");
                    item.SelectedReference = row.Inputs?.Choice?.Reference ?? "";
                    item.References = row.Inputs?.Options.Where(o => o.Percent == m.TEaPercent)
                        .Select(o => o.Reference).ToArray() ?? Array.Empty<string>();
                    item.Exclusions = row.Inputs?.ExclusionLog ?? "";
                    item.Iqc = m.CvN.ToString();
                    item.Eqa = m.BiasN.ToString();
                    item.Bias = $"{m.BiasPercent:0.####}";
                    item.Cv = $"{m.CvPercent:0.####}";
                    item.Sigma = row.SigmaText;
                    item.Qgi = row.QgiText;
                    item.Grade = row.DisplayGrade;
                    item.Score = m.Sigma;
                    item.ReviewHint = row.QgiCheck;
                    item.QcRules = $"Hiện tại: {configured}\nĐề xuất: {row.SuggestedRulesText}";
                    item.Band = row.Band.ToString();
                    items.Add(item);
                }
                if (issue != null)
                {
                    var item = Create();
                    item.Grade = rows.Length == 0 ? "Chưa tính được" : "Thiếu Level";
                    item.QcRules = issue.Reason;
                    items.Add(item);
                }
            }
            var reportWindow = new SigmaReportWindow(items, items[0].DeviceName,
                PeriodStart, PeriodEnd);

            reportWindow.Owner = Application.Current.Windows
                .OfType<Window>()
                .FirstOrDefault(window => window.IsActive);

            reportWindow.ShowDialog();
        }

        public Visibility SelectedPointVisibility =>
            SelectedMetric == null
                ? Visibility.Collapsed
                : Visibility.Visible;
    }

    public sealed record SigmaMonth(DateTime Month, bool Partial, int Iqc, int Eqa,
        double? Cv, double? Bias, double? Sigma, string Status)
    {
        public string Label => Month.ToString("MM/yyyy") + (Partial ? "*" : "");
        public string Value => Sigma?.ToString("0.##") ?? "—";
    }

    public sealed class SigmaTrend
    {
        public string Title { get; }
        public string Summary { get; }
        public List<SigmaMonth> Months { get; } = new();

        public SigmaTrend(SigmaMetricRow row, SigmaInputs inputs)
        {
            var metric = row.Metric;
            Title = $"{row.SourceTitle}   ·   TEa {row.TeaText}%";
            static DateTime Start(DateTime date) => new DateTime(date.Year, date.Month, 1);
            var iqc = inputs.Iqc.Where(x => x.Used).ToLookup(x => Start(x.Date), x => x.Value!.Value);
            var eqa = inputs.Eqa.Where(x => x.Used).ToLookup(x => Start(x.Date), x => x.Bias!.Value);
            for (var m = Start(metric.PeriodStart); m <= metric.PeriodEnd; m = m.AddMonths(1))
            {
                var values = iqc[m].ToArray();
                var biases = eqa[m].ToArray();
                double? cv = SigmaCalculator.CvPercent(values);
                double? bias = biases.Length == 0 ? null : Math.Abs(biases.Average());
                bool partial = m < metric.PeriodStart || m.AddMonths(1).AddDays(-1) > metric.PeriodEnd;
                var issues = new List<string>();
                if (values.Length < 2) issues.Add("IQC dưới 2 kết quả");
                else if (cv == null || cv <= 0 || !double.IsFinite(cv.Value)) issues.Add("CV không hợp lệ");
                if (bias == null) issues.Add("Thiếu EQA");
                if (metric.TEaPercent <= 0 || !double.IsFinite(metric.TEaPercent)) issues.Add("TEa không hợp lệ");
                double? sigma = null;
                if (issues.Count == 0)
                {
                    double raw = (metric.TEaPercent - bias!.Value) / cv!.Value;
                    if (double.IsFinite(raw)) sigma = Math.Round(raw, 2);
                    else issues.Add("Sigma không hợp lệ");
                }
                Months.Add(new SigmaMonth(m, partial, values.Length, biases.Length, cv, bias, sigma,
                    sigma.HasValue ? SigmaCalculator.Grade(sigma.Value) : string.Join(" · ", issues)));
            }
            int count = Months.Count(m => m.Sigma.HasValue);
            string change = "Chưa đủ hai tháng trọn kỳ liên tiếp để so sánh";
            var full = Months.Where(m => !m.Partial).TakeLast(2).ToArray();
            if (full.Length == 2 && full[1].Sigma - full[0].Sigma is double delta)
                change = $"{full[1].Label} so với {full[0].Label}    {delta:+0.##;-0.##;0} σ";
            Summary = $"{count}/{Months.Count} tháng tính được Sigma    ·    {change}";
        }
    }

    public sealed class SigmaMetricRow
    {
        public SigmaMetric Metric { get; }
        public SigmaInputs? Inputs { get; init; }
        public string SourceTitle => $"{DeviceName}  ·  {TestName}  ·  {DisplayLevel}  ·  {PeriodText}";

        public string DeviceName { get; }

        public string TestName { get; }

        public string LevelText =>
            Metric.IdLevel.HasValue
                ? Metric.IdLevel.Value.ToString()
                : "Tất cả";

        public string TeaText =>
            $"{Metric.TEaPercent:0.##}";

        public string BiasText =>
            $"{Metric.BiasPercent:0.##} ({Metric.BiasN})";

        public string CvText =>
            $"{Metric.CvPercent:0.##} ({Metric.CvN})";

        public string SigmaText =>
            Metric.Sigma.ToString("0.##");

        public string QgiText =>
            Metric.Qgi?.ToString("0.##") ?? "-";

        public string PeriodText =>
            $"{Metric.PeriodStart:dd/MM/yyyy} - {Metric.PeriodEnd:dd/MM/yyyy}";

        public string MissingNote { get; init; } = "";
        public Visibility PartialVisibility => MissingNote.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        public string? LevelName { get; init; }
        public string DisplayLevel => LevelName ?? LevelText;
        public int Band => Metric.Sigma switch { >= 6 => 6, >= 5 => 5, >= 4 => 4, >= 3 => 3, _ => 2 };
        public string DisplayGrade => SigmaCalculator.Grade(Metric.Sigma);
        public Brush SigmaBrush => Band switch { 6 => Brushes.SeaGreen, 5 => Brushes.RoyalBlue,
            4 => Brushes.DarkGoldenrod, 3 => Brushes.DarkOrange, _ => Brushes.Crimson };
        public Brush GradeForeground => SigmaBrush;
        public Brush GradeBackground => Band switch { 6 => Brushes.Honeydew, 5 => Brushes.AliceBlue,
            4 => Brushes.LemonChiffon, 3 => Brushes.PapayaWhip, _ => Brushes.MistyRose };
        public double SigmaBarWidth => Math.Clamp(Metric.Sigma / 6.0 * 100.0, 0, 100);
        public string QgiNote => Metric.Qgi switch
        {
            null => "Chưa có dữ liệu QGI",
            < 0.8 => "Ưu tiên xem xét độ chụm",
            > 1.2 => "Ưu tiên xem xét độ đúng",
            _ => "Xem xét cả độ chụm và độ đúng"
        };

        public string DetailTitle =>
            $"Chi tiết: {TestName} (Level {LevelText})";

        public string DetailBiasText =>
            $"Bias = ({Metric.BiasPercent:0.##}) " +
            $"({Metric.BiasN} đợt ngoại kiểm)";

        public string DetailSigmaText =>
            $"Sigma = (TEa - Bias) / CV = " +
            $"({Metric.TEaPercent:0.##} - {Metric.BiasPercent:0.##}) " +
            $"/ {Metric.CvPercent:0.##} = {Metric.Sigma:0.##}";

        public string DetailQgiText =>
            Metric.Qgi.HasValue
                ? $"QGI = Bias / (1.5 × CV) = {Metric.Qgi.Value:0.##}"
                : "QGI = chưa có dữ liệu";

        public string DetailGradeText =>
            $"Ưu tiên giám sát: {Metric.Grade ?? "-"}";

        public string SuggestedRulesText =>
            string.Join(
                "   ",
                SigmaCalculator
                    .SuggestRules(Metric.Sigma)
                    .Select(rule => rule.Replace("_", "-")));

        public bool CanPlot => Metric.TEaPercent > 0 && Metric.CvPercent > 0 &&
            double.IsFinite(Metric.TEaPercent) && double.IsFinite(NormalCv) && double.IsFinite(NormalBias);
        public double NormalCv => 100 * Metric.CvPercent / Metric.TEaPercent;
        public double NormalBias => 100 * Math.Abs(Metric.BiasPercent) / Metric.TEaPercent;
        public string PlotInfo => CanPlot
            ? $"CV/TEa {NormalCv:0.##}% · |Bias|/TEa {NormalBias:0.##}%"
            : "Không thể biểu diễn điểm này. Kiểm tra TEa, CV và Bias.";
        public string PointTip => $"{DeviceName} · {TestName} · {DisplayLevel}\n{PeriodText}\n" +
            $"Sigma {SigmaText} · QGI {QgiText}\nTEa {TeaText}% · Bias {Metric.BiasPercent:0.##}% · CV {Metric.CvPercent:0.##}%\n" +
            $"IQC n={Metric.CvN} · EQA n={Metric.BiasN}\n{PlotInfo}";
        public string QgiFormula => Metric.Qgi.HasValue
            ? $"|Bias| / (1,5 × CV) = {Math.Abs(Metric.BiasPercent):0.####} / (1,5 × {Metric.CvPercent:0.####})"
            : "Chưa có QGI";
        public string QgiContext => $"IQC · {Metric.CvN} kết quả    EQA · {Metric.BiasN} kết quả";
        public string QgiCheck => Metric.Qgi switch
        {
            null => "Kiểm tra dữ liệu Bias và CV trong kỳ.",
            < 0.8 => "Xem độ phân tán kết quả IQC theo Level và LOT, các thời điểm thay LOT hoặc hiệu chuẩn.",
            > 1.2 => "Đối chiếu kết quả từng đợt EQA với giá trị ấn định, đơn vị và lịch sử hiệu chuẩn.",
            _ => "Đối chiếu độ phân tán IQC theo LOT và độ lệch của từng kết quả EQA trong cùng kỳ."
        };
        public double QgiPosition => Metric.Qgi is double q && double.IsFinite(q) ? Math.Clamp(q, 0, 2) * 120 : 0;
        public Visibility QgiVisibility => Metric.Qgi.HasValue ? Visibility.Visible : Visibility.Collapsed;
        public string LevelLine => $"{DisplayLevel}  ·  σ {SigmaText}  ·  QGI {QgiText}";

        public double BiasChartX
        {
            get
            {
                if (Metric.TEaPercent <= 0)
                    return 45;

                var biasRatio = Metric.BiasPercent / Metric.TEaPercent * 100;

                // Biểu đồ: trục X từ 45 đến 300
                return 45 + Math.Clamp(biasRatio, 0, 100) * 2.55;
            }
        }

        public double CvChartY
        {
            get
            {
                if (Metric.TEaPercent <= 0)
                    return 205;

                var cvRatio = Metric.CvPercent / Metric.TEaPercent * 100;

                // Biểu đồ: trục Y từ 25 đến 205
                return 205 - Math.Clamp(cvRatio, 0, 100) * 1.8;
            }
        }

        public double SelectedBiasChartX =>
            BiasChartX - 4;

        public double SelectedCvChartY =>
            CvChartY - 4;

        public string ComputedAtText =>
            Metric.ComputedAt == default
                ? "-"
                : Metric.ComputedAt.ToString("dd/MM/yyyy HH:mm");

        public SigmaMetricRow(
            SigmaMetric metric,
            string deviceName,
            string testName)
        {
            Metric = metric;
            DeviceName = deviceName;
            TestName = testName;
        }
    }
}