using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;

namespace QC_Management.ViewModels
{
    public class ExternalProgramViewModel : BaseViewModel
    {
        public ObservableCollection<ExternalProgram> Programs { get; }
            = new();

        public ObservableCollection<ExternalRound> Rounds { get; }
            = new();

        private ExternalProgram? _selectedProgram;

        public ExternalProgram? SelectedProgram
        {
            get => _selectedProgram;
            set
            {
                if (_selectedProgram?.Id == value?.Id)
                    return;

                _selectedProgram = value;
                OnPropertyChanged();

                if (value == null)
                {
                    ClearProgramInputs();
                    Rounds.Clear();
                    SelectedRound = null;
                    return;
                }

                NewYear = value.Year;
                NewName = value.Name;
                NewVendor = value.Vendor ?? string.Empty;
                NewIsActive = value.IsActive;

                Rounds.Clear();
                SelectedRound = null;
                ClearRoundInputs();

                if (value.Id > 0)
                    _ = LoadRoundsAsync();
            }
        }

        // Program input fields
        private int _newYear = DateTime.Now.Year;
        private string _newName = string.Empty;
        private string _newVendor = string.Empty;

        public int NewYear
        {
            get => _newYear;
            set
            {
                if (_newYear == value)
                    return;

                _newYear = value;
                OnPropertyChanged();
            }
        }

        public string NewName
        {
            get => _newName;
            set
            {
                if (_newName == value)
                    return;

                _newName = value;
                OnPropertyChanged();
            }
        }

        public string NewVendor
        {
            get => _newVendor;
            set
            {
                if (_newVendor == value)
                    return;

                _newVendor = value;
                OnPropertyChanged();
            }
        }

        // Round input fields
        private string _newRoundCode = string.Empty;
        private string _newRoundName = string.Empty;
        private DateTime? _newRoundDate = DateTime.Today;
        private DateTime? _newReceivedAt;
        private DateTime? _newResultDate;
        private string _newRoundNotes = string.Empty;
        private int _newRoundStatus;

        public int NewRoundStatus
        {
            get => _newRoundStatus;
            set
            {
                if (_newRoundStatus == value)
                    return;

                _newRoundStatus = value;
                OnPropertyChanged();
            }
        }
        public string NewRoundCode
        {
            get => _newRoundCode;
            set
            {
                if (_newRoundCode == value)
                    return;

                _newRoundCode = value;
                OnPropertyChanged();
            }
        }

        public string NewRoundName
        {
            get => _newRoundName;
            set
            {
                if (_newRoundName == value)
                    return;

                _newRoundName = value;
                OnPropertyChanged();
            }
        }

        public DateTime? NewRoundDate
        {
            get => _newRoundDate;
            set
            {
                if (_newRoundDate == value)
                    return;

                _newRoundDate = value;
                OnPropertyChanged();
            }
        }

        public DateTime? NewReceivedAt
        {
            get => _newReceivedAt;
            set
            {
                if (_newReceivedAt == value)
                    return;

                _newReceivedAt = value;
                OnPropertyChanged();
            }
        }

        public DateTime? NewResultDate
        {
            get => _newResultDate;
            set
            {
                if (_newResultDate == value)
                    return;

                _newResultDate = value;
                OnPropertyChanged();
            }
        }

        public string NewRoundNotes
        {
            get => _newRoundNotes;
            set
            {
                if (_newRoundNotes == value)
                    return;

                _newRoundNotes = value;
                OnPropertyChanged();
            }
        }

        //Active
        private bool _newIsActive = true;
        public bool NewIsActive
        {
            get => _newIsActive;
            set
            {
                if (_newIsActive == value)
                    return;

                _newIsActive = value;
                OnPropertyChanged();
            }
        }

        public ICommand AddCommand { get; }
        public ICommand UpdateCommand { get; }
        public ICommand SaveCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand RefreshCommand { get; }
        public ICommand LoadedCommand { get; }

        public ICommand AddRoundCommand { get; }
        public ICommand UpdateRoundCommand { get; }
        public ICommand DeleteRoundCommand { get; }

