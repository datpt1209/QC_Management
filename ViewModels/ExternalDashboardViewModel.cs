using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using QC_Management.Services;

namespace QC_Management.ViewModels
{
    public sealed class ExternalDashboardViewModel : BaseViewModel
    {
        public List<ExternalProgram> Programs { get; private set; } = new();
        public List<Device> Devices { get; private set; } = new();
        public ExternalProgram? SelectedProgram { get; set; }
        public Device? SelectedDevice { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public List<Test> Tests { get; private set; } = new();
        private List<ExternalDashboardRow> _rows = new();
        public List<ExternalDashboardRow> Rows { get; private set; } = new();
        public List<ExternalDashboardRow> Points { get; private set; } = new();
        public IReadOnlyList<ExternalDashboardRow> AllRows => _rows;
        public List<ExternalDashboardRow> BiasPoints { get; private set; } = new();
        public string LoadedScope { get; private set; } = "";
        public int Total => _rows.Count;
        public string PassRate => Total == 0 ? "—" : $"{100.0 * _rows.Count(x => x.Evaluation == "Đạt") / Total:0.0}%";
        public int ReviewCount => _rows.Count(x => x.Evaluation == "Xem xét");
        public int FailCount => _rows.Count(x => x.Evaluation == "Không đạt");
        public int WarningCount => _rows.Count(x => !string.IsNullOrEmpty(x.Warning));
        public int OtherCount => Total - _rows.Count(x => x.Evaluation == "Đạt") - ReviewCount - FailCount;
        private Test? _selectedTest;
        public Test? SelectedTest { get => _selectedTest; set { if (SetProperty(ref _selectedTest, value)) SelectTest(); } }
        private ExternalDashboardRow? _selectedRow;
        public ExternalDashboardRow? SelectedRow { get => _selectedRow; set => SetProperty(ref _selectedRow, value); }
        private string _status = "Chọn chương trình và thiết bị, sau đó bấm Xem.";
        public string Status { get => _status; set => SetProperty(ref _status, value); }
        private bool _busy;
        public bool Busy { get => _busy; set { SetProperty(ref _busy, value); CommandManager.InvalidateRequerySuggested(); } }
        public ICommand OpenProgramCommand { get; }
        public ICommand LoadCommand { get; }
        public ICommand LoadedCommand { get; }
        public ExternalDashboardViewModel()
        {
            OpenProgramCommand = new RelayCommand<object>(_ => !Busy, async _ => await OpenProgramsAsync());
            LoadCommand = new RelayCommand<object>(_ => !Busy, async _ => await LoadAsync());
            LoadedCommand = new RelayCommand<object>(_ => !Busy, async _ => await InitializeAsync());
        }
        private async Task OpenProgramsAsync()
        {
            if (Busy) return;
            Busy = true;
            try
            {
                var programId = SelectedProgram?.Id;
                var refreshResults = !string.IsNullOrEmpty(LoadedScope);
                var editor = new ExternalProgramViewModel();
                var dialog = new Window
                {
                    Title = "Quản lý chương trình ngoại kiểm",
                    Content = new Views.ExternalProgramView { DataContext = editor },
                    Owner = Application.Current.MainWindow,
                    WindowState = WindowState.Maximized,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                };
                dialog.Loaded += async (_, _) => await editor.LoadAsync(programId);
                dialog.ShowDialog();

                using var db = new QcManagmentContext();
                Programs = await db.ExternalPrograms.AsNoTracking()
                    .OrderByDescending(x => x.Year).ThenBy(x => x.Name).ToListAsync();
                OnPropertyChanged(nameof(Programs));
                SelectedProgram = Programs.FirstOrDefault(p => p.Id == programId) ?? Programs.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedProgram));
                if (SelectedProgram == null)
                {
                    LoadedScope = "";
                    _rows = new();
                    Tests = new();
                    SelectedTest = null;
                    SelectTest();
                    OnPropertyChanged(nameof(Tests));
                    OnPropertyChanged(nameof(AllRows));
                    NotifyTotals();
                    Status = "Chưa có chương trình ngoại kiểm.";
                }
                else if (refreshResults) await LoadAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Quản lý chương trình ngoại kiểm", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally { Busy = false; }
        }

