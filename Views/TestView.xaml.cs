using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using QC_Management.ViewModels;
using System;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace QC_Management.Views
{
    public partial class TestView : UserControl
    {
        public TestView() => InitializeComponent();

        private void ManageTea(object sender, RoutedEventArgs e)
        {
            if (DataContext is not TestViewModel vm || !vm.CanBrowse || vm.SelectedItem?.TestType != 2)
            {
                MessageBox.Show("Chọn một xét nghiệm định lượng đã lưu.", "Nguồn TEa");
                return;
            }
            try
            {
                var test = vm.SelectedItem;
                using var db = new QcManagmentContext();
                var record = db.TeaCatalogs.SingleOrDefault(x => x.TestId == test.Id);
                var dialog = new TeaCatalogWindow(test, record?.Read() ?? new System.Collections.Generic.List<TeaOption>())
                    { Owner = Window.GetWindow(this) };
                if (dialog.ShowDialog() != true) return;
                var chosen = dialog.Options.SingleOrDefault(o => o.IsDefault);
                var current = db.Tests.Single(t => t.Id == test.Id);
                if (record == null) record = db.TeaCatalogs.Add(new TestTeaCatalog { TestId = test.Id }).Entity;
                record.Sources = JsonSerializer.Serialize(dialog.Options);
                if (chosen != null) current.TEaPercent = chosen.Percent;
                db.SaveChanges();
                DataProvider.Ins.DB.Entry(test).Reload();
                vm.RefreshTea(test.Id);
            }
            catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number == 208)
            { MessageBox.Show("Cần chạy Database/TestTeaCatalog.sql trên cơ sở dữ liệu QC trước khi quản lý nguồn TEa."); }
            catch (Exception ex) { MessageBox.Show(ex.GetBaseException().Message, "Nguồn TEa"); }
        }
    }
}
