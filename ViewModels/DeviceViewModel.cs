using QC_Management.Models;
using QC_Management.Services;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Data;
using System.ComponentModel;

namespace QC_Management.ViewModels
{
    public class DeviceViewModel : BaseViewModel
    {
        private List<Device> _devices = new();
        private List<Test> _tests = new();
        private Dictionary<int, string?> _original = new();
        private Dictionary<int, string?> _originalCodes = new();
        private Dictionary<int,string> _originalMethods=new();
        private Dictionary<int,string> _draftMethods=new();
        private bool _methodCatalogReady;
        private string _methodCatalogWarning="";
        private bool MethodChanged(DeviceTest link)=>_methodCatalogReady&&DeviceAssignmentPolicy.MethodChanged(
            _originalMethods.GetValueOrDefault(link.IdTest),_draftMethods.GetValueOrDefault(link.IdTest));
        private static string? Code(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        private bool CodeChanged(DeviceTest link) => Code(_originalCodes.GetValueOrDefault(link.IdTest)) != Code(link.MapString);
        public sealed record TestGroup(int? Id, string Name, bool All = false);
        public ObservableCollection<TestGroup> TestGroups { get; } = new();
        private TestGroup? _testGroup;
        public TestGroup? SelectedTestGroup
        {
            get => _testGroup;
            set { if (SetProperty(ref _testGroup, value)) RefreshTests(); }
        }
        private bool InGroup(Test test) => DeviceAssignmentPolicy.MatchesGroup(test.IdCategory,SelectedTestGroup?.Id,SelectedTestGroup?.All??true);
        private List<string> _defaults = SystemAdministration.BuiltInRules.ToList();
        private Device? _selectedItem;
        private Category? _filterCategory, _selectedCategory;
        private DeviceTest? _selectedDeviceTest;
        private string _displayName = "", _searchText = "", _deviceCode = "", _deviceStatus = Device.Active;
        private bool _loading, _busy, _useDefaultRules = true, _populatingRules;
        private List<string> _draftKeys = new();
        private string _bulkScope = "Tất cả định lượng";
        private bool _bulkReset;
        private string _assignmentFilter = "Tất cả";
        private AssignmentRow? _selectedAssignmentRow;
        private readonly Dictionary<int, DeviceTest> _removedMappings = new();
        private bool _refreshingAssignments;

        public sealed class AssignmentRow : BaseViewModel
        {
            private readonly DeviceViewModel _owner;
            public Test Test { get; }
            public AssignmentRow(DeviceViewModel owner, Test test) { _owner = owner; Test = test; }
            public string Name => Test.Name;
            public DeviceTest? Mapping => _owner.DeviceTestList.FirstOrDefault(x => x.IdTest == Test.Id);
            public string MapString
            {
                get => Mapping?.MapString ?? "";
                set
                {
                    var link = Mapping;
                    if (link == null || !_owner.Allowed || _owner._busy || link.MapString == value) return;
                    link.MapString = value;
                    _owner.NotifyMapEdit();
                }
            }
            public bool CanEditAnalyticalMethod=>IsAssigned&&_owner.Allowed&&!_owner._busy&&_owner._methodCatalogReady;
            public string AnalyticalMethod
            {
                get=>_owner._draftMethods.GetValueOrDefault(Test.Id)??"";
                set
                {
                    if(!CanEditAnalyticalMethod||AnalyticalMethod==(value??""))return;
                    _owner._draftMethods[Test.Id]=value??"";
                    OnPropertyChanged(nameof(AnalyticalMethod));
                    _owner.NotifyMapEdit();
                }
            }
            public bool IsAssigned
            {
                get => Mapping != null;
                set { if (value != IsAssigned) _owner.SetAssignment(Test, value); }
            }
            public string Status => IsAssigned ? (_owner._original.ContainsKey(Test.Id) ? "Đã gán" : "Mới gán") :
                (_owner._original.ContainsKey(Test.Id) ? "Chờ bỏ gán" : "Chưa gán");
            public string WestgardStatus => Mapping == null ? "—" : Mapping.WestgardRulesJson == null || (Parse(Mapping.WestgardRulesJson).Count == 0 && _owner._original.TryGetValue(Test.Id, out var old) && old == Mapping.WestgardRulesJson) ? "Mặc định" : "Riêng";
            public void Refresh()
            {
                OnPropertyChanged(nameof(MapString)); OnPropertyChanged(nameof(IsAssigned)); OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(WestgardStatus));
                OnPropertyChanged(nameof(AnalyticalMethod));OnPropertyChanged(nameof(CanEditAnalyticalMethod));
            }
        }
        public ObservableCollection<AssignmentRow> AssignmentRows { get; } = new();
        public ICollectionView AssignmentView { get; }
        public string[] AssignmentFilters { get; } = new[] { "Tất cả", "Đã gán", "Chưa gán" };
        public string AssignmentFilter
        {
            get=>_assignmentFilter;
            set
            {
                if(!SetProperty(ref _assignmentFilter,value??"Tất cả"))return;
                // Switching to assigned shows all assigned tests, regardless of
                // whichever category was previously used to find unassigned tests.
                if(_assignmentFilter=="Đã gán")
                {
                    _testGroup=TestGroups.FirstOrDefault(g=>g.All);
                    OnPropertyChanged(nameof(SelectedTestGroup));
                    RefreshTests();
                }
                else RefreshAssignmentView();
            }
        }
        public AssignmentRow? SelectedAssignmentRow
        {
            get => _selectedAssignmentRow;
            set
            {
                if (_refreshingAssignments) return;
                if (SetProperty(ref _selectedAssignmentRow, value)) SelectedDeviceTest = value?.Mapping;
            }
        }
        public int TotalAssignmentCount => AssignmentRows.Count;
        public int UnassignedCount => Math.Max(0, TotalAssignmentCount - AssignedCount);
        public int PendingAddCount => DeviceTestList.Count(x => !_original.ContainsKey(x.IdTest));
        public int PendingRemoveCount => _original.Keys.Count(id => !DeviceTestList.Any(x => x.IdTest == id));
        public string AssignmentChangeSummary =>
            (!MappingDirty?"Không có thay đổi danh mục":$"Thêm {PendingAddCount} · Bỏ {PendingRemoveCount} · MapString {DeviceTestList.Count(CodeChanged)} · Phương pháp {DeviceTestList.Count(MethodChanged)}")+
            (string.IsNullOrEmpty(_methodCatalogWarning)?"":" · "+_methodCatalogWarning);
        public bool? AllVisibleAssigned
        {
            get
            {
                var rows = AssignmentView.Cast<AssignmentRow>().ToList();
                return rows.Count == 0 ? false : rows.All(r => r.IsAssigned) ? true : rows.All(r => !r.IsAssigned) ? false : (bool?)null;
            }
            set
            {
                if (_refreshingAssignments || !Allowed || _busy || SelectedItem == null || !value.HasValue) return;
                var rows = AssignmentView.Cast<AssignmentRow>().ToList();
                foreach (var row in rows) SetAssignmentCore(row.Test, value.Value);
                RefreshTests();
            }
        }
        public ICommand UndoAssignmentsCommand { get; }
        public ICommand ToggleVisibleAssignmentsCommand { get; }

