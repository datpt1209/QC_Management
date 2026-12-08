using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Data.SqlClient; // existing
using System.IO;
using ExcelDataReader;
using Microsoft.Win32;
using System.Text;
using System.Data;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using UglyToad.PdfPig;
using QC_Management.Views;
using QC_Management.Services;

namespace QC_Management.ViewModels
{
    public class ExternalResultViewModel : BaseViewModel
    {
        // Lookup collections
        public ObservableCollection<ExternalProgram> Programs { get; } = new();
        public ObservableCollection<Device> Devices { get; } = new();
        public ObservableCollection<User> Employees { get; } = new();

        // Grid data uses row VMs
        public ObservableCollection<ExternalResultRow> NewResults { get; } = new();

        private ExternalProgram _selectedProgram;

        public ExternalProgram SelectedProgram
        {
            get => _selectedProgram;
            set
            {
                if (_selectedProgram?.Id == value?.Id)
                    return;

                _selectedProgram = value;
                OnPropertyChanged();

                // Khi đổi chương trình, phải chọn lại đợt
                SelectedRound = null;

                // Xóa các dòng đang nhập để tránh nhầm chương trình
                NewResults.Clear();

                _ = LoadRoundsAsync();
            }
        }
        private Device _selectedDevice;
        public Device SelectedDevice
        {
            get => _selectedDevice;
            set { _selectedDevice = value; OnPropertyChanged(); }
        }

        // Change the type of _selectedResult and SelectedResult to allow nulls
        private ExternalResultRow? _selectedResult;
        public ExternalResultRow? SelectedResult
        {
            get => _selectedResult;
            set { _selectedResult = value; OnPropertyChanged(); }
        }

        // Input helpers
        private string _batch;
        // Giữ Batch để tương thích phần report hiện tại
        public string Batch => SelectedRound?.RoundCode ?? string.Empty;
        public ObservableCollection<ExternalRound> Rounds { get; }
    = new();

        private ExternalRound? _selectedRound;

        public ExternalRound? SelectedRound
        {
            get => _selectedRound;
            set
            {
                if (_selectedRound?.Id == value?.Id)
                    return;

                _selectedRound = value;
                SharedReceivedAt = value?.ReceivedAt;
                OnPropertyChanged();

                // Batch cũ được lấy tự động từ mã đợt
                OnPropertyChanged(nameof(Batch));

                // Cập nhật thông tin đợt cho các dòng chưa lưu
                foreach (var row in NewResults)
                {
                    row.Model.ExternalRoundId = value?.Id;
                    row.Model.Batch = value?.RoundCode;
                }
            }
        }
        // DateRun stored and used by models. Keep a DateTime that includes time for binding.
        private DateTime _dateRun = DateTime.Now;
        private DateTime _selectedDateTime = DateTime.Now;
        private bool _suppressDateTimeSync;