        private async Task InitializeAsync()
        {
            if (Programs.Count > 0) return;
            Busy = true;
            try
            {
                using var db = new QcManagmentContext();
                Programs = await db.ExternalPrograms.AsNoTracking().OrderByDescending(x => x.Year).ThenBy(x => x.Name).ToListAsync();
                Devices = await DeviceUsage.LoadAsync(db);
                OnPropertyChanged(nameof(Programs)); OnPropertyChanged(nameof(Devices));
                SelectedProgram = Programs.FirstOrDefault(); SelectedDevice = Devices.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedProgram)); OnPropertyChanged(nameof(SelectedDevice));
            }
            catch (Exception ex) { Status = ex.Message; }
            finally { Busy = false; }
        }
        private async Task LoadAsync()
        {
            if (SelectedProgram == null || SelectedDevice == null) { Status = "Cần chọn chương trình và thiết bị."; return; }
            if (FromDate.HasValue && ToDate.HasValue && FromDate.Value.Date > ToDate.Value.Date) { Status = "Khoảng ngày không hợp lệ."; return; }
            Busy = true;
            try
            {
                var from = FromDate?.Date; var to = ToDate?.Date;
                var program = SelectedProgram;
                var device = SelectedDevice;
                var all = await ExternalDashboardService.LoadAsync(program.Id, device.Id);
                LoadedScope = $"{program.Year} · {program.Name} | {device.Name} | Từ {from?.ToString("dd/MM/yyyy") ?? "đầu kỳ"} đến {to?.ToString("dd/MM/yyyy") ?? "cuối kỳ"}";
                _rows = all.Where(x => (!from.HasValue || x.Date.Date >= from.Value) && (!to.HasValue || x.Date.Date <= to.Value)).ToList();
                var previousId = SelectedTest?.Id;
                Tests = _rows.Select(x => x.Result.IdTestNavigation).Where(x => x != null).GroupBy(x => x.Id).Select(g => g.First()).OrderBy(x => x.Name).ToList();
                OnPropertyChanged(nameof(Tests));
                OnPropertyChanged(nameof(AllRows));
                SelectedTest = Tests.FirstOrDefault(x => x.Id == previousId) ?? Tests.FirstOrDefault();
                SelectTest();
                NotifyTotals();
                Status = _rows.Count == 0 ? "Không có dữ liệu phù hợp." : $"Đã tải {Total} kết quả. Xếp theo mã đợt tăng dần. Biểu đồ dùng Z-score hợp lệ mới nhất mỗi đợt. Bảng giữ mọi kết quả.";
            }
            catch (Exception ex) { Status = "Không thể tải dữ liệu: " + ex.Message; }
            finally { Busy = false; }
        }
        private void NotifyTotals()
        {
            foreach (var name in new[] { nameof(Total), nameof(PassRate), nameof(ReviewCount), nameof(FailCount), nameof(WarningCount), nameof(OtherCount) }) OnPropertyChanged(name);
        }

        private void SelectTest()
        {
            Rows = _rows.Where(x => x.Result.IdTest == SelectedTest?.Id).ToList();
            Points = Rows.Where(x => x.ZScore.HasValue && double.IsFinite(x.ZScore.Value) && x.Result.ExternalRoundId.HasValue)
                .GroupBy(x => x.Result.ExternalRoundId).Select(g => g.OrderByDescending(x => x.Result.ResultSavedAt ?? x.Result.DateRun).ThenByDescending(x => x.Result.Id).First()).ToList();
            BiasPoints = Rows.Where(x => x.Result.ExternalRoundId.HasValue)
                .GroupBy(x => x.Result.ExternalRoundId)
                .Select(g => g.OrderByDescending(x => x.Result.ResultSavedAt ?? x.Result.DateRun).ThenByDescending(x => x.Result.Id).First()).ToList();
            OnPropertyChanged(nameof(Rows)); OnPropertyChanged(nameof(Points)); OnPropertyChanged(nameof(BiasPoints));
            SelectedRow = Rows.LastOrDefault();
        }
    }
}