        public ExternalProgramViewModel()
        {
            AddCommand = new RelayCommand<object>(
                _ => true,
                _ => AddProgram());

            UpdateCommand = new RelayCommand<object>(
                _ => SelectedProgram != null,
                _ => UpdateProgram());

            SaveCommand = new RelayCommand<object>(
                _ => Programs.Any(),
                async _ => await SaveAsync());

            DeleteCommand = new RelayCommand<object>(
                _ => SelectedProgram != null,
                async _ => await DeleteProgramAsync());

            RefreshCommand = new RelayCommand<object>(
                _ => true,
                async _ => await LoadAsync());

            LoadedCommand = new RelayCommand<object>(
                _ => true,
                async _ => await LoadAsync());

            AddRoundCommand = new RelayCommand<object>(
                _ => SelectedProgram?.Id > 0,
                _ => AddRound());

            UpdateRoundCommand = new RelayCommand<object>(
                _ => SelectedRound != null,
                _ => UpdateRound());

            DeleteRoundCommand = new RelayCommand<object>(
                _ => SelectedRound != null,
                async _ => await DeleteRoundAsync());
        }

        private ExternalRound? _selectedRound;

        public ExternalRound? SelectedRound
        {
            get => _selectedRound;
            set
            {
                if (_selectedRound?.Id == value?.Id)
                    return;

                _selectedRound = value;
                OnPropertyChanged();

                if (value == null)
                {
                    ClearRoundInputs();
                    return;
                }

                NewRoundCode = value.RoundCode;
                NewRoundName = value.RoundName ?? string.Empty;
                NewRoundDate = value.RoundDate;
                NewReceivedAt = value.ReceivedAt;
                NewResultDate = value.ResultDate;
                NewRoundNotes = value.Notes ?? string.Empty;
                NewRoundStatus = value.Status;
            }
        }

