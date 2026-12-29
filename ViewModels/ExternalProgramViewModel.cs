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

        public System.Windows.Data.ListCollectionView VisiblePrograms { get; }
        public ObservableCollection<int> Years { get; } = new(
            Enumerable.Range(2000, DateTime.Today.Year + 11 - 2000).Reverse());
        public System.Collections.Generic.IEnumerable<string> FilterYears =>
            new[] { "Tất cả" }.Concat(Programs.Select(p => p.Year)
                .Concat(new[] { DateTime.Today.Year, DateTime.Today.Year + 1 })
                .Select(y => y.ToString()).Append(_yearFilter).Where(y => y != "Tất cả")
                .Distinct().OrderByDescending(y => y));
        public int[] Months { get; } = Enumerable.Range(1, 12).ToArray();
        public const string DutyRoster = "Theo bảng công tác";
        public ObservableCollection<string> Performers { get; } = new() { DutyRoster };
        private string _yearFilter = "Tất cả";
        public string YearFilter
        {
            get => _yearFilter;
            set
            {
                if (string.IsNullOrEmpty(value) || _yearFilter == value) return;
                _yearFilter = value;
                OnPropertyChanged();
                VisiblePrograms.Refresh();
                SelectedProgram = VisiblePrograms.Cast<ExternalProgram>().FirstOrDefault();
                if (SelectedProgram == null && int.TryParse(value, out var year)) NewYear = year;
            }
        }

        private readonly System.Collections.Generic.HashSet<int> _editedPrograms = new();
        private readonly System.Collections.Generic.HashSet<int> _editedRounds = new();
        private Task _roundLoad = Task.CompletedTask;
        private int? _lastSavedRoundId;
        private ExternalRound? _lastEditedRound;
        private bool _saving;
        public bool CanOpenSchedule => !_saving;
        public async Task WaitForRoundsAsync()
        {
            Task current;
            do
            {
                current = _roundLoad;
                await current;
            } while (current != _roundLoad);
        }
        public bool HasPendingScheduleChanges => _roundsDirty || _editedPrograms.Count > 0 || Programs.Any(p => p.Id == 0);
        public ExternalRound? ScheduleTarget =>
            SelectedRound ?? Rounds.FirstOrDefault(r => r.Id == _lastSavedRoundId);
        private int? _loadedRoundsFor;
        private bool _roundsDirty;
        public bool CanSwitchProgram => !_roundsDirty;
        private void SetRoundsDirty(bool value)
        {
            _roundsDirty = value;
            CommandManager.InvalidateRequerySuggested();
            OnPropertyChanged(nameof(CanSwitchProgram));
        }

        public ICommand UseDeadlineCommand { get; }
        public int? PlanYearChoice
        {
            get => NewPlanYear ?? NewSubmissionDeadline?.Year;
            set
            {
                if (!value.HasValue) return;
                NewPlanYear = value;
                NewPlanMonth ??= NewSubmissionDeadline?.Month;
                NotifyPlan();
            }
        }
        public int? PlanMonthChoice
        {
            get => NewPlanMonth ?? NewSubmissionDeadline?.Month;
            set
            {
                if (!value.HasValue) return;
                NewPlanMonth = value;
                NewPlanYear ??= NewSubmissionDeadline?.Year ?? SelectedProgram?.Year ?? NewYear;
                NotifyPlan();
            }
        }
        private void NotifyPlan()
        {
            OnPropertyChanged(nameof(PlanYearChoice));
            OnPropertyChanged(nameof(PlanMonthChoice));
        }

        private ExternalProgram? _selectedProgram;

        public ExternalProgram? SelectedProgram
        {
            get => _selectedProgram;
            set
            {
                if (ReferenceEquals(_selectedProgram, value))
                    return;

                _loadedRoundsFor = null;
                _roundLoad = Task.CompletedTask;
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
                NewProgramCode = value.ProgramCode ?? "";
                NewVendor = value.Vendor ?? string.Empty;
                NewIsActive = value.IsActive;

                Rounds.Clear();
                SelectedRound = null;
                ClearRoundInputs();

                if (value.Id > 0)
                    _roundLoad = LoadRoundsAsync();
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

        private readonly System.Collections.Generic.Dictionary<int,string?> _originalCodes = new();
        private readonly System.Collections.Generic.Dictionary<int,ExternalRound> _originalRounds = new();
        private string _newProgramCode = "";
        public string NewProgramCode { get => _newProgramCode; set { _newProgramCode = value; OnPropertyChanged(); } }
        private int? _newPlanYear;
        public int? NewPlanYear { get => _newPlanYear; set { _newPlanYear = value; OnPropertyChanged(); } }
        private int? _newPlanMonth;
        public int? NewPlanMonth { get => _newPlanMonth; set { _newPlanMonth = value; OnPropertyChanged(); } }
        private DateTime? _newSubmittedAt;
        public DateTime? NewSubmittedAt { get => _newSubmittedAt; set { _newSubmittedAt = value; OnPropertyChanged(); } }
        private DateTime? _newSubmissionDeadline;
        private DateTime? _plannedOverride;
        public DateTime? NewPlannedRunDate
        {
            get => _plannedOverride ?? ExternalRound.DefaultRunDate(NewSubmissionDeadline);
            set
            {
                _plannedOverride = value?.Date == ExternalRound.DefaultRunDate(NewSubmissionDeadline) ? null : value?.Date;
                OnPropertyChanged();
            }
        }

        public DateTime? NewSubmissionDeadline
        {
            get => _newSubmissionDeadline;
            set
            {
                _newSubmissionDeadline = value?.Date;
                OnPropertyChanged();
                OnPropertyChanged(nameof(NewPlannedRunDate));
                NotifyPlan();
            }
        }
        private DateTime? _newExpectedReportDate;
        public DateTime? NewExpectedReportDate { get => _newExpectedReportDate; set { _newExpectedReportDate = value; OnPropertyChanged(); } }
        private string _newPlannedRunNote = "";
        public string NewPlannedRunNote { get => _newPlannedRunNote; set { _newPlannedRunNote = value; OnPropertyChanged(); } }
        private DateTime? _newSchedulePerformedAt;
        public DateTime? NewSchedulePerformedAt { get => _newSchedulePerformedAt; set { _newSchedulePerformedAt = value; OnPropertyChanged(); } }
        private string _newSchedulePerformedBy = DutyRoster;
        public string NewSchedulePerformedBy { get => _newSchedulePerformedBy; set { if (string.IsNullOrWhiteSpace(value)) return; _newSchedulePerformedBy = value; OnPropertyChanged(); } }
        // Round input fields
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
            VisiblePrograms = new System.Windows.Data.ListCollectionView(Programs);
            VisiblePrograms.Filter = item => YearFilter == "Tất cả" ||
                (item is ExternalProgram p && p.Year.ToString() == YearFilter);
            UseDeadlineCommand = new RelayCommand<object>(_ => true, _ =>
            {
                NewPlanYear = null;
                NewPlanMonth = null;
                NotifyPlan();
            });
            AddCommand = new RelayCommand<object>(
                _ => CanSwitchProgram,
                _ => AddProgram());

            UpdateCommand = new RelayCommand<object>(
                _ => CanSwitchProgram && SelectedProgram != null,
                _ => UpdateProgram());

            SaveCommand = new RelayCommand<object>(
                _ => !_saving && Programs.Any(),
                async _ => await SaveAsync());

            DeleteCommand = new RelayCommand<object>(
                _ => CanSwitchProgram && SelectedProgram != null,
                async _ => await DeleteProgramAsync());

            RefreshCommand = new RelayCommand<object>(
                _ => !_saving,
                async _ => await LoadAsync());

            LoadedCommand = new RelayCommand<object>(
                _ => true,
                async _ => await LoadAsync());

            AddRoundCommand = new RelayCommand<object>(
                _ => SelectedProgram?.Id > 0 && _loadedRoundsFor == SelectedProgram.Id,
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
                if (ReferenceEquals(_selectedRound, value))
                    return;

                _selectedRound = value;
                OnPropertyChanged();

                if (value == null)
                {
                    ClearRoundInputs();
                    return;
                }

                NewPlanYear = value.PlanYear;
                NewPlanMonth = value.PlanMonth;
                _plannedOverride = value.PlannedRunOverride;
                NewSubmissionDeadline = value.SubmissionDeadline;
                NewSubmittedAt = value.SubmittedAt;
                NewExpectedReportDate = value.ExpectedReportDate;
                NewPlannedRunNote = value.PlannedRunNote ?? "";
                NewSchedulePerformedAt = value.SchedulePerformedAt;
                NewSchedulePerformedBy = string.IsNullOrWhiteSpace(value.SchedulePerformedBy) ? DutyRoster : value.SchedulePerformedBy;
                NewRoundName = value.DisplayName;
                NewRoundDate = value.RoundDate;
                NewReceivedAt = value.ReceivedAt;
                NewResultDate = value.ResultDate;
                NewRoundNotes = value.Notes ?? string.Empty;
                NewRoundStatus = value.Status;
            }
        }

        public Task ReloadForScheduleAsync() => LoadAsync();

        internal async Task LoadAsync(int? preferredProgramId = null)
        {
            try
            {
                using var db = new QcManagmentContext();

                var programs = await db.ExternalPrograms
                    .AsNoTracking()
                    .OrderByDescending(program => program.Year)
                    .ThenBy(program => program.Name)
                    .ToListAsync();

                var names = await db.Users.AsNoTracking().Select(u => u.DisplayName).ToListAsync();
                var previousId = preferredProgramId ?? SelectedProgram?.Id;
                SelectedProgram = null;
                Performers.Clear();
                Performers.Add(DutyRoster);
                foreach (var name in names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).Distinct().OrderBy(n => n))
                    if (name != DutyRoster) Performers.Add(name);
                NewSchedulePerformedBy = DutyRoster;
                foreach (var year in programs.Select(p => p.Year).Distinct())
                    if (!Years.Contains(year)) Years.Insert(0, year);

                SetRoundsDirty(false);
                _editedPrograms.Clear();
                _editedRounds.Clear();
                _lastEditedRound = null;
                _originalCodes.Clear();
                foreach (var p in programs) _originalCodes[p.Id] = p.ProgramCode;
                Programs.Clear();

                foreach (var program in programs)
                    Programs.Add(program);

                OnPropertyChanged(nameof(FilterYears));
                OnPropertyChanged(nameof(YearFilter));
                SelectedProgram = VisiblePrograms.Cast<ExternalProgram>().FirstOrDefault(p => p.Id == previousId)
                    ?? VisiblePrograms.Cast<ExternalProgram>().FirstOrDefault();
                if (SelectedProgram == null && int.TryParse(YearFilter, out var y)) NewYear = y;
                await WaitForRoundsAsync();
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
            if (SelectedProgram == null || SelectedProgram.Id <= 0)
                return;
            int programId = SelectedProgram.Id;

            try
            {
                using var db = new QcManagmentContext();

                var rounds = await db.ExternalRounds
                    .AsNoTracking()
                    .Where(round =>
                        round.ExternalProgramId == programId)
                    .OrderByDescending(round => round.RoundDate)
                    .ThenBy(round => round.RoundCode)
                    .ToListAsync();

                var ids = rounds.Select(r => r.Id).ToList();
                var imports = await db.ExternalResults.AsNoTracking().Where(r => r.ExternalRoundId.HasValue && ids.Contains(r.ExternalRoundId.Value) && r.ResultSavedAt.HasValue).Select(r => new { r.ExternalRoundId, r.ResultSavedAt, r.EvaluatedBy }).ToListAsync();
                if (SelectedProgram?.Id != programId || _roundsDirty) return;
                foreach (var round in rounds)
                {
                    if (!string.IsNullOrWhiteSpace(round.SchedulePerformedBy) && !Performers.Contains(round.SchedulePerformedBy))
                        Performers.Add(round.SchedulePerformedBy);
                    if (round.PlanYear is int year && !Years.Contains(year)) Years.Insert(0, year);
                    var latest = imports.Where(r => r.ExternalRoundId == round.Id).OrderByDescending(r => r.ResultSavedAt).FirstOrDefault();
                    if (latest != null) round.ReportImportSummary = DateTime.SpecifyKind(latest.ResultSavedAt!.Value, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm") + (string.IsNullOrWhiteSpace(latest.EvaluatedBy) ? "" : " · " + latest.EvaluatedBy);
                }
                _originalRounds.Clear();
                foreach (var r in rounds) _originalRounds[r.Id] = new ExternalRound { PlanYear = r.PlanYear, PlanMonth = r.PlanMonth, SubmissionDeadline = r.SubmissionDeadline, PlannedRunOverride = r.PlannedRunOverride, ExpectedReportDate = r.ExpectedReportDate, PlannedRunNote = r.PlannedRunNote, SchedulePerformedAt = r.SchedulePerformedAt, SchedulePerformedBy = r.SchedulePerformedBy, SubmittedAt = r.SubmittedAt, ReceivedAt = r.ReceivedAt };
                Rounds.Clear();

                foreach (var round in rounds)
                    Rounds.Add(round);
                _loadedRoundsFor = programId;
                CommandManager.InvalidateRequerySuggested();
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
                ProgramCode = string.IsNullOrWhiteSpace(NewProgramCode) ? null : NewProgramCode.Trim(),
                Vendor = string.IsNullOrWhiteSpace(NewVendor)
                    ? null
                    : NewVendor.Trim(),
                IsActive = NewIsActive,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = UserManager.Instance.CurrentUser?.DisplayName
            };

            Programs.Insert(0, program);
            OnPropertyChanged(nameof(FilterYears));
            if (YearFilter != "Tất cả" && YearFilter != program.Year.ToString()) YearFilter = program.Year.ToString();
            OnPropertyChanged(nameof(YearFilter));
            SelectedProgram = program;

            NewYear = program.Year;
            NewName = string.Empty;
            NewProgramCode = "";
            NewVendor = string.Empty;

            OnPropertyChanged(nameof(NewYear));
            OnPropertyChanged(nameof(NewName));
            OnPropertyChanged(nameof(NewVendor));
        }

        private string GenerateRoundCode()
        {
            var used = Rounds.Select(r => r.RoundCode.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            long next = used.Select(code => int.TryParse(code, out int n) && n > 0 ? (long)n : 0L)
                .DefaultIfEmpty(0L).Max() + 1;
            for (long i = next; ; i++)
            {
                var code = i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
                if (!used.Contains(code)) return code;
            }
        }

        private void AddRound()
        {
            if (SelectedProgram == null || SelectedProgram.Id <= 0 || _loadedRoundsFor != SelectedProgram.Id)
                return;

            if (!ValidateRoundInputs())
                return;

            var duplicate = Rounds.Any(round =>
                string.Equals(
                    round.DisplayName?.Trim(),
                    NewRoundName.Trim(),
                    StringComparison.OrdinalIgnoreCase));

            if (duplicate)
            {
                MessageBox.Show(
                    "Tên đợt đã tồn tại trong chương trình này.",
                    "Dữ liệu trùng",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            var round = new ExternalRound
            {
                ExternalProgramId = SelectedProgram.Id,
                RoundCode = GenerateRoundCode(),
                RoundName = string.IsNullOrWhiteSpace(NewRoundName)
                    ? null
                    : NewRoundName.Trim(),
                RoundDate = NewSubmissionDeadline?.Date,
                SubmittedAt = NewSubmittedAt,
                PlanYear = NewPlanYear,
                PlanMonth = NewPlanMonth,
                SubmissionDeadline = NewSubmissionDeadline,
                PlannedRunOverride = _plannedOverride,
                ExpectedReportDate = NewExpectedReportDate,
                PlannedRunNote = string.IsNullOrWhiteSpace(NewPlannedRunNote) ? null : NewPlannedRunNote.Trim(),
                SchedulePerformedAt = NewSchedulePerformedAt,
                SchedulePerformedBy = string.IsNullOrWhiteSpace(NewSchedulePerformedBy) ? null : NewSchedulePerformedBy.Trim(),
                ReceivedAt = NewReceivedAt,
                
                Status = NewRoundStatus,
                Notes = string.IsNullOrWhiteSpace(NewRoundNotes)
                    ? null
                    : NewRoundNotes.Trim(),
                CreatedAt = DateTime.UtcNow,
                CreatedBy = UserManager.Instance.CurrentUser?.DisplayName
            };

            SetRoundsDirty(true);
            _lastEditedRound = round;
            Rounds.Insert(0, round);
            SelectedRound = null;
            ClearRoundInputs();
        }

        private void UpdateProgram()
        {
            if (SelectedProgram == null)
                return;

            if (!ValidateProgramInputs())
                return;

            _editedPrograms.Add(SelectedProgram.Id);
            SelectedProgram.Year = NewYear;
            SelectedProgram.Name = NewName.Trim();
            SelectedProgram.ProgramCode = string.IsNullOrWhiteSpace(NewProgramCode) ? null : NewProgramCode.Trim();
            SelectedProgram.Vendor = string.IsNullOrWhiteSpace(NewVendor)
                ? null
                : NewVendor.Trim();
            SelectedProgram.IsActive = NewIsActive;

            var updatedProgram = SelectedProgram;
            var index = Programs.IndexOf(updatedProgram);

            if (index >= 0)
            {
                // ObservableCollection phát sinh CollectionChanged,
                // giúp DataGrid hiển thị lại toàn bộ dòng.
                Programs[index] = updatedProgram;
                OnPropertyChanged(nameof(FilterYears));
                if (YearFilter != "Tất cả" && YearFilter != updatedProgram.Year.ToString())
                    YearFilter = updatedProgram.Year.ToString();
                OnPropertyChanged(nameof(YearFilter));
                VisiblePrograms.Refresh();
                SelectedProgram = updatedProgram;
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
                !ReferenceEquals(round, SelectedRound) &&
                string.Equals(
                    round.DisplayName?.Trim(),
                    NewRoundName.Trim(),
                    StringComparison.OrdinalIgnoreCase));

            if (duplicate)
            {
                MessageBox.Show(
                    "Tên đợt đã tồn tại trong chương trình này.",
                    "Dữ liệu trùng",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            SetRoundsDirty(true);
            _lastEditedRound = SelectedRound;
            _editedRounds.Add(SelectedRound.Id);
            SelectedRound.RoundName = string.IsNullOrWhiteSpace(NewRoundName)
                ? null
                : NewRoundName.Trim();
            SelectedRound.SubmittedAt = NewSubmittedAt;
            SelectedRound.PlanYear = NewPlanYear;
            SelectedRound.PlanMonth = NewPlanMonth;
            SelectedRound.SubmissionDeadline = NewSubmissionDeadline;
            SelectedRound.PlannedRunOverride = _plannedOverride;
            SelectedRound.ExpectedReportDate = NewExpectedReportDate;
            SelectedRound.PlannedRunNote = string.IsNullOrWhiteSpace(NewPlannedRunNote) ? null : NewPlannedRunNote.Trim();
            SelectedRound.SchedulePerformedAt = NewSchedulePerformedAt;
            SelectedRound.SchedulePerformedBy = string.IsNullOrWhiteSpace(NewSchedulePerformedBy) ? null : NewSchedulePerformedBy.Trim();
            SelectedRound.ReceivedAt = NewReceivedAt;
            // Preserve legacy ResultDate; its original meaning is not assumed.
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
            if (_saving) return;
            _saving = true;
            OnPropertyChanged(nameof(CanOpenSchedule));
            try
            {
                using var db = new QcManagmentContext();

                foreach (var program in Programs.Where(p => p.Id == 0 || _editedPrograms.Contains(p.Id)))
                {
                    if (program.Id == 0)
                    {
                        db.ExternalPrograms.Add(program);
                    }
                    else
                    {
                        db.ExternalPrograms.Attach(program);
                        db.Entry(program).State = EntityState.Modified;
                        db.Entry(program).Property(p => p.ProgramCode).IsModified = _originalCodes.TryGetValue(program.Id, out var originalCode) && originalCode != program.ProgramCode;
                    }
                }

                await db.SaveChangesAsync();

                foreach (var round in Rounds.Where(r => r.Id == 0 || _editedRounds.Contains(r.Id)).ToList())
                {
                    if (round.ExternalProgramId != SelectedProgram?.Id) throw new InvalidOperationException("Đợt không thuộc chương trình đã chọn.");

                    if (round.Id == 0)
                    {
                        db.ExternalRounds.Add(round);
                    }
                    else
                    {
                        db.ExternalRounds.Attach(round);
                        db.Entry(round).State = EntityState.Modified;
                        db.Entry(round).Property(r => r.RoundDate).IsModified = false;
                        db.Entry(round).Property(r => r.ResultDate).IsModified = false;
                        db.Entry(round).Property(r => r.ReceivedAt).IsModified = _originalRounds.TryGetValue(round.Id, out var originalReceivedAt) && originalReceivedAt.ReceivedAt != round.ReceivedAt;
                        db.Entry(round).Property(r => r.SubmittedAt).IsModified = _originalRounds.TryGetValue(round.Id, out var originalSubmittedAt) && originalSubmittedAt.SubmittedAt != round.SubmittedAt;
                        db.Entry(round).Property(r => r.PlanYear).IsModified = _originalRounds.TryGetValue(round.Id, out var originalPlanYear) && originalPlanYear.PlanYear != round.PlanYear;
                        db.Entry(round).Property(r => r.PlanMonth).IsModified = _originalRounds.TryGetValue(round.Id, out var originalPlanMonth) && originalPlanMonth.PlanMonth != round.PlanMonth;
                        db.Entry(round).Property(r => r.SubmissionDeadline).IsModified = _originalRounds.TryGetValue(round.Id, out var originalSubmissionDeadline) && originalSubmissionDeadline.SubmissionDeadline != round.SubmissionDeadline;
                        db.Entry(round).Property(r => r.PlannedRunOverride).IsModified = _originalRounds.TryGetValue(round.Id, out var previousRun) && previousRun.PlannedRunOverride != round.PlannedRunOverride;
                        db.Entry(round).Property(r => r.ExpectedReportDate).IsModified = _originalRounds.TryGetValue(round.Id, out var originalExpectedReportDate) && originalExpectedReportDate.ExpectedReportDate != round.ExpectedReportDate;
                        db.Entry(round).Property(r => r.PlannedRunNote).IsModified = _originalRounds.TryGetValue(round.Id, out var originalPlannedRunNote) && originalPlannedRunNote.PlannedRunNote != round.PlannedRunNote;
                        db.Entry(round).Property(r => r.SchedulePerformedAt).IsModified = _originalRounds.TryGetValue(round.Id, out var originalSchedulePerformedAt) && originalSchedulePerformedAt.SchedulePerformedAt != round.SchedulePerformedAt;
                        db.Entry(round).Property(r => r.SchedulePerformedBy).IsModified = _originalRounds.TryGetValue(round.Id, out var originalSchedulePerformedBy) && originalSchedulePerformedBy.SchedulePerformedBy != round.SchedulePerformedBy;
                    }
                }

                await db.SaveChangesAsync();
                _lastSavedRoundId = (_lastEditedRound ?? SelectedRound)?.Id;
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
            finally
            {
                _saving = false;
                OnPropertyChanged(nameof(CanOpenSchedule));
                CommandManager.InvalidateRequerySuggested();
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
                SelectedProgram = VisiblePrograms.Cast<ExternalProgram>().FirstOrDefault();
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

                _editedRounds.Remove(SelectedRound.Id);
                Rounds.Remove(SelectedRound);
                SetRoundsDirty(Rounds.Any(r => r.Id == 0 || _editedRounds.Contains(r.Id)));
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
            if (int.TryParse(YearFilter, out var year)) NewYear = year;
            NewName = string.Empty;
            NewProgramCode = "";
            NewVendor = string.Empty;
            NewIsActive = true;

            OnPropertyChanged(nameof(NewYear));
            OnPropertyChanged(nameof(NewName));
            OnPropertyChanged(nameof(NewVendor));
            OnPropertyChanged(nameof(NewIsActive));
        }

        private void ClearRoundInputs()
        {
            NewPlanYear = null;
            NewPlanMonth = null;
            _plannedOverride = null;
            NewSubmissionDeadline = null;
            NewSubmittedAt = null;
            NewExpectedReportDate = null;
            NewPlannedRunNote = "";
            NewSchedulePerformedAt = null;
            NewSchedulePerformedBy = DutyRoster;
            NewRoundName = string.Empty;
            NewRoundDate = DateTime.Today;
            NewReceivedAt = null;
            NewResultDate = null;
            NewRoundNotes = string.Empty;
            NewRoundStatus = 0;
            OnPropertyChanged(nameof(NewRoundStatus));
            OnPropertyChanged(nameof(NewRoundName));
            OnPropertyChanged(nameof(NewRoundDate));
            OnPropertyChanged(nameof(NewReceivedAt));
            OnPropertyChanged(nameof(NewResultDate));
            OnPropertyChanged(nameof(NewRoundNotes));
        }

        private bool ValidateProgramInputs()
        {
            if (NewProgramCode.Trim().Length > 100) { MessageBox.Show("Mã chương trình tối đa 100 ký tự."); return false; }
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
            if (NewPlanYear.HasValue != NewPlanMonth.HasValue || NewPlanYear is < 2000 or > 9998 || NewPlanMonth is < 1 or > 12)
            { MessageBox.Show("Nhập cả năm và tháng kế hoạch hợp lệ, hoặc để trống cả hai."); return false; }
            if (NewSubmissionDeadline.HasValue && NewPlannedRunDate > NewSubmissionDeadline.Value.Date)
            { MessageBox.Show("Ngày dự kiến chạy không được sau hạn gửi kết quả."); return false; }
            if (NewSubmissionDeadline.HasValue && NewExpectedReportDate.HasValue && NewExpectedReportDate.Value.Date < NewSubmissionDeadline.Value.Date)
            { MessageBox.Show("Ngày dự kiến bản phân tích không được trước hạn gửi."); return false; }
            if (NewPlannedRunNote.Trim().Length > 250 || NewSchedulePerformedBy.Trim().Length > 500)
            { MessageBox.Show("Ghi chú tối đa 250 ký tự, người thực hiện tối đa 500 ký tự."); return false; }
            if (NewRoundName.Trim().Length > 200) { MessageBox.Show("Tên đợt tối đa 200 ký tự."); return false; }
            if (string.IsNullOrWhiteSpace(NewRoundName))
            {
                MessageBox.Show(
                    "Vui lòng nhập tên đợt ngoại kiểm.",
                    "Thiếu thông tin",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return false;
            }

            if (NewSubmittedAt.HasValue && NewSchedulePerformedAt.HasValue && NewSubmittedAt.Value.Date < NewSchedulePerformedAt.Value.Date)
            { MessageBox.Show("Ngày gửi không được trước ngày thực hiện."); return false; }
            if (NewReceivedAt.HasValue && NewSubmittedAt.HasValue && NewReceivedAt.Value.Date < NewSubmittedAt.Value.Date)
            { MessageBox.Show("Ngày nhận bản phân tích không được trước ngày gửi."); return false; }

            return true;
        }
    }
}