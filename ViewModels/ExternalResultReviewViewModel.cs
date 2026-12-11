using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using QC_Management.Views;
using QC_Management.Services;
using System;
using System.Collections.Generic;
using System.Data;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace QC_Management.ViewModels
{
    public class ExternalResultReviewViewModel : BaseViewModel
    {
        public ObservableCollection<ExternalProgram> Programs { get; } = new();
        public ObservableCollection<Device> Devices { get; } = new();
        public ObservableCollection<Test> Tests { get; } = new();
        public ObservableCollection<ExternalRound> Rounds { get; } = new();
        public ObservableCollection<ExternalResultRow> Results { get; } = new();

        private ExternalResultRow _selectedRow;
        public ExternalResultRow SelectedRow { get => _selectedRow; set { _selectedRow = value; OnPropertyChanged(); } }

        private ExternalProgram _selectedProgram;
        public ExternalProgram SelectedProgram
        {
            get => _selectedProgram;
            set
            {
                if (_selectedProgram == value)
                    return;

                _selectedProgram = value;
                OnPropertyChanged();
                SelectedRound = null;
                _ = LoadRoundsForProgramAsync(value?.Id);
            }
        }

        private Device _selectedDevice;
        public Device SelectedDevice
        {
            get => _selectedDevice;
            set
            {
                if (_selectedDevice == value)
                    return;

                _selectedDevice = value;
                OnPropertyChanged();

                SelectedTest = null;
                _ = LoadTestsForDeviceAsync(value?.Id);
            }
        }

        private ExternalRound _selectedRound;
        public ExternalRound SelectedRound
        {
            get => _selectedRound;
            set
            {
                if (_selectedRound == value) return;
                _selectedRound = value;
                OnPropertyChanged();
            }
        }

        private Test _selectedTest;
        public Test SelectedTest
        {
            get => _selectedTest;
            set
            {
                if (_selectedTest == value)
                    return;

                _selectedTest = value;
                OnPropertyChanged();
            }
        } 
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }

        private string _batchFilter = string.Empty;

        public string BatchFilter
        {
            get => _batchFilter;
            set
            {
                if (_batchFilter == value)
                    return;

                _batchFilter = value;
                OnPropertyChanged();
            }
        }

        public ICommand LoadCommand { get; }
        public ICommand RefreshCommand { get; }
        public ICommand SaveCommand { get; }
        public ICommand LoadedCommand { get; }
        public ICommand ExportCsvCommand { get; }
        public ICommand ViewReportCommand { get; }
        public ICommand ViewProcessingReportCommand { get; }
        public ICommand ViewReportArchiveCommand { get; }

        public ExternalResultReviewViewModel()
        {
            LoadCommand = new RelayCommand<object>(_ => true, _ => LoadAsync());
            RefreshCommand = new RelayCommand<object>(_ => true, _ => _ = LoadLookupsAsync());
            LoadedCommand = new RelayCommand<object>(_ => true, async (p) => await LoadLookupsAsync());
            ExportCsvCommand = new RelayCommand<object>(_ => Results.Any(), _ => ExportCsv());
            ViewReportCommand = new RelayCommand<object>(
    _ => Results.Any(),
    _ => ViewReport());
            ViewProcessingReportCommand = new RelayCommand<object>(
                _ => Results.Any(),
                _ => ViewProcessingReport());
            ViewReportArchiveCommand = new RelayCommand<object>(
                _ => true,
                _ => OpenReportArchive());

            // Do NOT load at ctor time; load when view is ready (LoadedCommand)
        }

        private async Task LoadLookupsAsync()
        {
            try
            {
                using var db = new QcManagmentContext();

                if (!await db.Database.CanConnectAsync())
                {
                    MessageBox.Show(
                        "Không thể kết nối cơ sở dữ liệu.",
                        "Lỗi cơ sở dữ liệu",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);

                    return;
                }

                var programs = await db.ExternalPrograms
                    .AsNoTracking()
                    .OrderByDescending(program => program.Year)
                    .ThenBy(program => program.Name)
                    .ToListAsync();

                var devices = await db.Devices
                    .AsNoTracking()
                    .Where(d => d.DeviceStatus == Device.Active)
                    .OrderBy(device => device.Name)
                    .ToListAsync();

                Programs.Clear();

                foreach (var program in programs)
                    Programs.Add(program);

                Devices.Clear();

                foreach (var device in devices)
                    Devices.Add(device);

                Rounds.Clear();
                SelectedRound = null;

                Tests.Clear();
                SelectedTest = null;

                await LoadTestsForDeviceAsync(
                    SelectedDevice?.Id);

                if (SelectedProgram != null)
                    await LoadRoundsForProgramAsync(SelectedProgram.Id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Load lookups failed:\n{ex}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private async Task LoadRoundsForProgramAsync(int? programId)
        {
            try
            {
                Rounds.Clear();
                SelectedRound = null;

                if (!programId.HasValue)
                    return;

                using var db = new QcManagmentContext();
                var rounds = await db.ExternalRounds
                    .AsNoTracking()
                    .Where(round => round.ExternalProgramId == programId.Value)
                    .OrderByDescending(round => round.RoundDate)
                    .ThenByDescending(round => round.Id)
                    .ToListAsync();

                Rounds.Add(new ExternalRound
                {
                    Id = 0,
                    ExternalProgramId = programId.Value,
                    RoundCode = "Tất cả các đợt"
                });

                foreach (var round in rounds)
                    Rounds.Add(round);

                SelectedRound = Rounds.FirstOrDefault();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Không thể tải danh sách đợt của chương trình: {ex.Message}",
                    "Lỗi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        // Replace or update LoadAsync to marshal Results updates via helper.
        // Use this version for LoadAsync
        private async void LoadAsync()
        {
            try
            {
                using var db = new QcManagmentContext();

                var query = db.ExternalResults
                    .AsNoTracking()
                    .Where(result => !result.IdDevice.HasValue || db.Devices.Any(d => d.Id == result.IdDevice && d.DeviceStatus == Device.Active))
                    .Include(result => result.IdTestNavigation)
                        .ThenInclude(test => test.IdUnitTableNavigation)
                    .Include(result => result.IdDeviceNavigation)
                    .Include(result => result.ExternalProgram)
                    .Include(result => result.ExternalRound)
                    .AsQueryable();

                if (SelectedProgram != null)
                {
                    query = query.Where(result =>
                        result.ExternalProgram != null &&
                        result.ExternalProgram.Id == SelectedProgram.Id);
                }

                if (SelectedDevice != null)
                {
                    query = query.Where(result =>
                        result.IdDevice == SelectedDevice.Id);
                }

                if (SelectedTest != null)
                {
                    query = query.Where(result =>
                        result.IdTest == SelectedTest.Id);
                }

                if (SelectedRound != null && SelectedRound.Id > 0)
                {
                    query = query.Where(result => result.ExternalRoundId == SelectedRound.Id);
                }

                var list = await query
                    .OrderByDescending(result => result.DateRun)
                    .Take(1000)
                    .ToListAsync()
                    .ConfigureAwait(false);

                var rows = list
                    .Select(result => new ExternalResultRow(result))
                    .ToList();

                // Nạp lịch sử Z-score theo cùng chương trình + xét nghiệm + thiết bị
                // để cột Xu hướng phản ánh các vòng ngoại kiểm trước đó.
                var programIds = list.Select(r => r.ExternalProgramId).Distinct().ToList();
                var testIds = list.Select(r => r.IdTest).Distinct().ToList();
                var deviceIds = list.Where(r => r.IdDevice.HasValue)
                    .Select(r => r.IdDevice!.Value).Distinct().ToList();

                if (list.Count > 0 && deviceIds.Count > 0)
                {
                    var history = await db.ExternalResults.AsNoTracking()
                        .Include(r => r.ExternalRound)
                        .Where(r => r.ZScore.HasValue &&
                                    r.ExternalRoundId.HasValue &&
                                    r.IdDevice.HasValue &&
                                    programIds.Contains(r.ExternalProgramId) &&
                                    testIds.Contains(r.IdTest) &&
                                    deviceIds.Contains(r.IdDevice.Value))
                        .ToListAsync();

                    foreach (var row in rows)
                    {
                        var current = row.Model;
                        if (!current.IdDevice.HasValue || !current.ExternalRoundId.HasValue)
                            continue;

                        var currentDate = current.ExternalRound?.RoundDate ?? current.DateRun;
                        row.PreviousZScores = history
                            .Where(h => h.ExternalProgramId == current.ExternalProgramId &&
                                        h.IdTest == current.IdTest &&
                                        h.IdDevice == current.IdDevice &&
                                        h.ExternalRoundId != current.ExternalRoundId &&
                                        (h.ExternalRound?.RoundDate ?? h.DateRun) < currentDate)
                            .GroupBy(h => h.ExternalRoundId)
                            .Select(g => g.OrderByDescending(h => h.ResultSavedAt ?? h.DateRun)
                                          .ThenByDescending(h => h.Id).First())
                            .OrderBy(h => h.ExternalRound?.RoundDate ?? h.DateRun)
                            .Select(h => h.ZScore!.Value)
                            .ToList();
                        row.RefreshTrendIndicator();
                    }
                }

                // Gắn trạng thái xử lý độc lập với Evaluation gốc.
                var loadedIds = list.Select(r => r.Id).ToList();
                if (loadedIds.Count > 0)
                {
                    var reviews = await db.ExternalResultReviews.AsNoTracking()
                        .Where(review => loadedIds.Contains(review.ExternalResultId))
                        .OrderByDescending(review => review.ReviewedAt)
                        .ToListAsync();
                    var errors = await db.ExternalErrors.AsNoTracking()
                        .Where(error => loadedIds.Contains(error.ExternalResultId))
                        .ToListAsync();
                    var errorIds = errors.Select(error => error.Id).ToList();
                    var actions = errorIds.Count == 0
                        ? new System.Collections.Generic.List<ExternalCorrectiveAction>()
                        : await db.ExternalCorrectiveActions.AsNoTracking()
                            .Where(action => errorIds.Contains(action.ExternalErrorId))
                            .OrderByDescending(action => action.CreatedAt)
                            .ToListAsync();

                    foreach (var row in rows)
                    {
                        var review = reviews.FirstOrDefault(item => item.ExternalResultId == row.Id);
                        var error = errors.FirstOrDefault(item => item.ExternalResultId == row.Id);
                        var action = error == null
                            ? null
                            : actions.FirstOrDefault(item => item.ExternalErrorId == error.Id);

                        row.ProcessingStatus =
                            string.Equals(row.Evaluation, "Đạt", StringComparison.OrdinalIgnoreCase)
                                ? "Không cần xử lý"
                                : error != null
                                    ? action?.Status ?? error.Status ?? "Chờ xử lý"
                                    : review != null
                                        ? "Đã đóng đánh giá"
                                        : "Chưa xử lý";
                    }
                }

                UpdateCollectionOnUiThread(Results, rows);

                CommandManager.InvalidateRequerySuggested();
            }
            catch (Exception ex)
            {
                if (Application.Current?.Dispatcher != null)
                {
                    Application.Current.Dispatcher.Invoke(() =>
                        MessageBox.Show(
                            $"Load failed: {ex.Message}",
                            "Error",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error));
                }
                else
                {
                    MessageBox.Show(
                        $"Load failed: {ex.Message}",
                        "Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
        }

        private async Task LoadTestsForDeviceAsync(int? deviceId)
        {
            try
            {
                Tests.Clear();
                SelectedTest = null;

                if (!deviceId.HasValue)
                {
                    OnPropertyChanged(nameof(Tests));
                    return;
                }

                using var db = new QcManagmentContext();

                var testIds = db.DeviceTests
                    .AsNoTracking()
                    .Where(mapping =>
                        mapping.IdDevice == deviceId.Value)
                    .Select(mapping => mapping.IdTest)
                    .Distinct();

                var tests = await db.Tests
                    .AsNoTracking()
                    .Where(test => testIds.Contains(test.Id))
                    .OrderBy(test => test.Index)
                    .ThenBy(test => test.Name)
                    .ToListAsync();

                foreach (var test in tests)
                    Tests.Add(test);

                OnPropertyChanged(nameof(Tests));
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Không thể tải danh sách xét nghiệm theo thiết bị: {ex.Message}",
                    "Lỗi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void ExportCsv()
        {
            try
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "CSV files (*.csv)|*.csv",
                    FileName = "external_results.csv"
                };

                if (dlg.ShowDialog() != true) return;

                var sb = new StringBuilder();
                sb.AppendLine("Date,Batch,Program,Device,Test,Result,Reference,Sigma,ZScore,Evaluation,Error,Trend,Notes");

                foreach (var r in Results)
                {
                    var line = $"{r.DateRun:O},\"{Escape(r.Batch)}\",\"{Escape(r.ExternalProgramName)}\",\"{Escape(r.DeviceName)}\",\"{Escape(r.TestName)}\",\"{Escape(r.TempResult)}\",\"{Escape(r.ReferenceValue)}\",\"{Escape(r.SigmaP)}\",\"{Escape(r.ZScore?.ToString() ?? "")}\",\"{Escape(r.Evaluation)}\",\"{Escape(r.ErrorIndicator)}\",\"{Escape(r.TrendIndicator)}\",\"{Escape(r.Notes)}\"";
                    sb.AppendLine(line);
                }

                File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
                MessageBox.Show("Exported CSV successfully.", "Export", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Export failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static string Escape(string s) => (s ?? "").Replace("\"", "\"\"");

        // Add this helper near top of class (e.g. after fields)
        private void UpdateCollectionOnUiThread<T>(ObservableCollection<T> target, System.Collections.Generic.IEnumerable<T> source)
        {
            if (target == null) return;
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                target.Clear();
                if (source != null)
                {
                    foreach (var it in source) target.Add(it);
                }
            }
            else
            {
                dispatcher.Invoke(() =>
                {
                    target.Clear();
                    if (source != null)
                    {
                        foreach (var it in source) target.Add(it);
                    }
                });
            }
        }
        private void OpenReportArchive()
        {
            try
            {
                var window = new ExternalReportArchiveWindow
                {
                    Owner = Application.Current.Windows
                        .OfType<Window>()
                        .FirstOrDefault(item => item.IsActive)
                };
                window.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể mở lịch sử báo cáo: {ex.Message}",
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static string FormatReviewDecision(ExternalResultReview review)
        {
            var decision = review.Decision ?? "";
            return string.IsNullOrWhiteSpace(review.Comment) ? decision : decision + Environment.NewLine + "Lý do: " + review.Comment.Trim();
        }

        private void ViewReport()
        {
            if (SelectedDevice == null)
            {
                MessageBox.Show("Vui lòng chọn thiết bị.");
                return;
            }
            if (!Results.Any())
            {
                MessageBox.Show(
                    "Không có dữ liệu để lập báo cáo.",
                    "Thông báo",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            try
            {
                using var db = new QcManagmentContext();
                var reportResults = Results
                    .Select(row => row.Model)
                    .Where(result => result.IdDevice == SelectedDevice.Id)
                    .ToList();

                if (!reportResults.Any())
                {
                    MessageBox.Show(
                        "Không có kết quả của thiết bị đã chọn.",
                        "Thông báo",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);

                    return;
                }

                var programName =
                    SelectedProgram?.Name
                    ?? reportResults
                        .Select(result => result.ExternalProgram?.Name)
                        .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))
                    ?? string.Empty;

                var batch = reportResults
                    .Select(result => result.Batch)
                    .FirstOrDefault(batchValue =>
                        !string.IsNullOrWhiteSpace(batchValue))
                    ?? string.Empty;

                var ids = reportResults.Select(result => result.Id).ToList();
                var closedReviews = db.ExternalResultReviews.AsNoTracking()
                    .Where(review => ids.Contains(review.ExternalResultId) && review.Decision == "Đã đóng - Đạt")
                    .OrderByDescending(review => review.ReviewedAt).ThenByDescending(review => review.Id)
                    .ToList();
                var confirmedErrorIds = db.ExternalErrors.AsNoTracking().Where(error => ids.Contains(error.ExternalResultId)).Select(error => error.ExternalResultId).ToList();
                var processingStates = closedReviews.Where(review => !confirmedErrorIds.Contains(review.ExternalResultId)).GroupBy(review => review.ExternalResultId)
                    .ToDictionary(group => group.Key, group => FormatReviewDecision(group.First()));
                var reportTable =
                    ExternalResultReportWindow.CreateReportTable(
                        reportResults,
                        programName,
                        SelectedDevice.Name,
                        batch, processingStates);

                ExternalReportSnapshot? snapshot = null;
                try
                {
                    snapshot = ExternalReportSnapshotService.Save(
                        db,
                        reportTable,
                        "Kết quả ngoại kiểm",
                        programName,
                        batch,
                        SelectedDevice?.Name,
                        UserManager.Instance?.CurrentUser?.DisplayName);
                }
                catch (Exception snapshotException)
                {
                    MessageBox.Show(
                        $"Không lưu được lịch sử báo cáo: {snapshotException.Message}",
                        "Cảnh báo",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }

                var reportWindow = new ExternalResultReportWindow
                {
                    Owner = Application.Current.Windows
                        .OfType<Window>()
                        .FirstOrDefault(window => window.IsActive),
                    Title = snapshot == null ? "Báo cáo kết quả ngoại kiểm" : $"Báo cáo kết quả ngoại kiểm – Mã lưu: {snapshot.Id}"
                };

                reportWindow.LoadReport(reportTable);
                reportWindow.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Không thể mở báo cáo: {ex.Message}",
                    "Lỗi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Báo cáo theo dõi xử lý: giữ nguyên đánh giá ngoại kiểm gốc và
        /// bổ sung trạng thái/nhận xét từ hồ sơ xem xét hoặc hồ sơ lỗi.
        /// </summary>
        private void ViewProcessingReport()
        {
            if (!Results.Any())
            {
                MessageBox.Show("Không có dữ liệu để lập báo cáo theo dõi xử lý.",
                    "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                using var db = new QcManagmentContext();
                var reportResults = Results.Select(row => row.Model).ToList();
                var resultIds = reportResults.Select(result => result.Id).ToList();

                var reviews = db.ExternalResultReviews.AsNoTracking()
                    .Where(review => resultIds.Contains(review.ExternalResultId))
                    .OrderByDescending(review => review.ReviewedAt)
                    .ToList();

                var errors = db.ExternalErrors.AsNoTracking()
                    .Where(error => resultIds.Contains(error.ExternalResultId))
                    .ToList();

                var errorIds = errors.Select(error => error.Id).ToList();
                var actions = errorIds.Count == 0
                    ? new List<ExternalCorrectiveAction>()
                    : db.ExternalCorrectiveActions.AsNoTracking()
                        .Where(action => errorIds.Contains(action.ExternalErrorId))
                        .OrderByDescending(action => action.CreatedAt)
                        .ToList();

                var processingStates = new Dictionary<int, string>();
                foreach (var result in reportResults)
                {
                    var evaluation = result.Evaluation ?? string.Empty;
                    var error = errors.FirstOrDefault(item => item.ExternalResultId == result.Id);
                    if (error != null)
                    {
                        var relatedActions = actions.Where(item => item.ExternalErrorId == error.Id)
                            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id).ToList();
                        var lines = new List<string> { error.Status == "Đã đóng" ? "Đã khắc phục – Đã đóng" : error.Status };
                        if (relatedActions.Count == 0)
                            lines.Add("Chưa lập phiếu");
                        else
                            foreach (var action in relatedActions)
                                lines.Add($"Phiếu số {action.ActionNumber} – {action.ApprovalStatus}");
                        processingStates[result.Id] = string.Join(Environment.NewLine, lines);
                        continue;
                    }

                    var review = reviews.FirstOrDefault(item => item.ExternalResultId == result.Id);
                    if (review != null)
                    {
                        processingStates[result.Id] = FormatReviewDecision(review);
                    }
                    else
                    {
                        processingStates[result.Id] = string.Equals(evaluation, "Đạt", StringComparison.OrdinalIgnoreCase) ? string.Empty : "Chưa xử lý";
                    }
                }

                var programName = SelectedProgram?.Name
                    ?? reportResults.Select(result => result.ExternalProgram?.Name)
                        .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))
                    ?? string.Empty;
                var deviceName = SelectedDevice?.Name ?? "Tất cả thiết bị";
                var batch = SelectedRound != null && SelectedRound.Id > 0
                    ? SelectedRound.RoundCode
                    : "Tất cả các đợt";

                var reportTable = ExternalResultReportWindow.CreateReportTable(
                    reportResults, programName, deviceName, batch, processingStates);

                ExternalReportSnapshot? snapshot = null;
                try
                {
                    snapshot = ExternalReportSnapshotService.Save(
                        db,
                        reportTable,
                        "Theo dõi xử lý ngoại kiểm",
                        programName,
                        batch,
                        deviceName,
                        UserManager.Instance?.CurrentUser?.DisplayName);
                }
                catch (Exception snapshotException)
                {
                    MessageBox.Show(
                        $"Không lưu được lịch sử báo cáo: {snapshotException.Message}",
                        "Cảnh báo",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }

                var reportWindow = new ExternalResultReportWindow
                {
                    Owner = Application.Current.Windows
                        .OfType<Window>()
                        .FirstOrDefault(window => window.IsActive),
                    Title = snapshot == null ? "Báo cáo theo dõi xử lý ngoại kiểm" : $"Báo cáo theo dõi xử lý ngoại kiểm – Mã lưu: {snapshot.Id}"
                };
                reportWindow.LoadReport(reportTable);
                reportWindow.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể lập báo cáo theo dõi xử lý: {ex.Message}",
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

    }
}