        public DateTime SelectedDate
        {
            get => _selectedDateTime.Date;
            set
            {
                var date = value.Date;

                if (_selectedDateTime.Date == date)
                    return;

                _selectedDateTime = date.Add(
                    _selectedDateTime.TimeOfDay);

                _dateRun = _selectedDateTime;

                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedDateTime));
                OnPropertyChanged(nameof(DateRun));
            }
        }

        public DateTime SelectedDateTime
        {
            get => _selectedDateTime;
            set
            {
                if (_selectedDateTime == value)
                    return;

                _selectedDateTime = value;
                _dateRun = value;

                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedDate));
                OnPropertyChanged(nameof(DateRun));
            }
        }

        public DateTime DateRun
        {
            get => _dateRun;
            set
            {
                if (_dateRun == value)
                    return;

                _dateRun = value;
                _selectedDateTime = value;

                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedDate));
                OnPropertyChanged(nameof(SelectedDateTime));
            }
        }

        // Shared inputs (apply to all rows in one entry)
        private string _sharedSample;
        public string SharedSample
        {
            get => _sharedSample;
            set
            {
                if (_sharedSample == value) return;
                _sharedSample = value;
                OnPropertyChanged();
                foreach (var r in NewResults) r.Sample = _sharedSample;
            }
        }

        private string _sharedRunBy = string.Empty;

        public string SharedRunBy
        {
            get => _sharedRunBy;
            set
            {
                if (_sharedRunBy == value)
                    return;

                _sharedRunBy = value;
                OnPropertyChanged();

                foreach (var row in NewResults)
                {
                    row.Model.RunBy = _sharedRunBy;
                    row.Model.RunByUserId = SelectedEmployee?.Id;
                }
            }
        }

        private DateTime? _sharedReceivedAt;
        public DateTime? SharedReceivedAt
        {
            get => _sharedReceivedAt;
            set
            {
                if (_sharedReceivedAt == value) return;
                _sharedReceivedAt = value;
                OnPropertyChanged();
                foreach (var r in NewResults) r.ReceivedAt = _sharedReceivedAt;
            }
        }

        // Commands
        public ICommand LoadTestsCommand { get; }
        public ICommand SaveCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand RefreshCommand { get; }
        public ICommand LoadedCommand { get; }
        public ICommand OpenProgramCommand { get; }
        public ICommand ImportExcelCommand { get; }
        public ICommand ExportCsvCommand { get; }
        public ICommand ImportPdfCommand { get; }
        public ICommand OpenSavedResultsCommand { get; }

        public ExternalResultViewModel()
        {
            var now = DateTime.Now;

            _dateRun = now;
            _selectedDateTime = now;

            LoadedCommand = new RelayCommand<object>(
                _ => true,
                async _ =>
                {
                    var currentTime = DateTime.Now;

                    _dateRun = currentTime;
                    _selectedDateTime = currentTime;

                    OnPropertyChanged(nameof(DateRun));
                    OnPropertyChanged(nameof(SelectedDate));
                    OnPropertyChanged(nameof(SelectedDateTime));

                    await LoadLookupsAsync();
                });

            ImportPdfCommand = new RelayCommand<object>((p) => true, (p) => ImportFromPdf());

            LoadTestsCommand = new RelayCommand<object>(
                p => SelectedDevice != null
                && SelectedProgram != null
                && SelectedRound != null,
                p => LoadTestsForDevice());

            SaveCommand = new RelayCommand<object>(
                (p) => NewResults.Any(),
                async (p) => await SaveAsync());

            DeleteCommand = new RelayCommand<object>(
                (p) => SelectedResult != null,
                (p) => DeleteSelected());

            RefreshCommand = new RelayCommand<object>(
                (p) => true,
                async (p) => await LoadLookupsAsync());

            OpenProgramCommand = new RelayCommand<object>((p) => true, (p) => OpenProgramsWindow());

            ImportExcelCommand = new RelayCommand<object>((p) => true, (p) => ImportFromExcel());

            OpenSavedResultsCommand = new RelayCommand<object>(
                _ => true,
                _ => OpenSavedResultsWindow());

            //  ExportCsvCommand = new RelayCommand<object>((p) => NewResults.Any(), (p) => ExportCsv());

            // initialize SelectedDateTime to match DateRun
            _dateRun = DateTime.Now;
            _selectedDateTime = _dateRun;
        }

        private async Task LoadRoundsAsync()
        {
            try
            {
                Rounds.Clear();

                if (SelectedProgram == null)
                    return;

                using var db = new QcManagmentContext();

                var rounds = await db.ExternalRounds
                    .AsNoTracking()
                    .Where(r => r.ExternalProgramId == SelectedProgram.Id)
                    .Where(r => r.Status != 3)
                    .OrderByDescending(r => r.RoundDate)
                    .ThenBy(r => r.RoundCode)
                    .ToListAsync();

                foreach (var round in rounds)
                    Rounds.Add(round);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Không thể tải danh sách đợt ngoại kiểm: {ex.Message}",
                    "Lỗi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private async Task LoadLookupsAsync()
        {
            try
            {
                using var db = new QcManagmentContext();

                var programs = await db.ExternalPrograms
                    .AsNoTracking()
                    .Where(p => p.IsActive)
                    .OrderByDescending(p => p.Year)
                    .ThenBy(p => p.Name)
                    .ToListAsync();

                Programs.Clear();
                foreach (var p in programs) Programs.Add(p);

                var devices = await db.Devices
                    .AsNoTracking()
                    .OrderBy(d => d.Name)
                    .ToListAsync();

                Devices.Clear();
                foreach (var d in devices) Devices.Add(d);

                var employees = await db.Users
                    .AsNoTracking()
                    .Where(user => !string.IsNullOrWhiteSpace(user.DisplayName))
                    .OrderBy(user => user.DisplayName)
                    .ToListAsync();

                Employees.Clear();

                foreach (var employee in employees)
                    Employees.Add(employee);

                var currentUserId = UserManager.Instance.CurrentUser?.Id;

                SelectedEmployee = Employees.FirstOrDefault(
                    employee => employee.Id == currentUserId);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Load lookup failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            if (SelectedProgram != null)
            {
                await LoadRoundsAsync();
            }
        }
        // ------------------- PDF import -------------------
        private static readonly Regex PdfRowRegex = new(
            @"^(?<name>.+?)\s+" +
            @"(?<unit>\S+)\s+" +
            @"(?<res>[-+]?(?:\d+(?:[.,]\d*)?|[.,]\d+)(?:[eE][-+]?\d+)?)\s+" +
            @"(?<ref>[-+]?(?:\d+(?:[.,]\d*)?|[.,]\d+)(?:[eE][-+]?\d+)?)\s+" +
            @"(?<sigma>[-+]?(?:\d+(?:[.,]\d*)?|[.,]\d+)(?:[eE][-+]?\d+)?)" +
            @"(?:\s+(?<z>[-+]?(?:\d+(?:[.,]\d*)?|[.,]\d+)(?:[eE][-+]?\d+)?))?\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex PdfQualitativeValuesRegex = new(
            @"^(?<result>\S+)\s+" +
            @"(?<reference>.+?\(\s*\d+(?:[.,]\d+)?\s*%\s*\))\s+" +
            @"(?<score>-?\d+(?:[.,]\d+)?)\s+" +
            @"(?<conclusion>.+)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private void ImportFromPdf()
        {
            try
            {
                if (!ValidateImportSelection())
                    return;

                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = "PDF files (*.pdf)|*.pdf",
                    Title = "Chọn file kết quả ngoại kiểm (PDF)"
                };

                if (dialog.ShowDialog() != true)
                    return;

                var lines = ReadPdfLines(dialog.FileName);
                var availableTests = LoadTestsForSelectedDevice();

                if (availableTests.Count == 0)
                {
                    MessageBox.Show(
                        "Thiết bị đã chọn chưa được cấu hình xét nghiệm.",
                        "Thông báo",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);

                    return;
                }

                NewResults.Clear();

                var unmatchedTests = new List<string>();
                var created = 0;
                var parsedLines = 0;

                foreach (var line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line))
                        continue;

                    var quantitativeMatch = PdfRowRegex.Match(line);

                    if (quantitativeMatch.Success)
                    {
                        var testName =
                            quantitativeMatch.Groups["name"].Value.Trim();

                        var test = FindMatchingTest(
                            availableTests,
                            testName);

                        if (test == null)
                        {
                            unmatchedTests.Add(testName);
                            continue;
                        }

                        parsedLines++;

                        if (NewResults.Any(row =>
                                row.Model.IdTest == test.Id))
                        {
                            continue;
                        }

                        var quantitativeResult = new ExternalResult
                        {
                            ExternalProgramId = SelectedProgram.Id,
                            ExternalProgram = SelectedProgram,
                            ExternalRoundId = SelectedRound.Id,
                            ExternalRound = SelectedRound,
                            Batch = SelectedRound.RoundCode,
                            DateRun = DateRun,
                            IdDevice = SelectedDevice.Id,
                            IdDeviceNavigation = SelectedDevice,
                            IdTest = test.Id,
                            IdTestNavigation = test,
                            RunByUserId = SelectedEmployee?.Id,
                            RunBy = SelectedEmployee?.DisplayName,
                            Sample = SharedSample,
                            ReceivedAt = SharedReceivedAt,
                            TempResult =
                                quantitativeMatch.Groups["res"].Value.Trim(),
                            ReferenceValue =
                                ParseNumber(
                                    quantitativeMatch.Groups["ref"].Value),
                            SigmaP =
                                ParseNumber(
                                    quantitativeMatch.Groups["sigma"].Value)
                        };

                        quantitativeResult.ApplyReferenceEvaluation();

                        NewResults.Add(
                            new ExternalResultRow(quantitativeResult));

                        created++;
                        continue;
                    }

                    if (!TryParseQualitativeRow(
                            line,
                            availableTests,
                            out var qualitativeTest,
                            out var qualitativeMatch))
                    {
                        continue;
                    }

                    var matchedQualitativeTest = qualitativeTest!;

                    parsedLines++;

                    if (NewResults.Any(row =>
                            row.Model.IdTest == matchedQualitativeTest.Id))
                    {
                        continue;
                    }

                    var referenceText =
                        qualitativeMatch!.Groups["reference"].Value.Trim();

                    var qualitativeResult = new ExternalResult
                    {
                        ExternalProgramId = SelectedProgram.Id,
                        ExternalProgram = SelectedProgram,
                        ExternalRoundId = SelectedRound.Id,
                        ExternalRound = SelectedRound,
                        Batch = SelectedRound.RoundCode,
                        DateRun = DateRun,
                        IdDevice = SelectedDevice.Id,
                        IdDeviceNavigation = SelectedDevice,
                        IdTest = matchedQualitativeTest.Id,
                        IdTestNavigation = matchedQualitativeTest,
                        RunByUserId = SelectedEmployee?.Id,
                        RunBy = SelectedEmployee?.DisplayName,
                        Sample = SharedSample,
                        ReceivedAt = SharedReceivedAt,
                        TempResult =
                            qualitativeMatch.Groups["result"].Value.Trim(),
                        ReferenceText = referenceText,
                        Evaluation =
                            qualitativeMatch.Groups["conclusion"].Value.Trim()
                    };

                    qualitativeResult.ApplyReferenceEvaluation();

                    qualitativeResult.ZScore =
                        ParseNumber(
                            qualitativeMatch.Groups["score"].Value);

                    NewResults.Add(
                        new ExternalResultRow(qualitativeResult));

                    created++;
                }

                if (parsedLines == 0)
                {
                    MessageBox.Show(
                        "Không nhận dạng được xét nghiệm hợp lệ nào trong PDF.",
                        "Nhập PDF",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);

                    return;
                }

                var message =
                    $"Đã nhập {created} dòng kết quả từ PDF.";

                var distinctUnmatchedTests = unmatchedTests
                    .Where(testName => !string.IsNullOrWhiteSpace(testName))
                    .Distinct(StringComparer.CurrentCultureIgnoreCase)
                    .Take(20)
                    .ToList();

                if (distinctUnmatchedTests.Count > 0)
                {
                    message +=
                        $"\nKhông khớp xét nghiệm: " +
                        $"{string.Join(", ", distinctUnmatchedTests)}";

                    var unmatchedCount =
                        unmatchedTests
                            .Distinct(StringComparer.CurrentCultureIgnoreCase)
                            .Count();

                    if (unmatchedCount > 20)
                        message += " ...";
                }

                LoadPreviousTrendScores();

                MessageBox.Show(
                    message,
                    "Nhập PDF",
                    MessageBoxButton.OK,
                    distinctUnmatchedTests.Count > 0
                        ? MessageBoxImage.Warning
                        : MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Nhập PDF thất bại: {ex.Message}",
                    "Lỗi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        // Gom các chữ có cùng độ cao (±3pt) thành từng dòng, theo thứ tự từ trên xuống
        private static List<string> ReadPdfLines(string path)
        {
            var result = new List<string>();

            using var document = PdfDocument.Open(path);

            foreach (var page in document.GetPages())
            {
                var words = page.GetWords()
                    .OrderByDescending(word => word.BoundingBox.Bottom)
                    .ToList();

                // Chỉ đọc trang có bảng kết quả ngoại kiểm.
                if (!IsExternalResultTablePage(words))
                    continue;

                result.AddRange(BuildPdfLines(words));
            }

            return result;
        }

        private static List<string> BuildPdfLines(
            List<UglyToad.PdfPig.Content.Word> words)
        {
            var result = new List<string>();
            var currentLine = new List<UglyToad.PdfPig.Content.Word>();
            double? currentY = null;

            void FlushLine()
            {
                if (currentLine.Count == 0)
                    return;

                var line = string.Join(
                    " ",
                    currentLine
                        .OrderBy(word => word.BoundingBox.Left)
                        .Select(word => word.Text));

                if (!string.IsNullOrWhiteSpace(line))
                    result.Add(line.Trim());

                currentLine.Clear();
            }

            foreach (var word in words)
            {
                /*
                 * Các chữ trên cùng một dòng có thể lệch nhau một ít
                 * do vị trí tọa độ trong PDF.
                 */
                if (currentY.HasValue &&
                    Math.Abs(currentY.Value - word.BoundingBox.Bottom) > 3)
                {
                    FlushLine();
                }

                if (currentLine.Count == 0)
                    currentY = word.BoundingBox.Bottom;

                currentLine.Add(word);
            }

            FlushLine();

            return result;
        }

        private static bool IsExternalResultTablePage(
            List<UglyToad.PdfPig.Content.Word> words)
        {
            var pageText = string.Join(
                " ",
                words.Select(word => word.Text));

            var normalizedText = NormalizePdfText(pageText);

            /*
             * Trang được xem là trang dữ liệu nếu có các tiêu đề
             * đặc trưng của bảng VEQAS trong hình.
             */
            var isQuantitativePage =
                normalizedText.Contains("thong so") &&
                normalizedText.Contains("đon vi đo") &&
                normalizedText.Contains("gia tri an đinh") &&
                normalizedText.Contains("z-score");

            var isQualitativePage =
                normalizedText.Contains("thong so") &&
                normalizedText.Contains("ket qua đon vi") &&
                normalizedText.Contains("gia tri an đinh") &&
                normalizedText.Contains("điem") &&
                normalizedText.Contains("ket luan");

            return isQuantitativePage || isQualitativePage;
        }

        private static string NormalizePdfText(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            var normalized = value.Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder();

            foreach (var character in normalized)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(character);

                if (category != UnicodeCategory.NonSpacingMark)
                    builder.Append(character);
            }

            return Regex.Replace(
                builder.ToString()
                    .Normalize(NormalizationForm.FormC)
                    .ToLowerInvariant(),
                @"\s+",
                " ")
                .Trim();
        }

        private static double? ParseNumber(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            var normalized = value
                .Trim()
                .Replace("≤", string.Empty)
                .Replace("≥", string.Empty)
                .Replace("<", string.Empty)
                .Replace(">", string.Empty)
                .Replace(",", ".");

            return double.TryParse(
                normalized,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var number)
                ? number
                : null;
        }

        // Cùng quy tắc khớp với nhập Excel: ưu tiên ParameterName, sau đó Name
        private static Test? FindMatchingTest(List<Test> tests, string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            var normalizedRaw = raw.Trim();
            const StringComparison cmp = StringComparison.CurrentCultureIgnoreCase;

            var candidates = tests
                .Select(test => new
                {
                    Test = test,
                    Value = test.ExternalParameter?.Trim()
                })
                .Where(c => !string.IsNullOrWhiteSpace(c.Value))
                .ToList();

            // Ưu tiên khớp chính xác
            var exact = candidates.FirstOrDefault(c =>
                string.Equals(c.Value, normalizedRaw, cmp));
            if (exact != null)
                return exact.Test;

            // Sau đó mới khớp một phần, ưu tiên giá trị dài nhất
            return candidates
                .OrderByDescending(c => c.Value!.Length)
                .FirstOrDefault(c =>
                    c.Value!.IndexOf(normalizedRaw, cmp) >= 0
                    || normalizedRaw.IndexOf(c.Value, cmp) >= 0)
                ?.Test;
        }
        private bool ValidateImportSelection()
        {
            if (SelectedProgram == null)
            {
                MessageBox.Show(
                    "Vui lòng chọn chương trình ngoại kiểm trước.",
                    "Thông báo",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return false;
            }
            if (SelectedRound == null)
            {
                MessageBox.Show(
                    "Vui lòng chọn đợt ngoại kiểm trước.",
                    "Thông báo",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return false;
            }

            if (SelectedDevice == null)
            {
                MessageBox.Show(
                    "Vui lòng chọn thiết bị trước.",
                    "Thông báo",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return false;
            }

            if (SelectedEmployee == null)
            {
                MessageBox.Show(
                    "Vui lòng chọn người chạy mẫu ngoại kiểm.",
                    "Thiếu thông tin",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return false;
            }
            return true;
        }
        private bool ValidateSaveInformation()
        {
            if (!NewResults.Any())
            {
                MessageBox.Show(
                    "Không có kết quả nào để lưu.",
                    "Thông tin",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return false;
            }

            if (SelectedProgram == null)
            {
                MessageBox.Show(
                    "Vui lòng chọn chương trình ngoại kiểm.",
                    "Thiếu thông tin",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return false;
            }

            if (SelectedRound == null)
            {
                MessageBox.Show(
                    "Vui lòng chọn đợt ngoại kiểm.",
                    "Thiếu thông tin",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return false;
            }

            if (SelectedDevice == null)
            {
                MessageBox.Show(
                    "Vui lòng chọn thiết bị.",
                    "Thiếu thông tin",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return false;
            }

            if (SelectedEmployee == null)
            {
                MessageBox.Show(
                    "Vui lòng chọn người chạy mẫu ngoại kiểm.",
                    "Thiếu thông tin",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return false;
            }

            return true;
        }

        private List<Test> LoadTestsForSelectedDevice()
        {
            if (SelectedDevice == null)
                return new List<Test>();

            return DataProvider.Ins.DB.Tests
                .AsNoTracking()
                .Include(test => test.IdUnitTableNavigation)
                .Where(test =>
                    test.DeviceTests.Any(deviceTest =>
                        deviceTest.IdDevice == SelectedDevice.Id))
                .OrderBy(test => test.Index)
                .ThenBy(test => test.Name)
                .ToList();
        }

        private void LoadPreviousTrendScores()
        {
            if (SelectedProgram == null || SelectedRound == null || SelectedDevice == null || NewResults.Count == 0)
                return;

            try
            {
                using var db = new QcManagmentContext();
                var testIds = NewResults.Select(row => row.Model.IdTest).Distinct().ToList();
                var query = db.ExternalResults.AsNoTracking()
                    .Include(result => result.ExternalRound)
                    .Where(result => result.ExternalProgramId == SelectedProgram.Id &&
                                     result.IdDevice == SelectedDevice.Id &&
                                     testIds.Contains(result.IdTest) &&
                                     result.ZScore.HasValue &&
                                     result.ExternalRoundId.HasValue &&
                                     result.ExternalRoundId != SelectedRound.Id);

                var currentRoundDate = SelectedRound.RoundDate ?? DateRun.Date;
                var history = query.ToList()
                    .Where(result =>
                        (result.ExternalRound?.RoundDate ?? result.DateRun.Date) < currentRoundDate)
                    .GroupBy(result => new { result.IdTest, result.ExternalRoundId })
                    .Select(group => group.OrderByDescending(result => result.ResultSavedAt ?? result.DateRun).First())
                    .GroupBy(result => result.IdTest)
                    .ToDictionary(group => group.Key,
                        group => (System.Collections.Generic.IReadOnlyList<double>)group
                            .OrderBy(result => result.ExternalRound?.RoundDate ?? result.DateRun)
                            .Select(result => result.ZScore!.Value)
                            .ToList());

                foreach (var row in NewResults)
                {
                    row.PreviousZScores = history.TryGetValue(row.Model.IdTest, out var scores)
                        ? scores
                        : Array.Empty<double>();
                    row.RefreshTrendIndicator();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không tải được lịch sử xu hướng ngoại kiểm: {ex.Message}",
                    "Cảnh báo", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // Build one row for each test on the selected device
        private void LoadTestsForDevice()
        {
            if (SelectedDevice == null || SelectedProgram == null || SelectedRound == null)
                return;

            try
            {
                NewResults.Clear();

                var tests = LoadTestsForSelectedDevice();

                foreach (var test in tests)
                {
                    var model = new ExternalResult
                    {
                        ExternalProgramId = SelectedProgram.Id,
                        ExternalProgram = SelectedProgram,
                        ExternalRoundId = SelectedRound.Id,
                        Batch = SelectedRound.RoundCode,
                        DateRun = DateRun,
                        IdDevice = SelectedDevice.Id,
                        IdDeviceNavigation = SelectedDevice,
                        IdTest = test.Id,
                        IdTestNavigation = test,
                        Sample = SharedSample,
                            RunBy = SharedRunBy,
                        ReceivedAt = SharedReceivedAt
                    };

                    var row = new ExternalResultRow(model);
                    NewResults.Add(row);
                }

                LoadPreviousTrendScores();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể tải các bài kiểm tra: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteSelected()
        {
            if (SelectedResult == null) return;
            if (MessageBox.Show("Xóa kết quả đã chọn?", "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            NewResults.Remove(SelectedResult);
            SelectedResult = null;
        }

        // SaveAsync unchanged (keeps evaluation before detach)...
        private async Task SaveAsync()
        {
            if (!ValidateSaveInformation())
                return;
            try
            {
                var pairsToSave =
                    new List<(ExternalResultRow Row, ExternalResult Model)>();

                var partialRows = new List<string>();

                foreach (var row in NewResults)
                {
                    var model = row.Model;

                    bool hasResult =
                        !string.IsNullOrWhiteSpace(model.TempResult);

                    var testType = model.IdTestNavigation?.TestType ?? 0;

                    var isTextEvaluation =
                        !string.IsNullOrWhiteSpace(model.ReferenceText);

                    bool hasReference = isTextEvaluation
                        ? !string.IsNullOrWhiteSpace(model.ReferenceText)
                        : model.ReferenceValue.HasValue;

                    if (!hasResult && !hasReference)
                        continue;
               
                    if (testType == 2)
                    {
                        bool hasSigma =
                            !string.IsNullOrWhiteSpace(
                                Convert.ToString(
                                    model.SigmaP,
                                    CultureInfo.InvariantCulture));

                        bool parsable =
                            double.TryParse(
                                model.TempResult,
                                NumberStyles.Any,
                                CultureInfo.CurrentCulture,
                                out _)
                        &&
                        double.TryParse(
                            Convert.ToString(
                                model.ReferenceValue,
                                CultureInfo.InvariantCulture),
                            NumberStyles.Any,
                            CultureInfo.CurrentCulture,
                            out _)
                        &&
                        double.TryParse(
                            Convert.ToString(
                                model.SigmaP,
                                CultureInfo.InvariantCulture),
                            NumberStyles.Any,
                            CultureInfo.CurrentCulture,
                            out var sigma)
                        &&
                        Math.Abs(sigma) > double.Epsilon;

                        if (hasResult && hasReference && hasSigma && parsable)
                        {
                            pairsToSave.Add((row, model));
                        }
                        else
                        {
                            var rowName =
                                $"{row.TestName ?? $"TestId:{model.IdTest}"} " +
                                $"({row.DeviceName ?? $"Device:{model.IdDevice}"})";

                            partialRows.Add(
                                $"{rowName} - " +
                                "Quantitative requires numeric Result, " +
                                "Reference and non-zero σp");
                        }
                    }
                    else
                    {
                        if (hasResult && hasReference)
                        {
                            pairsToSave.Add((row, model));
                        }
                        else
                        {
                            var rowName =
                                $"{row.TestName ?? $"TestId:{model.IdTest}"} " +
                                $"({row.DeviceName ?? $"Device:{model.IdDevice}"})";

                            partialRows.Add(
                                $"{rowName} - " +
                                "Qualitative requires both Result and Reference text");
                        }
                    }
                }

                if (partialRows.Any())
                {
                    MessageBox.Show(
                        "Không thể lưu. Các hàng sau đây bị thiếu hoặc không hợp lệ " +
                        "và phải được hoàn thành hoặc xóa trước khi lưu:\n\n" +
                        string.Join("\n", partialRows),
                        "Lỗi",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);

                    return;
                }

                if (!pairsToSave.Any())
                {
                    MessageBox.Show(
                        "Không có kết quả nào để lưu.",
                        "Thông tin",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);

                    return;
                }
                foreach (var pair in pairsToSave)
                {
                    pair.Model.ExternalProgramId = SelectedProgram!.Id;
                    pair.Model.ExternalRoundId = SelectedRound!.Id;
                    pair.Model.Batch = SelectedRound.RoundCode;

                    pair.Model.RunByUserId = SelectedEmployee!.Id;
                    pair.Model.RunBy = SelectedEmployee.DisplayName;
                }

                using var db = new QcManagmentContext();

                /*
                 * Tạo DataTable trước khi detach navigation properties.
                 * Nếu tạo sau khi IdTestNavigation bị gán null,
                 * report sẽ mất tên xét nghiệm và đơn vị.
                 */
                var reportResults = pairsToSave
                    .Select(pair => pair.Model)
                    .Where(model => model.IdDevice == SelectedDevice.Id)
                    .ToList();

                var reportTable =
                    ExternalResultReportWindow.CreateReportTable(
                        reportResults,
                        SelectedProgram.Name,
                        SelectedDevice.Name,
                        Batch ?? string.Empty);

                var models = pairsToSave
                    .Select(pair =>
                    {
                        var model = pair.Model;

                        model.RunBy = SharedRunBy;
                        model.EvaluatedBy =
                            UserManager.Instance
                                ?.CurrentUser
                                ?.DisplayName;

                        model.ResultSavedAt = DateTime.UtcNow;
                        model.ApplyReferenceEvaluation();
                        model.ExternalProgram = null!;
                        model.ExternalRound = null;
                        model.IdDeviceNavigation = null;
                        model.IdTestNavigation = null!;

                        return model;
                    })
                    .ToList();

                db.ExternalResults.AddRange(models);

                // Check for duplicates before saving
                var testIds = pairsToSave
    .Select(pair => pair.Model.IdTest)
    .Distinct()
    .ToList();

                var duplicateTestIds = await db.ExternalResults
    .AsNoTracking()
    .Where(result =>
        result.ExternalProgramId == SelectedProgram.Id &&
        result.ExternalRoundId == SelectedRound.Id &&
        result.IdDevice == SelectedDevice.Id &&
        testIds.Contains(result.IdTest))
    .Select(result => result.IdTest)
    .ToListAsync();

                if (duplicateTestIds.Any())
                {
                    var duplicateNames = pairsToSave
        .Where(pair => duplicateTestIds.Contains(pair.Model.IdTest))
        .Select(pair => pair.Row.TestName)
        .Where(name => !string.IsNullOrWhiteSpace(name))
        .Distinct()
        .ToList();

                    MessageBox.Show(
                        "Các xét nghiệm sau đã tồn tại trong đợt ngoại kiểm này:\n\n" +
                        string.Join("\n", duplicateNames),
                        "Dữ liệu bị trùng",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);

                    return;
                }

                // Reuse explicitly entered receipt date without overwriting a recorded round date.
                if (SharedReceivedAt.HasValue)
                {
                    var round = await db.ExternalRounds.FindAsync(SelectedRound!.Id);
                    if (round != null && !round.ReceivedAt.HasValue && (!round.SubmittedAt.HasValue || SharedReceivedAt.Value.Date >= round.SubmittedAt.Value.Date)) round.ReceivedAt = SharedReceivedAt.Value.Date;
                }
                await db.SaveChangesAsync();

                // Lưu ảnh chụp báo cáo độc lập; lỗi lưu snapshot không làm mất kết quả đã lưu.
                try
                {
                    ExternalReportSnapshotService.Save(
                        db,
                        reportTable,
                        "Kết quả ngoại kiểm",
                        SelectedProgram.Name,
                        SelectedRound.RoundCode,
                        SelectedDevice.Name,
                        UserManager.Instance?.CurrentUser?.DisplayName);
                }
                catch (Exception snapshotException)
                {
                    MessageBox.Show(
                        $"Kết quả đã lưu nhưng chưa lưu được lịch sử báo cáo: {snapshotException.Message}",
                        "Cảnh báo lưu báo cáo",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }

                // Kiểm tra các luật ngoại kiểm dựa trên các vòng đã lưu trước đó.
                IReadOnlyList<string> eqaRuleAlerts =
                    await ExternalQualityRuleChecker.EvaluateSavedResultsAsync(db, models);



                if (eqaRuleAlerts.Count > 0)
                {
                    MessageBox.Show(
                        "Phát hiện tín hiệu theo dõi ngoại kiểm qua các vòng:\n\n" +
                        string.Join("\n", eqaRuleAlerts) +
                        "\n\nVui lòng xem xét nguyên nhân và ghi nhận hành động phù hợp.",
                        "Cảnh báo luật ngoại kiểm",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }

                foreach (var pair in pairsToSave)
                    NewResults.Remove(pair.Row);

                var saveResult = MessageBox.Show(
                    "Lưu kết quả ngoại kiểm thành công.",
                    "Success",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                if (saveResult == MessageBoxResult.OK && reportTable.Rows.Count > 0)
                {
                    var reportWindow = new ExternalResultReportWindow
                    {
                        Owner = Application.Current.Windows
                            .OfType<Window>()
                            .FirstOrDefault(window => window.IsActive)
                    };

                    reportWindow.LoadReport(reportTable);
                    reportWindow.ShowDialog();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Lỗi: {ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void OpenProgramsWindow()
        {
            try
            {
                var view = new Views.ExternalProgramView();
                var vm = new ExternalProgramViewModel();

                // set DataContext first
                view.DataContext = vm;

                // explicitly invoke VM's loaded command to initialize lookups safely
                try
                {
                    if (vm.LoadedCommand != null && vm.LoadedCommand.CanExecute(null))
                        vm.LoadedCommand.Execute(null);
                }
                catch
                {
                    // swallow any VM load exceptions here; the VM will show its own MessageBox on failure
                }

                var win = new Window
                {
                    Title = "Quản lý Chương trình Ngoại kiểm",
                    Content = view,
                    WindowState = WindowState.Maximized,
                    ResizeMode = ResizeMode.CanResize,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                };

                // Determine the hosting/owner window safely
                try
                {
                    // the window that currently hosts the view (if any)
                    var hostWindow = Window.GetWindow(view);

                    // fallback to the active application window if no host found
                    var appMain = Application.Current?.MainWindow;
                    var owner = hostWindow ?? appMain;

                    // Only set Owner if it's non-null and not the same as the window we're creating
                    if (owner != null && !ReferenceEquals(owner, win))
                        win.Owner = owner;
                }
                catch
                {
                    // ignore owner assignment errors — show window without owner instead
                }

                win.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể mở màn hình Chương trình Ngoại kiểm: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ------------------- Excel import -------------------
        private void ImportFromExcel()
        {
            try
            {
                if (!ValidateImportSelection())
                    return;

                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = "Excel files (*.xlsx;*.xls)|*.xlsx;*.xls",
                    Title = "Chọn tệp Excel"
                };

                if (dialog.ShowDialog() != true)
                    return;

                Encoding.RegisterProvider(
                    System.Text.CodePagesEncodingProvider.Instance);

                using var stream = File.Open(
                    dialog.FileName,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite);

                using var reader =
                    ExcelDataReader.ExcelReaderFactory.CreateReader(stream);

                var dataSet = reader.AsDataSet(
                    new ExcelDataReader.ExcelDataSetConfiguration
                    {
                        ConfigureDataTable = _ =>
                            new ExcelDataReader.ExcelDataTableConfiguration
                            {
                                UseHeaderRow = true
                            }
                    });

                if (dataSet.Tables.Count == 0)
                {
                    MessageBox.Show(
                        "Excel file contains no sheets.",
                        "Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);

                    return;
                }

                var table = dataSet.Tables[0];
                var availableTests = LoadTestsForSelectedDevice();

                if (availableTests.Count == 0)
                {
                    MessageBox.Show(
                        "Thiết bị đã chọn chưa được cấu hình xét nghiệm.",
                        "Thông báo",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);

                    return;
                }

                NewResults.Clear();

                var unmatchedTests = new List<string>();
                var created = 0;

                for (var rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
                {
                    var excelRow = table.Rows[rowIndex];

                    // A: Thông số
                    // B: Đơn vị đo
                    // C: Kết quả
                    // D: Giá trị ấn định
                    // E: σp
                    // F: z-score
                    var rawTest =
                        excelRow.ItemArray.Length > 0
                            ? excelRow[0]?.ToString()?.Trim()
                            : null;

                    var resultText =
                        excelRow.ItemArray.Length > 2
                            ? excelRow[2]?.ToString()?.Trim()
                            : null;

                    var referenceText =
                        excelRow.ItemArray.Length > 3
                            ? excelRow[3]?.ToString()?.Trim()
                            : null;

                    var sigmaText =
                        excelRow.ItemArray.Length > 4
                            ? excelRow[4]?.ToString()?.Trim()
                            : null;

                    var scoreText =
                        excelRow.ItemArray.Length > 5
                            ? excelRow[5]?.ToString()?.Trim()
                            : null;

                    if (string.IsNullOrWhiteSpace(rawTest))
                        continue;

                    var matchedTest = FindMatchingTest(
                        availableTests,
                        rawTest ?? string.Empty);

                    if (matchedTest == null)
                    {
                        unmatchedTests.Add(rawTest);
                        continue;
                    }

                    if (NewResults.Any(row =>
                            row.Model.IdTest == matchedTest.Id))
                    {
                        continue;
                    }

                    var model = new ExternalResult
                    {
                        ExternalProgramId = SelectedProgram.Id,
                        ExternalProgram = SelectedProgram,

                        ExternalRoundId = SelectedRound!.Id,
                        Batch = SelectedRound.RoundCode,

                        DateRun = DateRun,
                        IdDevice = SelectedDevice.Id,
                        IdDeviceNavigation = SelectedDevice,
                        IdTest = matchedTest.Id,
                        IdTestNavigation = matchedTest,
                        Sample = SharedSample,
                            RunBy = SharedRunBy,
                        ReceivedAt = SharedReceivedAt,
                        TempResult = resultText
                    };

                    if (matchedTest.TestType == 2)
                    {
                        // Định lượng.
                        model.ReferenceValue =
                            ParseNumber(referenceText);

                        model.SigmaP =
                            ParseNumber(sigmaText);

                        model.ApplyReferenceEvaluation();
                    }
                    else
                    {
                        // Định tính.
                        // Lưu đầy đủ cả phần phần trăm, ví dụ: "8 (83%)".
                        model.ReferenceText = referenceText;

                        model.ApplyReferenceEvaluation();

                        // Excel có cột z-score/điểm ở cột F.
                        model.ZScore =
                            ParseNumber(scoreText);

                        model.Evaluation =
                            model.IsDefect == true
                                ? "Không đạt"
                                : "Đạt";
                    }

                    NewResults.Add(
                        new ExternalResultRow(model));

                    created++;
                }

                var message =
                    $"Đã nhập {created} dòng kết quả từ Excel.";

                var distinctUnmatchedTests = unmatchedTests
                    .Where(testName =>
                        !string.IsNullOrWhiteSpace(testName))
                    .Distinct(StringComparer.CurrentCultureIgnoreCase)
                    .Take(20)
                    .ToList();

                if (distinctUnmatchedTests.Count > 0)
                {
                    message +=
                        $"\nKhông khớp xét nghiệm: " +
                        $"{string.Join(", ", distinctUnmatchedTests)}";

                    var unmatchedCount = unmatchedTests
                        .Distinct(StringComparer.CurrentCultureIgnoreCase)
                        .Count();

                    if (unmatchedCount > 20)
                        message += " ...";
                }

                LoadPreviousTrendScores();

                MessageBox.Show(
                    message,
                    "Nhập Excel",
                    MessageBoxButton.OK,
                    distinctUnmatchedTests.Count > 0
                        ? MessageBoxImage.Warning
                        : MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Nhập Excel thất bại: {ex.Message}",
                    "Lỗi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void OpenSavedResultsWindow()
        {
            try
            {
                var mainWindow = Application.Current.Windows
                    .OfType<MainWindow>()
                    .FirstOrDefault();

                if (mainWindow == null)
                {
                    MessageBox.Show(
                        "Không tìm thấy cửa sổ chính của ứng dụng.",
                        "Lỗi",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);

                    return;
                }

                if (mainWindow.DataContext is not MainViewModel mainViewModel)
                {
                    mainViewModel = new MainViewModel();
                    mainWindow.DataContext = mainViewModel;
                }

                if (mainViewModel.LoadExternalReviewCommand.CanExecute(null))
                {
                    mainViewModel.LoadExternalReviewCommand.Execute(null);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Không thể mở màn hình kết quả ngoại kiểm đã lưu: {ex.Message}",
                    "Lỗi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private static bool TryParseQualitativeRow(
            string line,
            List<Test> tests,
            out Test? test,
            out Match? match)
        {
            test = tests
                .SelectMany(currentTest => new[]
                {
                    new
                    {
                        Test = currentTest,
                        Name = currentTest.Name?.Trim()
                    },
                    new
                    {
                        Test = currentTest,
                        Name = currentTest.ParameterName?.Trim()
                    }
                })
                .Where(candidate =>
                    !string.IsNullOrWhiteSpace(candidate.Name) &&
                    line.StartsWith(
                        candidate.Name + " ",
                        StringComparison.CurrentCultureIgnoreCase))
                .OrderByDescending(candidate => candidate.Name!.Length)
                .Select(candidate => candidate.Test)
                .FirstOrDefault();

            if (test == null)
            {
                match = null;
                return false;
            }

            var testName = new[]
            {
                test.Name?.Trim(),
                test.ParameterName?.Trim()
            }
            .Where(name =>
                !string.IsNullOrWhiteSpace(name) &&
                line.StartsWith(
                    name + " ",
                    StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(name => name!.Length)
            .First();
            var valuesText = line[testName!.Length..].Trim();
            match = PdfQualitativeValuesRegex.Match(valuesText);
            return match.Success;
        }

        private static string RemovePercentageSuffix(string value)
        {
            return Regex.Replace(
                value?.Trim() ?? string.Empty,
                @"\s*\([^)]*\)\s*$",
                string.Empty);
        }

        private User? _selectedEmployee;

        public User? SelectedEmployee
        {
            get => _selectedEmployee;
            set
            {
                if (_selectedEmployee?.Id == value?.Id)
                    return;

                _selectedEmployee = value;
                OnPropertyChanged();

                var displayName = value?.DisplayName ?? string.Empty;

                if (_sharedRunBy != displayName)
                {
                    _sharedRunBy = displayName;
                    OnPropertyChanged(nameof(SharedRunBy));
                }

                foreach (var row in NewResults)
                {
                    row.Model.RunByUserId = value?.Id;
                    row.Model.RunBy = displayName;
                }
            }
        }
    }
}