        public ObservableCollection<Device> List { get; } = new();
        public ObservableCollection<Category> CategorytList { get; } = new();
        public ObservableCollection<Test> TestList { get; } = new();
        public ObservableCollection<DeviceTest> DeviceTestList { get; } = new();
        public ObservableCollection<DeviceTest> AssignedVisible { get; } = new();
        public ObservableCollection<WestgardRuleItem> CurrentDeviceTestWestgardRuleItems { get; } = new();
        public string[] BulkScopes { get; } = { "Tất cả định lượng", "Chưa cấu hình riêng", "Các dòng được chọn" };
        public string BulkScope { get => _bulkScope; set => SetProperty(ref _bulkScope, value); }
        public bool BulkReset { get => _bulkReset; set => SetProperty(ref _bulkReset, value); }
        public class DeviceStatusOption
        {
            public string Key { get; set; } = "";
            public string Label { get; set; } = "";
        }
        public DeviceStatusOption[] DeviceStatuses { get; } = new[] {
            new DeviceStatusOption { Key = Device.Active, Label = "Hoạt động" },
            new DeviceStatusOption { Key = Device.Maintenance, Label = "Bảo trì" },
            new DeviceStatusOption { Key = Device.Inactive, Label = "Ngừng sử dụng" }
        };
        public string DeviceCode { get => _deviceCode; set { if (SetProperty(ref _deviceCode, value)) NotifyState(); } }
        public string DeviceStatus { get => _deviceStatus; set { if (SetProperty(ref _deviceStatus, value)) NotifyState(); } }
        public string IntegrationId => SelectedItem?.Id.ToString() ?? "Tự tạo khi lưu";
        public string DisplayName { get => _displayName; set { if (SetProperty(ref _displayName, value)) NotifyState(); } }
        public Category? SelectedCategory { get => _selectedCategory; set { if (SetProperty(ref _selectedCategory, value)) NotifyState(); } }
        public Category? FilterCategory
        {
            get => _filterCategory;
            set
            {
                if (_loading || _filterCategory == value) return;
                if (SelectedItem != null && value != null && SelectedItem.IdCategory != value.Id)
                {
                    if (!CanLeave()) { RestoreBinding(nameof(FilterCategory)); return; }
                    SelectDevice(null);
                }
                _filterCategory = value; OnPropertyChanged(); RefreshDevices();
            }
        }
        public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value)) RefreshTests(); } }
        public Device? SelectedItem
        {
            get => _selectedItem;
            set
            {
                if (_loading || ReferenceEquals(_selectedItem, value)) return;
                if (!CanLeave()) { RestoreBinding(nameof(SelectedItem)); return; }
                SelectDevice(value);
            }
        }
        public DeviceTest? SelectedDeviceTest
        {
            get => _selectedDeviceTest;
            set
            {
                if (ReferenceEquals(_selectedDeviceTest, value)) return;
                _selectedDeviceTest = value; OnPropertyChanged(); PopulateRules();
            }
        }
        public bool IsBusy => _busy;
        public bool IsDeviceSelected => SelectedItem != null;
        public bool IsRuleSelected => SelectedDeviceTest != null;
        public bool IsCustomRules => IsRuleSelected && !UseDefaultRules;
        public bool UseDefaultRules
        {
            get => _useDefaultRules;
            set
            {
                if (_populatingRules || SelectedDeviceTest == null || _useDefaultRules == value) return;
                _useDefaultRules = value;
                if (!value) _draftKeys = ApplicableDefaults(SelectedDeviceTest).ToList();
                UpdateRuleDraft();
                PopulateRules();
            }
        }
        public string RulesStatus => !IsRuleSelected ? "Chọn xét nghiệm đã gán" : UseDefaultRules ? "Mặc định hệ thống" : "Cấu hình riêng";
        public string SelectedDeviceName => SelectedItem?.Name ?? "Chưa chọn thiết bị";
        public string SelectedTestName => SelectedDeviceTest?.IdTestNavigation?.Name ?? "Chưa chọn xét nghiệm";
        public int AssignedCount => DeviceTestList.Count;
        public int AvailableCount => TestList.Count;
        private bool DeviceDirty => SelectedItem != null && (DisplayName != SelectedItem.Name || SelectedCategory?.Id != SelectedItem.IdCategory || DeviceCode != (SelectedItem.DeviceCode ?? "") || DeviceStatus != SelectedItem.DeviceStatus);
        private bool MappingDirty => SelectedItem != null && (DeviceTestList.Any(CodeChanged) || DeviceTestList.Any(MethodChanged) || !_original.Keys.OrderBy(x => x).SequenceEqual(DeviceTestList.Select(x => x.IdTest).OrderBy(x => x)));
        private bool RuleDirty => DeviceTestList.Any(x => _original.TryGetValue(x.IdTest, out var old) && !string.Equals(old, x.WestgardRulesJson, StringComparison.Ordinal));
        public bool HasChanges => DeviceDirty || MappingDirty || RuleDirty || (SelectedItem == null && (!string.IsNullOrWhiteSpace(DisplayName) || !string.IsNullOrWhiteSpace(DeviceCode) || DeviceStatus != Device.Active));
        public string ChangeStatus => HasChanges ? "Có thay đổi chưa lưu" : "Đã đồng bộ";
        private bool Allowed => UserManager.Instance.CurrentUser is { Id: > 0 } user && user.Role != 2;
        public ICommand OpenDeviceDetailsCommand { get; }
        public ICommand LoadedCommand { get; }
        public ICommand ReloadCommand { get; }
        public ICommand NewCommand { get; }
        public ICommand ClearFilterCommand { get; }
        public ICommand AddCommand { get; }
        public ICommand EditCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand AddTestCommand { get; }
        public ICommand RemoveCommand { get; }
        public ICommand SaveAssignmentsCommand { get; }
        public ICommand SaveRulesCommand { get; }
        public ICommand ApplyRulesToAllCommand { get; }

        public DeviceViewModel()
        {
            AssignmentView = CollectionViewSource.GetDefaultView(AssignmentRows);
            AssignmentView.Filter = obj => obj is AssignmentRow r && MatchesAssignmentFilter(r);
            ToggleVisibleAssignmentsCommand = new RelayCommand<object>(_ => Allowed && !_busy && SelectedItem != null && AssignmentView.Cast<AssignmentRow>().Any(), _ => AllVisibleAssigned = AllVisibleAssigned != true);
            UndoAssignmentsCommand = new RelayCommand<object>(_ => Allowed && !_busy && MappingDirty, _ => UndoAssignments());
            OpenDeviceDetailsCommand = new RelayCommand<object>(_ => Allowed && !_busy && SelectedItem != null, _ => OpenDeviceDetails());
            LoadedCommand = new RelayCommand<object>(_ => !_busy, async _ => await LoadAsync(false));
            ReloadCommand = new RelayCommand<object>(_ => !_busy, async _ => { if (CanLeave()) await LoadAsync(true); });
            NewCommand = new RelayCommand<object>(_ => !_busy, _ => { if (CanLeave()) SelectDevice(null); });
            ClearFilterCommand = new RelayCommand<object>(_ => !_busy, _ => FilterCategory = null);
            AddCommand = new RelayCommand<object>(_ => Allowed && !_busy && SelectedItem == null && !string.IsNullOrWhiteSpace(DisplayName), _ => SaveDevice(true));
            EditCommand = new RelayCommand<object>(_ => Allowed && !_busy && DeviceDirty && !string.IsNullOrWhiteSpace(DisplayName), _ => SaveDevice(false));
            DeleteCommand = new RelayCommand<object>(_ => Allowed && !_busy && SelectedItem != null, _ => DeleteDevice());
            AddTestCommand = new RelayCommand<IList>(p => Allowed && !_busy && IsDeviceSelected && p != null && p.Count > 0, p => AddTests(p));
            RemoveCommand = new RelayCommand<IList>(p => Allowed && !_busy && IsDeviceSelected && p != null && p.Count > 0, p => RemoveTests(p));
            SaveAssignmentsCommand = new RelayCommand<object>(_ => Allowed && !_busy && MappingDirty, _ => SaveAssignments());
            SaveRulesCommand = new RelayCommand<object>(_ => Allowed && !_busy && IsRuleSelected && SelectedDeviceTest!.Id > 0, _ => SaveRule());
            ApplyRulesToAllCommand = new RelayCommand<IList>(_ => Allowed && !_busy && IsRuleSelected, p => ApplyBulk(p));
        }

        private void OpenDeviceDetails()
        {
            if (!Allowed || SelectedItem == null) return;
            var dialog = new QC_Management.Views.DeviceDetailsWindow(SelectedItem.Id);
            var owner = System.Windows.Application.Current.MainWindow;
            if (owner != null) dialog.Owner = owner;
            dialog.ShowDialog();
        }

        public bool CanLeave()
        {
            if (_busy) return false;
            return !HasChanges || MessageBox.Show("Có thay đổi chưa lưu. Bỏ thay đổi và tiếp tục?", "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }
        private void RestoreBinding(string name)
        {
            System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() => OnPropertyChanged(name)));
        }
        private void NotifyMapEdit()
        {
            OnPropertyChanged(nameof(HasChanges));
            OnPropertyChanged(nameof(ChangeStatus));
            OnPropertyChanged(nameof(AssignmentChangeSummary));
            CommandManager.InvalidateRequerySuggested();
        }
        private void NotifyState()
        {
            foreach (var name in new[] { nameof(HasChanges), nameof(ChangeStatus), nameof(IsDeviceSelected), nameof(SelectedDeviceName), nameof(IntegrationId), nameof(AssignedCount), nameof(AvailableCount), nameof(IsBusy), nameof(TotalAssignmentCount), nameof(UnassignedCount), nameof(PendingAddCount), nameof(PendingRemoveCount), nameof(AssignmentChangeSummary) })
                OnPropertyChanged(name);
            foreach (var row in AssignmentRows) row.Refresh();
            OnPropertyChanged(nameof(AllVisibleAssigned));
            CommandManager.InvalidateRequerySuggested();
        }
        private async System.Threading.Tasks.Task LoadAsync(bool reload)
        {
            if (_busy) return;
            _busy = true; NotifyState();
            try
            {
                _defaults = await SystemAdministration.GetDefaultRulesAsync();
                using var db = new QcManagmentContext();
                CategorytList.Clear(); foreach (var c in db.Categories.AsNoTracking().OrderBy(x => x.Name)) CategorytList.Add(c);
                _tests = db.Tests.AsNoTracking().OrderBy(x => x.Name).ToList();
                TestGroups.Clear();
                TestGroups.Add(new TestGroup(null, "Tất cả nhóm", All: true));
                foreach (var category in CategorytList.Where(c => _tests.Any(t => t.IdCategory == c.Id)))
                    TestGroups.Add(new TestGroup(category.Id, category.Name));
                if (_tests.Any(t => t.IdCategory == null)) TestGroups.Add(new TestGroup(null, "Chưa phân nhóm"));
                SelectedTestGroup = TestGroups[0];
                _devices = db.Devices.AsNoTracking().Include(x => x.DeviceTests).ThenInclude(x => x.IdTestNavigation).Include(x => x.IdCategoryNavigation).OrderBy(x => x.Name).ToList();
                _filterCategory = null; OnPropertyChanged(nameof(FilterCategory));
                SelectDevice(null); RefreshDevices();
            }
            catch (Exception ex) { Error(ex); }
            finally { _busy = false; NotifyState(); }
        }
        private void RefreshDevices()
        {
            _loading = true;
            try
            {
                List.Clear(); foreach (var d in _devices.Where(d => FilterCategory == null || d.IdCategory == FilterCategory.Id).OrderBy(d => d.Name)) List.Add(d);
                OnPropertyChanged(nameof(SelectedItem));
            }
            finally { _loading = false; }
        }
        private void SelectDevice(Device? device)
        {
            _loading = true;
            try
            {
                _selectedItem = device; OnPropertyChanged(nameof(SelectedItem));
                _testGroup=TestGroups.FirstOrDefault(g=>g.All);OnPropertyChanged(nameof(SelectedTestGroup));
                _assignmentFilter=device?.DeviceTests.Any()==true?"Đã gán":"Tất cả";OnPropertyChanged(nameof(AssignmentFilter));
                _searchText="";OnPropertyChanged(nameof(SearchText));
                _displayName = device?.Name ?? ""; OnPropertyChanged(nameof(DisplayName));
                _deviceCode = device?.DeviceCode ?? ""; OnPropertyChanged(nameof(DeviceCode));
                _deviceStatus = device?.DeviceStatus ?? Device.Active; OnPropertyChanged(nameof(DeviceStatus));
                _selectedCategory = device == null ? FilterCategory : CategorytList.FirstOrDefault(c => c.Id == device.IdCategory); OnPropertyChanged(nameof(SelectedCategory));
                SelectedDeviceTest = null;
                DeviceTestList.Clear();
                _removedMappings.Clear();
                _selectedAssignmentRow = null; OnPropertyChanged(nameof(SelectedAssignmentRow));
                if (device != null)
                    foreach (var d in device.DeviceTests.OrderBy(x => x.IdTestNavigation?.Name))
                        DeviceTestList.Add(new DeviceTest { Id = d.Id, IdDevice = d.IdDevice, IdTest = d.IdTest, IdTestNavigation = d.IdTestNavigation, WestgardRulesJson = d.WestgardRulesJson, MapString = d.MapString });
                _original = DeviceTestList.ToDictionary(x => x.IdTest, x => x.WestgardRulesJson);
                _originalCodes = DeviceTestList.ToDictionary(x => x.IdTest, x => x.MapString);
                LoadAnalyticalMethods(device?.Id);
                AssignmentRows.Clear();
                if (device != null) foreach (var test in _tests) AssignmentRows.Add(new AssignmentRow(this, test));
                RefreshTests(); NotifyState();
            }
            finally { _loading = false; }
        }
        private void LoadAnalyticalMethods(int? deviceId)
        {
            _originalMethods=new();_draftMethods=new();_methodCatalogReady=false;_methodCatalogWarning="";
            if(!deviceId.HasValue)return;
            try
            {
                _originalMethods=LotVerificationBatchService.Methods(deviceId.Value);
                _draftMethods=new(_originalMethods);_methodCatalogReady=true;
            }
            catch(Exception ex)
            {
                // Existing device settings must remain usable on an older DB or
                // if this separate catalog cannot be read. Never save guessed blanks.
                _methodCatalogWarning="Không tải được phương pháp: "+LotVerificationBatchService.Error(ex);
            }
        }
        private void RefreshTests()
        {
            var selected = SelectedDeviceTest;
            var q = SearchText?.Trim() ?? "";
            bool Match(string? n) => string.IsNullOrEmpty(q) || (n ?? "").IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
            TestList.Clear(); AssignedVisible.Clear();
            if (SelectedItem != null)
            {
                var ids = DeviceTestList.Select(x => x.IdTest).ToHashSet();
                foreach (var test in _tests.Where(t => !ids.Contains(t.Id) && InGroup(t) && Match(t.Name))) TestList.Add(test);
                foreach (var row in DeviceTestList.Where(x => InGroup(x.IdTestNavigation) && Match(x.IdTestNavigation?.Name)).OrderBy(x => x.IdTestNavigation?.Name)) AssignedVisible.Add(row);
            }
            SelectedDeviceTest = selected != null && DeviceTestList.Contains(selected) ? selected : null;
            RefreshAssignmentView();
            NotifyState();
        }
        private void SaveDevice(bool add)
        {
            if (!Allowed || string.IsNullOrWhiteSpace(DisplayName)) return;
            try
            {
                using var db = new QcManagmentContext();
                using var tx = db.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
                var name = DisplayName.Trim();
                if (name.Length > 250) throw new InvalidOperationException("Tên thiết bị tối đa 250 ký tự.");
                var code = (DeviceCode ?? "").Trim().ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(code) || code.Length > 50) throw new InvalidOperationException("Nhập mã thiết bị (tối đa 50 ký tự).");
                if (!DeviceStatuses.Any(x => x.Key == DeviceStatus)) throw new InvalidOperationException("Chọn trạng thái hợp lệ.");
                int id = SelectedItem?.Id ?? 0;
                if (db.Devices.Any(x => x.Id != id && x.DeviceCode != null && x.DeviceCode.ToUpper() == code)) throw new InvalidOperationException("Mã thiết bị đã tồn tại.");
                if (db.Devices.Any(x => x.Id != id && x.Name.Trim().ToUpper() == name.ToUpper()))
                    throw new InvalidOperationException("Tên thiết bị đã tồn tại.");
                var d = add ? new Device() : db.Devices.Find(id) ?? throw new InvalidOperationException("Thiết bị không còn tồn tại.");
                if (!add && d.DeviceStatus != DeviceStatus && MessageBox.Show($"Đổi trạng thái của thiết bị '{name}' thành {DeviceStatuses.First(x => x.Key == DeviceStatus).Label}? Kết quả lịch sử không thay đổi.", "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                d.Name = name; d.IdCategory = SelectedCategory?.Id; d.DeviceCode = code; d.DeviceStatus = DeviceStatus;
                if (add) db.Devices.Add(d);
                db.SaveChanges(); tx.Commit();
                if (add)
                {
                    _devices.Add(d);
                    _filterCategory = null; OnPropertyChanged(nameof(FilterCategory));
                    SelectDevice(d); RefreshDevices();
                }
                else
                {
                    SelectedItem!.Name = name; SelectedItem.IdCategory = d.IdCategory; SelectedItem.DeviceCode = d.DeviceCode; SelectedItem.DeviceStatus = d.DeviceStatus;
                    _deviceCode = code; OnPropertyChanged(nameof(DeviceCode));
                    _displayName = name; OnPropertyChanged(nameof(DisplayName));
                    if (FilterCategory != null && FilterCategory.Id != d.IdCategory) { _filterCategory = null; OnPropertyChanged(nameof(FilterCategory)); }
                    RefreshDevices(); NotifyState();
                }
                MessageBox.Show("Đã lưu thông tin thiết bị.", "Thông báo");
            }
            catch (Exception ex) { Error(ex); }
        }
        private void DeleteDevice()
        {
            if (!Allowed || SelectedItem == null || !CanLeave()) return;
            int id = SelectedItem.Id;
            try
            {
                using var db = new QcManagmentContext();
                using var tx = db.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
                if (db.Results.Any(x => x.IdDevice == id) || db.CalResults.Any(x => x.IdDevice == id) ||
                    db.ReResults.Any(x => x.IdDevice == id) || db.ReCalResults.Any(x => x.IdDevice == id) ||
                    db.ControlInfoDetails.Any(x => x.IdDevice == id) || db.CalDetails.Any(x => x.IdDevice == id) ||
                    db.ExternalResults.Any(x => x.IdDevice == id) || db.InternalErrors.Any(x => x.DeviceId == id) ||
                    db.SigmaMetrics.Any(x => x.IdDevice == id))
                    throw new InvalidOperationException("Thiết bị đã có dữ liệu liên quan; hãy chuyển sang Ngừng sử dụng thay vì xóa.");
                var d = db.Devices.Include(x => x.DeviceTests).FirstOrDefault(x => x.Id == id);
                if (d == null) return;
                if (MessageBox.Show($"Xóa thiết bị '{d.Name}' và {d.DeviceTests.Count} liên kết xét nghiệm? Không thể hoàn tác.", "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                db.DeviceTests.RemoveRange(d.DeviceTests); db.Devices.Remove(d); db.SaveChanges(); tx.Commit();
                _devices.RemoveAll(x => x.Id == id); SelectDevice(null); RefreshDevices();
            }
            catch (Exception ex) { Error(ex); }
        }
        private bool MatchesAssignmentFilter(AssignmentRow row)
        {
            var q = SearchText?.Trim() ?? "";
            return InGroup(row.Test) && (string.IsNullOrEmpty(q) || row.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)
                && DeviceAssignmentPolicy.MatchesStatus(row.IsAssigned,AssignmentFilter);
        }
        private void RefreshAssignmentView()
        {
            var selected = _selectedAssignmentRow;
            _refreshingAssignments = true;
            try
            {
                foreach (var row in AssignmentRows) row.Refresh();
                AssignmentView.Refresh();
                _selectedAssignmentRow = selected != null && AssignmentView.Contains(selected) ? selected : null;
                OnPropertyChanged(nameof(SelectedAssignmentRow));
                OnPropertyChanged(nameof(AllVisibleAssigned));
            }
            finally { _refreshingAssignments = false; }
            SelectedDeviceTest = _selectedAssignmentRow?.Mapping;
        }
        private void SetAssignment(Test test, bool assigned)
        {
            if (!Allowed || _busy || SelectedItem == null || _refreshingAssignments) return;
            SetAssignmentCore(test, assigned);
            RefreshTests();
        }
        private void SetAssignmentCore(Test test, bool assigned)
        {
            var current = DeviceTestList.FirstOrDefault(x => x.IdTest == test.Id);
            if (assigned && current == null)
            {
                if (_removedMappings.TryGetValue(test.Id, out var previous))
                { DeviceTestList.Add(previous); _removedMappings.Remove(test.Id); }
                else
                {
                    var saved = SelectedItem!.DeviceTests.FirstOrDefault(x => x.IdTest == test.Id);
                    DeviceTestList.Add(new DeviceTest { Id = saved?.Id ?? 0, IdDevice = SelectedItem.Id, IdTest = test.Id, IdTestNavigation = test, WestgardRulesJson = saved?.WestgardRulesJson, MapString = saved?.MapString });
                }
            }
            else if (!assigned && current != null)
            { _removedMappings[test.Id] = current; DeviceTestList.Remove(current); }
        }
        private void UndoAssignments()
        {
            if (SelectedItem == null || !MappingDirty) return;
            foreach (var row in DeviceTestList.Where(x => !_original.ContainsKey(x.IdTest)).ToList())
                DeviceTestList.Remove(row);
            foreach (var test in _tests.Where(t => _original.ContainsKey(t.Id)))
                SetAssignmentCore(test, true);
            foreach (var link in DeviceTestList) link.MapString = _originalCodes.GetValueOrDefault(link.IdTest);
            _draftMethods=new(_originalMethods);
            _removedMappings.Clear();
            RefreshTests();
        }
        private void AddTests(IList items)
        {
            if (!Allowed || SelectedItem == null || items == null) return;
            foreach (var test in items.OfType<Test>().ToList())
                if (!DeviceTestList.Any(x => x.IdTest == test.Id))
                {
                    var old = SelectedItem.DeviceTests.FirstOrDefault(x => x.IdTest == test.Id);
                    DeviceTestList.Add(new DeviceTest { Id = old?.Id ?? 0, IdDevice = SelectedItem.Id, IdTest = test.Id, IdTestNavigation = test, WestgardRulesJson = old?.WestgardRulesJson, MapString = old?.MapString });
                }
            RefreshTests();
        }
        private void RemoveTests(IList items)
        {
            if (!Allowed || items == null) return;
            foreach (var row in items.OfType<DeviceTest>().ToList()) DeviceTestList.Remove(row);
            RefreshTests();
        }
        private void SaveAssignments()
        {
            if (!Allowed || SelectedItem == null) return;
            try
            {
                using var db = new QcManagmentContext();
                using var tx = db.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
                var id = SelectedItem.Id;
                var duplicate = DeviceTestList.Where(d => Code(d.MapString) != null)
                    .GroupBy(d => Code(d.MapString), StringComparer.Ordinal)
                    .FirstOrDefault(g => g.Count() > 1 && g.Any(CodeChanged));
                if (duplicate != null)
                    throw new InvalidOperationException($"MapString '{duplicate.Key}' trùng trên thiết bị này: " +
                        string.Join(", ", duplicate.Select(d => d.IdTestNavigation.Name)));
                var persisted = db.DeviceTests.Where(x => x.IdDevice == id).ToList();
                if (!persisted.Select(x => x.IdTest).OrderBy(x => x).SequenceEqual(_original.Keys.OrderBy(x => x)) || persisted.Any(x => !_original.TryGetValue(x.IdTest, out var old) || old != x.WestgardRulesJson || x.MapString != _originalCodes.GetValueOrDefault(x.IdTest)))
                    throw new InvalidOperationException("Danh mục đã thay đổi từ máy khác. Vui lòng tải lại.");
                var current = DeviceTestList.Select(x => x.IdTest).ToHashSet();
                var removed = persisted.Where(x => !current.Contains(x.IdTest)).ToList();
                var removedIds = removed.Select(x => x.IdTest).ToList();
                if (removedIds.Count > 0 && (db.ControlInfoDetails.Any(x => x.IdDevice == id && removedIds.Contains(x.IdTest) && x.Status == true) || db.CalDetails.Any(x => x.IdDevice == id && removedIds.Contains(x.IdTest) && x.Status)))
                    throw new InvalidOperationException("Không thể bỏ gán xét nghiệm còn Range QC/Calib đang hoạt động. Ngừng kích hoạt Range trước khi bỏ gán.");
                if (removed.Count > 0 && MessageBox.Show($"Bỏ gán {removed.Count} xét nghiệm? Kết quả lịch sử vẫn được giữ.", "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                db.DeviceTests.RemoveRange(removed);
                var drafts = DeviceTestList.ToDictionary(d => d.IdTest);
                foreach (var link in persisted.Where(x => current.Contains(x.IdTest)))
                {
                    var draft = drafts[link.IdTest];
                    if (CodeChanged(draft)) link.MapString = Code(draft.MapString);
                }
                foreach (var row in DeviceTestList.Where(x => !_original.ContainsKey(x.IdTest)))
                {
                    ValidateRule(row);
                    var entity = new DeviceTest { IdDevice = id, IdTest = row.IdTest, MapString = Code(row.MapString), WestgardRulesJson = row.WestgardRulesJson };
                    db.DeviceTests.Add(entity);
                }
                var methodChanges=DeviceTestList.Where(MethodChanged).Select(link=>new AnalyticalMethodRow
                {
                    TestId=link.IdTest,Test=link.IdTestNavigation?.Name??link.IdTest.ToString(),
                    Method=_draftMethods.GetValueOrDefault(link.IdTest)??"",
                    PreviousMethod=_originalMethods.GetValueOrDefault(link.IdTest)??""
                }).ToList();
                if(methodChanges.Count>0)LotVerificationBatchService.StageMethods(db,id,current,methodChanges);
                db.SaveChanges(); tx.Commit();
                var saved = db.DeviceTests.AsNoTracking().Where(x => x.IdDevice == id).Include(x => x.IdTestNavigation).ToList();
                SelectedItem.DeviceTests = saved;
                _original = saved.ToDictionary(x => x.IdTest, x => x.WestgardRulesJson);
                _originalCodes = saved.ToDictionary(x => x.IdTest, x => x.MapString);
                foreach (var row in DeviceTestList)
                {
                    row.Id = saved.First(x => x.IdTest == row.IdTest).Id;
                    row.MapString = _originalCodes[row.IdTest];
                }
                _removedMappings.Clear();
                LoadAnalyticalMethods(id);
                RefreshDevices(); RefreshTests();
                MessageBox.Show("Đã lưu danh mục xét nghiệm.", "Thông báo");
            }
            catch (Exception ex) { Error(ex); }
        }
        private static List<string> Parse(string? json)
        {
            try { return string.IsNullOrWhiteSpace(json) ? new List<string>() : JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>(); }
            catch { return new List<string>(); }
        }
        private static bool IsQualitative(DeviceTest row) => row.IdTestNavigation?.TestType == 1;
        private IEnumerable<string> ApplicableDefaults(DeviceTest row) => IsQualitative(row) ? new[] { "QUAL" } : _defaults;
        private static bool Matches(string value, string key) => string.Equals(value, key, StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith(key + " ", StringComparison.OrdinalIgnoreCase) ||
            (key == "QUAL" && (value == "QUALITATIVE" || value == "QUAL_FAIL"));
        public class WestgardRuleItem : BaseViewModel
        {
            public string Key { get; set; } = "";
            private bool _isChecked;
            public bool IsChecked { get => _isChecked; set => SetProperty(ref _isChecked, value); }
        }
        private void PopulateRules()
        {
            _populatingRules = true;
            try
            {
                foreach (var old in CurrentDeviceTestWestgardRuleItems) old.PropertyChanged -= RuleChanged;
                CurrentDeviceTestWestgardRuleItems.Clear();
                var row = SelectedDeviceTest;
                var parsed = Parse(row?.WestgardRulesJson);
                _useDefaultRules = row == null || row.WestgardRulesJson == null || (parsed.Count == 0 && _original.TryGetValue(row.IdTest, out var originalJson) && originalJson == row.WestgardRulesJson);
                _draftKeys = row == null ? new List<string>() : (_useDefaultRules ? ApplicableDefaults(row).ToList() : parsed);
                if (row != null)
                    foreach (var key in IsQualitative(row) ? new[] {"QUAL"} : SystemAdministration.BuiltInRules)
                    {
                        var item = new WestgardRuleItem { Key = key, IsChecked = _draftKeys.Any(x => Matches(x,key)) };
                        item.PropertyChanged += RuleChanged; CurrentDeviceTestWestgardRuleItems.Add(item);
                    }
            }
            finally { _populatingRules = false; }
            foreach (var n in new[] { nameof(UseDefaultRules), nameof(IsCustomRules), nameof(IsRuleSelected), nameof(RulesStatus), nameof(SelectedTestName) }) OnPropertyChanged(n);
            NotifyState();
        }
        private void RuleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (_populatingRules || UseDefaultRules || SelectedDeviceTest == null || e.PropertyName != nameof(WestgardRuleItem.IsChecked)) return;
            _draftKeys = CurrentDeviceTestWestgardRuleItems.Where(x => x.IsChecked).Select(x => x.Key).ToList();
            UpdateRuleDraft();
        }
        private void UpdateRuleDraft()
        {
            if (SelectedDeviceTest == null) return;
            SelectedDeviceTest.WestgardRulesJson = UseDefaultRules ? null : JsonSerializer.Serialize(_draftKeys);
            NotifyState();
        }
        private static void ValidateRule(DeviceTest row)
        {
            if (row.WestgardRulesJson != null && Parse(row.WestgardRulesJson).Count == 0)
                throw new InvalidOperationException("Chọn ít nhất một quy tắc hoặc chuyển về mặc định hệ thống.");
        }
        private void SaveRule()
        {
            var row = SelectedDeviceTest;
            if (!Allowed || row == null || row.Id == 0) return;
            try
            {
                if (UseDefaultRules) row.WestgardRulesJson = null;
                else
                {
                    var keys = CurrentDeviceTestWestgardRuleItems.Where(x => x.IsChecked).Select(x => x.Key).ToList();
                    if (keys.Count == 0) throw new InvalidOperationException("Chọn ít nhất một quy tắc hoặc chuyển về mặc định.");
                    // Preserve existing detailed rule variants unless the user actually edits the selection.
                    if (IsQualitative(row) && Parse(row.WestgardRulesJson).Any(k => !Matches(k, "QUAL")))
                        row.WestgardRulesJson = JsonSerializer.Serialize(keys);
                }
                ValidateRule(row);
                using var db = new QcManagmentContext();
                using var tx = db.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
                var entity = db.DeviceTests.Find(row.Id) ?? throw new InvalidOperationException("Liên kết không còn tồn tại.");
                if (!_original.TryGetValue(row.IdTest, out var old) || entity.WestgardRulesJson != old)
                    throw new InvalidOperationException("Quy tắc đã thay đổi từ máy khác. Vui lòng tải lại.");
                entity.WestgardRulesJson = row.WestgardRulesJson;
                db.SaveChanges(); tx.Commit();
                _original[row.IdTest] = row.WestgardRulesJson;
                var cached = SelectedItem?.DeviceTests.FirstOrDefault(x => x.Id == row.Id);
                if (cached != null) cached.WestgardRulesJson = row.WestgardRulesJson;
                NotifyState(); MessageBox.Show("Đã lưu quy tắc.", "Thông báo");
            }
            catch (Exception ex) { Error(ex); }
        }
        private void ApplyBulk(IList selected)
        {
            if (!Allowed || SelectedItem == null || SelectedDeviceTest == null) return;
            try
            {
                if (MappingDirty) throw new InvalidOperationException("Lưu danh mục xét nghiệm trước khi áp dụng hàng loạt.");
                var source = SelectedDeviceTest;
                string? json = null;
                if (!BulkReset && !UseDefaultRules)
                {
                    var keys = CurrentDeviceTestWestgardRuleItems.Where(x => x.IsChecked).Select(x => x.Key).ToList();
                    if (keys.Count == 0) throw new InvalidOperationException("Chọn ít nhất một quy tắc phù hợp hoặc sử dụng mặc định.");
                    json = JsonSerializer.Serialize(keys);
                }
                var ids = selected?.OfType<AssignmentRow>().Where(x => x.Mapping != null).Select(x => x.Mapping!.Id).ToHashSet() ?? new HashSet<int>();
                var targets = DeviceTestList.Where(x => BulkScope == "Các dòng được chọn" ? ids.Contains(x.Id) :
                    BulkScope == "Chưa cấu hình riêng" ? Parse(x.WestgardRulesJson).Count == 0 : !IsQualitative(x))
                    .Where(x => json == null || IsQualitative(x) == IsQualitative(source)).ToList();
                if (targets.Count == 0) throw new InvalidOperationException("Không có xét nghiệm phù hợp.");
                if (MessageBox.Show($"Áp dụng {(json == null ? "mặc định hệ thống" : "quy tắc riêng")} cho {targets.Count} xét nghiệm? Các cấu hình trước đó sẽ được thay thế.", "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                using var db = new QcManagmentContext();
                using var tx = db.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
                var targetIds = targets.Select(x => x.Id).ToList();
                var rows = db.DeviceTests.Where(x => x.IdDevice == SelectedItem.Id && targetIds.Contains(x.Id)).ToList();
                if (rows.Count != targets.Count || rows.Any(x => !_original.TryGetValue(x.IdTest, out var old) || old != x.WestgardRulesJson))
                    throw new InvalidOperationException("Danh mục hoặc quy tắc đã thay đổi từ máy khác. Vui lòng tải lại.");
                foreach (var row in rows) row.WestgardRulesJson = json;
                db.SaveChanges(); tx.Commit();
                foreach (var target in targets)
                {
                    target.WestgardRulesJson = json; _original[target.IdTest] = json;
                    var cached = SelectedItem.DeviceTests.FirstOrDefault(x => x.Id == target.Id);
                    if (cached != null) cached.WestgardRulesJson = json;
                }
                PopulateRules(); MessageBox.Show("Đã áp dụng quy tắc cho danh sách đã chọn.", "Thông báo");
            }
            catch (Exception ex) { Error(ex); }
        }
        private static void Error(Exception ex) => MessageBox.Show(ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
