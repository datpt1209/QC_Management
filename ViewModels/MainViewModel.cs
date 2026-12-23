using QC_Management.Models;
using QC_Management.Views;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace QC_Management.ViewModels
{
    public class MainViewModel : BaseViewModel
    {
        public bool IsLoaded { get; set; } = false;
        public ICommand LoadedWindowCommand { get; set; }
        private User _currentUser;

        private BaseViewModel _currentView;
        private bool _restoringNavigation;

        private Visibility _visibility1;
        public Visibility Visibility1 { get => _visibility1; set { _visibility1 = value; OnPropertyChanged(); } }

        private Visibility _visibility2;
        public Visibility Visibility2 { get => _visibility2; set { _visibility2 = value; OnPropertyChanged(); } }

        public ICommand OpenSystemSettingsCommand { get; set; }
        public Visibility AdvancedSettingsVisibility => QC_Management.Services.SystemAdministration.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
        public ICommand LoadSystemViewCommand { get; set; }
        public Visibility SystemBackVisibility => CurrentView is TestViewModel or DeviceViewModel or UnitTableViewModel or UserViewModel or UserRoleViewModel
            ? Visibility.Visible : Visibility.Collapsed;
        private bool CanAccessCatalog => UserManager.Instance.CurrentUser?.Role != null && UserManager.Instance.CurrentUser.Role != 2;
        private bool CanAccessAccounts => CanAccessCatalog && UserManager.Instance.CurrentUser.Role != 1;

        public ICommand LoadQualityDashboardCommand { get; }
        public ICommand LoadHomePageCommand { get; set; }
        public ICommand LoadResultViewCommand { get; set; }
        public ICommand LoadViewResultViewCommand { get; set; }
        public ICommand LoadCategoryViewCommand { get; set; }
        public ICommand LoadQC_InformationViewCommand { get; set; }
        public ICommand LoadQC_DetailViewCommand { get; set; }
        public ICommand LoadUserViewCommand { get; set; }
        public ICommand LoadUserRoleViewCommand { get; set; }
        public ICommand LoadUnitViewCommand { get; set; }
        public ICommand LoadTestViewCommand { get; set; }
        public ICommand LoadDeviceViewCommand { get; set; }
        public ICommand LoadCALViewCommand { get; set; }
        public ICommand LoadExternalReviewCommand { get; set; }
        public ICommand LoadExternalQualityManagementCommand { get; set; }

        // New command to open Incident / CorrectiveAction management
        public ICommand LoadIncidentManagementViewCommand { get; set; }

        // New: command to open ExternalProgram (Ngoại kiểm - chương trình)
        public ICommand LoadExternalProgramViewCommand { get; set; }    

        public ICommand LoadExternalResultViewCommand { get; set; }

        // Add near other public ICommand declarations
        public ICommand LoadExternalResultChartCommand { get; set; }

        // New command to open Six Sigma view
        public ICommand LoadSixSigmaViewCommand { get; set; }

        // Keep the LOT view attached while navigating so WPF preserves both list scroll offsets.
        public QC_InformationViewModel? LotEditor { get; private set; }
        private User? _lotOwner;
        public BaseViewModel? OtherView => CurrentView is QC_InformationViewModel ? null : CurrentView;
        public Visibility LotVisibility => CurrentView is QC_InformationViewModel
            ? Visibility.Visible : Visibility.Collapsed;

        public BaseViewModel CurrentView
        {
            get { return _currentView; }
            set
            {
                _currentView = value;
                if (value is QC_InformationViewModel editor && !ReferenceEquals(editor, LotEditor))
                {
                    LotEditor = editor;
                    _lotOwner = UserManager.Instance.CurrentUser;
                    OnPropertyChanged(nameof(LotEditor));
                }
                OnPropertyChanged(nameof(OtherView));
                OnPropertyChanged(nameof(LotVisibility));
                OnPropertyChanged(nameof(CurrentView));
                OnPropertyChanged(nameof(SystemBackVisibility));
            }
        }

        public User CurrentUser
        {
            get { return _currentUser; }
            set
            {
                _currentUser = value;
                OnPropertyChanged(nameof(CurrentUser));
            }
        }

        public MainViewModel()
        {
            LoadedWindowCommand = new RelayCommand<Window>((p) => true, (p) => LoadWindow(p));
            CurrentUser = UserManager.Instance.CurrentUser;
            CurrentView = new QualityDashboardViewModel();
            LoadQualityDashboardCommand = new RelayCommand<object>(_ => true, _ => LoadView(new QualityDashboardViewModel()));

            OpenSystemSettingsCommand = new RelayCommand<object>(_ => QC_Management.Services.SystemAdministration.IsAdmin, _ => { if (!QC_Management.Services.SystemAdministration.IsAdmin) return; var dialog = new SystemSettingsWindow(); dialog.Owner = System.Windows.Application.Current.MainWindow; dialog.ShowDialog(); });
            LoadSystemViewCommand = new RelayCommand<object>(_ => CanAccessCatalog, _ => { if (CanAccessCatalog) LoadView(new SystemOverviewViewModel(this)); });
            LoadHomePageCommand = new RelayCommand<object>((p) => true, (p) => LoadView(new HomeViewModel_V2()));
            LoadResultViewCommand = new RelayCommand<object>((p) => true, (p) => LoadView(new ResultViewModel()));
            LoadViewResultViewCommand = new RelayCommand<object>((p) => true, (p) => LoadView(new ViewResultViewModel()));
            LoadUserViewCommand = new RelayCommand<object>(_ => CanAccessAccounts, _ => { if (CanAccessAccounts) LoadView(new UserViewModel()); });
            LoadUserRoleViewCommand = new RelayCommand<object>(_ => CanAccessAccounts, _ => { if (CanAccessAccounts) LoadView(new UserRoleViewModel()); });
            LoadCategoryViewCommand = new RelayCommand<object>((p) => true, (p) => LoadView(new CategoryViewModel()));
            LoadUnitViewCommand = new RelayCommand<object>(_ => CanAccessCatalog, _ => { if (CanAccessCatalog) LoadView(new UnitTableViewModel()); });
            LoadQC_InformationViewCommand = new RelayCommand<object>(_ => true, _ =>
                LoadView(LotEditor != null && ReferenceEquals(_lotOwner, UserManager.Instance.CurrentUser)
                    ? LotEditor : new QC_InformationViewModel()));
           // LoadQC_DetailViewCommand = new RelayCommand<object>((p) => true, (p) => LoadView(new QC_DetailViewModel()));
            LoadTestViewCommand = new RelayCommand<object>(_ => CanAccessCatalog, _ => { if (CanAccessCatalog) LoadView(new TestViewModel()); });
            LoadDeviceViewCommand = new RelayCommand<object>(_ => CanAccessCatalog, _ => { if (CanAccessCatalog) LoadView(new DeviceViewModel()); });
            LoadCALViewCommand = new RelayCommand<object>((p) => true, (p) => LoadView(new CAL_InforViewModel()));
            // Initialize new incident management command
            LoadIncidentManagementViewCommand = new RelayCommand<object>((p) => true, (p) => LoadView(new IncidentManagementViewModel()));

            // Initialize ExternalProgram command to open the ExternalProgramViewModel
            LoadExternalProgramViewCommand = new RelayCommand<object>((p) => true, (p) => LoadView(new ExternalProgramViewModel()));
            LoadExternalResultViewCommand = new RelayCommand<object>((p) => true, (p) => LoadView(new ExternalResultViewModel()));
            LoadExternalResultChartCommand = new RelayCommand<object>(p => true, p => LoadView(new ExternalDashboardViewModel()));
            LoadExternalReviewCommand = new RelayCommand<object>((p) => true, (p) => LoadView(new ExternalResultReviewViewModel()));
            LoadExternalQualityManagementCommand = new RelayCommand<object>((p) => true, (p) => LoadView(new ExternalQualityManagementViewModel()));
            LoadSixSigmaViewCommand = new RelayCommand<object>(
    parameter => true,
    parameter => LoadView(new SixSigmaViewModel()));
        }

        private void LoadWindow(Window window)
        {
            OnPropertyChanged(nameof(AdvancedSettingsVisibility));
            if (UserManager.Instance.CurrentUser.Role == 1)
            {
                Visibility1 = Visibility.Visible;
                Visibility2 = Visibility.Collapsed;
            }
            else if (UserManager.Instance.CurrentUser.Role == 2)
            {
                Visibility1 = Visibility.Collapsed;
                Visibility2 = Visibility.Collapsed;
            }
            else
            {
                Visibility1 = Visibility.Visible;
                Visibility2 = Visibility.Visible;
            }
        }

        private void LoadView(BaseViewModel viewModel)
        {
            if (_restoringNavigation) return;
            if (CurrentView is DeviceViewModel device && !device.CanLeave())
            {
                var lv = System.Windows.Application.Current.MainWindow?.FindName("LV") as System.Windows.Controls.ListView;
                if (lv != null)
                {
                    _restoringNavigation = true;
                    try { lv.SelectedItem = lv.Items.OfType<System.Windows.Controls.ListViewItem>().FirstOrDefault(i => Equals(i.Tag, "Hệ thống")); }
                    finally { _restoringNavigation = false; }
                }
                return;
            }
            CurrentView = viewModel;
        }
    }
}
