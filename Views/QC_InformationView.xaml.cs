using QC_Management.Models;
using QC_Management.ViewModels;
using System.Collections.ObjectModel;
using System;
using System.Linq;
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

        private void OpenDxHImport(object sender,RoutedEventArgs e)
        {
            if(DataContext is not QC_InformationViewModel vm)return;
            try
            {
                if(!QC_Management.LotVerificationService.IsManager())
                {MessageBox.Show("Chỉ Quản lý/Admin được nhập hàng loạt LOT QC.");return;}
                var dialog=new DxHControlImportWindow(vm.SelectedDetail?.IdDevice??vm.SelectedDevice?.Id,vm.SelectedType?.Id);
                var owner=Window.GetWindow(this);if(owner!=null)dialog.Owner=owner;
                if(dialog.ShowDialog()!=true||!dialog.ImportedTypeId.HasValue)return;
                try{vm.RefreshImportedLots(dialog.ImportedTypeId.Value,dialog.ImportedLotIds);}
                catch(Exception ex){MessageBox.Show("Đã nhập LOT QC. Làm mới màn hình để xem danh sách: "+ex.Message); }
            }
            catch(Exception ex)
            {MessageBox.Show(QC_Management.LotVerificationBatchService.Error(ex),"Nhập LOT QC DxH");}
        }

        private void OpenLotBatch(object sender, RoutedEventArgs e)
        {
            if (DataContext is not QC_InformationViewModel vm) return;
            var selected = vm.SelectedDetail;
            int? device = selected?.IdDevice ?? vm.SelectedDevice?.Id;
            int? initialRange = selected?.IdTestNavigation?.TestType == 2 ? selected?.Id : null;
            var dialog = new LotVerificationBatchWindow(device, initialRange);
            var owner = Window.GetWindow(this);
            if (owner != null) dialog.Owner = owner;
            dialog.ShowDialog();
            if (dialog.AppliedRangeIds.Count == 0) return;
            try
            {
                // Reload all matching tracked ranges, including ranges selected from other LOTs.
                foreach (var entry in DataProvider.Ins.DB.ChangeTracker.Entries<ControlInfoDetail>()
                    .Where(x => dialog.AppliedRangeIds.Contains(x.Entity.Id)).ToArray())
                    entry.Reload();
                vm.DetailList = new ObservableCollection<ControlInfoDetail>(vm.DetailList);
                if (selected != null && vm.DetailList.Contains(selected)) vm.SelectedDetail = selected;
                QC_Management.Services.ResultChangeNotifier.Notify();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Range đã được áp dụng. Làm mới màn hình QC để tải giá trị mới: " + ex.Message);
            }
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
