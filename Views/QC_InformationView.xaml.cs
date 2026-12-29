using QC_Management.Models;
using QC_Management.ViewModels;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

namespace QC_Management.Views
{
    public partial class QC_InformationView : UserControl
    {
        public QC_InformationView()
        {
            InitializeComponent();
        }

        private void OpenLotVerification(object sender, RoutedEventArgs e)
        {
            if (DataContext is not QC_InformationViewModel vm || vm.SelectedDetail is not { } detail ||
                detail.IdTestNavigation?.TestType != 2 || detail.IdDevice == null)
            {
                MessageBox.Show("Chọn range định lượng của LOT, thiết bị, xét nghiệm và level cần xác nhận trước.");
                return;
            }
            var dialog = new LotVerificationWindow(detail.Id);
            var owner = Window.GetWindow(this);
            if (owner != null) dialog.Owner = owner;
            dialog.ShowDialog();
            if (!dialog.AppliedRange) return;
            // Refresh the tracked range so the old values cannot stay in the editor after applying.
            DataProvider.Ins.DB.Entry(detail).Reload();
            vm.DetailList = new ObservableCollection<ControlInfoDetail>(vm.DetailList);
            vm.SelectedDetail = detail;
            QC_Management.Services.ResultChangeNotifier.Notify();
        }
    }
}