        private async Task LoadAsync()
        {
            try
            {
                using var db = new QcManagmentContext();

                var programs = await db.ExternalPrograms
                    .AsNoTracking()
                    .OrderByDescending(program => program.Year)
                    .ThenBy(program => program.Name)
                    .ToListAsync();

                Programs.Clear();

                foreach (var program in programs)
                    Programs.Add(program);

                SelectedProgram = Programs.FirstOrDefault();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Không thể tải chương trình ngoại kiểm: {ex.Message}",
                    "Lỗi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private async Task LoadRoundsAsync()
        {
            if (SelectedProgram?.Id <= 0)
                return;

            try
            {
                using var db = new QcManagmentContext();

                var rounds = await db.ExternalRounds
                    .AsNoTracking()
                    .Where(round =>
                        round.ExternalProgramId == SelectedProgram.Id)
                    .OrderByDescending(round => round.RoundDate)
                    .ThenBy(round => round.RoundCode)
                    .ToListAsync();

                Rounds.Clear();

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

        private void AddProgram()
        {
            if (!ValidateProgramInputs())
                return;

            var program = new ExternalProgram
            {
                Year = NewYear,
                Name = NewName.Trim(),
                Vendor = string.IsNullOrWhiteSpace(NewVendor)
                    ? null
                    : NewVendor.Trim(),
                IsActive = NewIsActive,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = UserManager.Instance.CurrentUser?.DisplayName
            };

            Programs.Insert(0, program);
            SelectedProgram = program;

            NewYear = DateTime.Now.Year;
            NewName = string.Empty;
            NewVendor = string.Empty;

            OnPropertyChanged(nameof(NewYear));
            OnPropertyChanged(nameof(NewName));
            OnPropertyChanged(nameof(NewVendor));
        }

        private void AddRound()
        {
            if (SelectedProgram == null || SelectedProgram.Id <= 0)
                return;

            if (!ValidateRoundInputs())
                return;

            var duplicate = Rounds.Any(round =>
                string.Equals(
                    round.RoundCode?.Trim(),
                    NewRoundCode.Trim(),
                    StringComparison.OrdinalIgnoreCase));

            if (duplicate)
            {
                MessageBox.Show(
                    "Mã đợt đã tồn tại trong chương trình này.",
                    "Dữ liệu trùng",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            var round = new ExternalRound
            {
                ExternalProgramId = SelectedProgram.Id,
                ExternalProgram = SelectedProgram,
                RoundCode = NewRoundCode.Trim(),
                RoundName = string.IsNullOrWhiteSpace(NewRoundName)
                    ? null
                    : NewRoundName.Trim(),
                RoundDate = NewRoundDate,
                ReceivedAt = NewReceivedAt,
                ResultDate = NewResultDate,
                Status = NewRoundStatus,
                Notes = string.IsNullOrWhiteSpace(NewRoundNotes)
                    ? null
                    : NewRoundNotes.Trim(),
                CreatedAt = DateTime.UtcNow,
                CreatedBy = UserManager.Instance.CurrentUser?.DisplayName
            };

            Rounds.Insert(0, round);
            SelectedRound = round;
            ClearRoundInputs();
        }

        private void UpdateProgram()
        {
            if (SelectedProgram == null)
                return;

            if (!ValidateProgramInputs())
                return;

            SelectedProgram.Year = NewYear;
            SelectedProgram.Name = NewName.Trim();
            SelectedProgram.Vendor = string.IsNullOrWhiteSpace(NewVendor)
                ? null
                : NewVendor.Trim();
            SelectedProgram.IsActive = NewIsActive;

            var index = Programs.IndexOf(SelectedProgram);

            if (index >= 0)
            {
                // ObservableCollection phát sinh CollectionChanged,
                // giúp DataGrid hiển thị lại toàn bộ dòng.
                Programs[index] = SelectedProgram;
                SelectedProgram = Programs[index];
            }

            MessageBox.Show(
                "Đã cập nhật thông tin chương trình trên màn hình. " +
                "Bấm 'Lưu' để ghi vào cơ sở dữ liệu.",
                "Thông tin",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void UpdateRound()
        {
            if (SelectedRound == null || SelectedProgram == null)
                return;

            if (!ValidateRoundInputs())
                return;

            var duplicate = Rounds.Any(round =>
                round.Id != SelectedRound.Id &&
                string.Equals(
                    round.RoundCode?.Trim(),
                    NewRoundCode.Trim(),
                    StringComparison.OrdinalIgnoreCase));

            if (duplicate)
            {
                MessageBox.Show(
                    "Mã đợt đã tồn tại trong chương trình này.",
                    "Dữ liệu trùng",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            SelectedRound.RoundCode = NewRoundCode.Trim();
            SelectedRound.RoundName = string.IsNullOrWhiteSpace(NewRoundName)
                ? null
                : NewRoundName.Trim();
            SelectedRound.RoundDate = NewRoundDate;
            SelectedRound.ReceivedAt = NewReceivedAt;
            SelectedRound.ResultDate = NewResultDate;
            SelectedRound.Status = NewRoundStatus;
            SelectedRound.Notes = string.IsNullOrWhiteSpace(NewRoundNotes)
                ? null
                : NewRoundNotes.Trim();

            var index = Rounds.IndexOf(SelectedRound);

            if (index >= 0)
            {
                // Buộc DataGrid nhận biết dòng đã thay đổi.
                Rounds[index] = SelectedRound;
                SelectedRound = Rounds[index];
            }

            MessageBox.Show(
                "Đã cập nhật thông tin đợt trên màn hình. " +
                "Bấm 'Lưu' để ghi vào cơ sở dữ liệu.",
                "Thông tin",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private async Task SaveAsync()
        {
            try
            {
                using var db = new QcManagmentContext();

                foreach (var program in Programs)
                {
                    if (program.Id == 0)
                    {
                        db.ExternalPrograms.Add(program);
                    }
                    else
                    {
                        db.ExternalPrograms.Attach(program);
                        db.Entry(program).State = EntityState.Modified;
                        db.Entry(program).Property(p => p.ProgramCode).IsModified = false;
                    }
                }

                await db.SaveChangesAsync();

                foreach (var round in Rounds)
                {
                    round.ExternalProgramId = SelectedProgram!.Id;

                    if (round.Id == 0)
                    {
                        db.ExternalRounds.Add(round);
                    }
                    else
                    {
                        db.ExternalRounds.Attach(round);
                        db.Entry(round).State = EntityState.Modified;
                        db.Entry(round).Property(r => r.PlanYear).IsModified = false;
                        db.Entry(round).Property(r => r.PlanMonth).IsModified = false;
                        db.Entry(round).Property(r => r.SubmissionDeadline).IsModified = false;
                        db.Entry(round).Property(r => r.ExpectedReportDate).IsModified = false;
                        db.Entry(round).Property(r => r.PlannedRunNote).IsModified = false;
                        db.Entry(round).Property(r => r.SchedulePerformedAt).IsModified = false;
                        db.Entry(round).Property(r => r.SchedulePerformedBy).IsModified = false;
                    }
                }

                await db.SaveChangesAsync();
                await LoadAsync();

                MessageBox.Show(
                    "Đã lưu chương trình và các đợt ngoại kiểm.",
                    "Thành công",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (DbUpdateException ex)
            {
                MessageBox.Show(
                    $"Không thể lưu dữ liệu. Có thể mã đợt đã bị trùng.\n\n{ex.Message}",
                    "Lỗi dữ liệu",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Lưu dữ liệu thất bại: {ex.Message}",
                    "Lỗi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private async Task DeleteProgramAsync()
        {
            if (SelectedProgram == null)
                return;

            var answer = MessageBox.Show(
                $"Xóa chương trình '{SelectedProgram.Name}'?",
                "Xác nhận",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (answer != MessageBoxResult.Yes)
                return;

            try
            {
                using var db = new QcManagmentContext();

                if (SelectedProgram.Id > 0)
                {
                    var program = await db.ExternalPrograms
                        .FirstOrDefaultAsync(
                            item => item.Id == SelectedProgram.Id);

                    if (program != null)
                    {
                        db.ExternalPrograms.Remove(program);
                        await db.SaveChangesAsync();
                    }
                }

                Programs.Remove(SelectedProgram);
                SelectedProgram = Programs.FirstOrDefault();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Không thể xóa chương trình. Có thể chương trình đã có dữ liệu liên quan.\n\n{ex.Message}",
                    "Lỗi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private async Task DeleteRoundAsync()
        {
            if (SelectedRound == null)
                return;

            var answer = MessageBox.Show(
                $"Xóa đợt '{SelectedRound.DisplayName}'?",
                "Xác nhận",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (answer != MessageBoxResult.Yes)
                return;

            try
            {
                using var db = new QcManagmentContext();

                if (SelectedRound.Id > 0)
                {
                    var round = await db.ExternalRounds
                        .FirstOrDefaultAsync(
                            item => item.Id == SelectedRound.Id);

                    if (round != null)
                    {
                        db.ExternalRounds.Remove(round);
                        await db.SaveChangesAsync();
                    }
                }

                Rounds.Remove(SelectedRound);
                SelectedRound = Rounds.FirstOrDefault();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Không thể xóa đợt ngoại kiểm: {ex.Message}",
                    "Lỗi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void ClearProgramInputs()
        {
            NewYear = DateTime.Now.Year;
            NewName = string.Empty;
            NewVendor = string.Empty;
            NewIsActive = true;

            OnPropertyChanged(nameof(NewYear));
            OnPropertyChanged(nameof(NewName));
            OnPropertyChanged(nameof(NewVendor));
            OnPropertyChanged(nameof(NewIsActive));
        }

        private void ClearRoundInputs()
        {
            NewRoundCode = string.Empty;
            NewRoundName = string.Empty;
            NewRoundDate = DateTime.Today;
            NewReceivedAt = null;
            NewResultDate = null;
            NewRoundNotes = string.Empty;
            NewRoundStatus = 0;
            OnPropertyChanged(nameof(NewRoundStatus));
            OnPropertyChanged(nameof(NewRoundCode));
            OnPropertyChanged(nameof(NewRoundName));
            OnPropertyChanged(nameof(NewRoundDate));
            OnPropertyChanged(nameof(NewReceivedAt));
            OnPropertyChanged(nameof(NewResultDate));
            OnPropertyChanged(nameof(NewRoundNotes));
        }

        private bool ValidateProgramInputs()
        {
            if (NewYear < 2000)
            {
                MessageBox.Show(
                    "Năm chương trình không hợp lệ.",
                    "Dữ liệu không hợp lệ",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return false;
            }

            if (string.IsNullOrWhiteSpace(NewName))
            {
                MessageBox.Show(
                    "Vui lòng nhập tên chương trình ngoại kiểm.",
                    "Thiếu thông tin",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return false;
            }

            return true;
        }

        private bool ValidateRoundInputs()
        {
            if (string.IsNullOrWhiteSpace(NewRoundCode))
            {
                MessageBox.Show(
                    "Vui lòng nhập mã đợt ngoại kiểm.",
                    "Thiếu thông tin",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return false;
            }

            if (NewReceivedAt.HasValue &&
                NewRoundDate.HasValue &&
                NewReceivedAt.Value.Date < NewRoundDate.Value.Date)
            {
                MessageBox.Show(
                    "Ngày nhận kết quả không được trước ngày đợt.",
                    "Dữ liệu không hợp lệ",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return false;
            }

            if (NewResultDate.HasValue &&
                NewReceivedAt.HasValue &&
                NewResultDate.Value.Date < NewReceivedAt.Value.Date)
            {
                MessageBox.Show(
                    "Ngày trả kết quả không được trước ngày nhận kết quả.",
                    "Dữ liệu không hợp lệ",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return false;
            }

            return true;
        }
    }
}