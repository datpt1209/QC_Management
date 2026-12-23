using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using QC_Management.ViewModels;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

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
                var options = new ObservableCollection<TeaOption>(record?.Read() ?? new System.Collections.Generic.List<TeaOption>());
                var win = new Window { Owner = Window.GetWindow(this), Title = $"Nguồn TEa · {test.Name}",
                    Width = 680, Height = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                var panel = new DockPanel { Margin = new Thickness(16) };
                win.Content = panel;
                var help = new TextBlock { Text = "Thêm nguồn ở dòng trống cuối bảng. Nhấn Delete để bỏ dòng. Chọn tối đa một mặc định để cập nhật TEa (%) của xét nghiệm. Cấu hình riêng trên máy vẫn được ưu tiên.",
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,12) };
                DockPanel.SetDock(help, Dock.Top);
                panel.Children.Add(help);
                var save = new Button { Content = "Lưu nguồn TEa", HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0,12,0,0), Padding = new Thickness(14,4,14,4) };
                DockPanel.SetDock(save, Dock.Bottom);
                panel.Children.Add(save);
                var grid = new DataGrid { ItemsSource = options, AutoGenerateColumns = false, CanUserAddRows = true,
                    CanUserDeleteRows = true, RowHeight = 34, ColumnHeaderHeight = 34 };
                grid.Columns.Add(new DataGridTextColumn { Header = "Nguồn / phiên bản", Width = new DataGridLength(1, DataGridLengthUnitType.Star), Binding = new Binding("Reference") });
                grid.Columns.Add(new DataGridTextColumn { Header = "TEa (%)", Width = 120, Binding = new Binding("PercentText") { ValidatesOnExceptions = true } });
                grid.Columns.Add(new DataGridCheckBoxColumn { Header = "Mặc định", Width = 105, Binding = new Binding("IsDefault") });
                panel.Children.Add(grid);
                save.Click += (_, _) =>
                {
                    if (!grid.CommitEdit(DataGridEditingUnit.Cell,true) || !grid.CommitEdit(DataGridEditingUnit.Row,true)) return;
                    if (options.Any(o => string.IsNullOrWhiteSpace(o.Reference) || o.Reference.Trim().Length > 120 || !double.IsFinite(o.Percent) || o.Percent <= 0)
                        || options.Select(o => o.Reference.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Count
                        || options.Count(o => o.IsDefault) > 1)
                    {
                        MessageBox.Show(win, "Nguồn phải khác nhau, tối đa 120 ký tự. TEa phải lớn hơn 0. Chỉ chọn tối đa một mặc định.");
                        return;
                    }
                    try
                    {
                        foreach (var o in options) o.Reference = o.Reference.Trim();
                        var chosen = options.SingleOrDefault(o => o.IsDefault);
                        var current = db.Tests.Single(t => t.Id == test.Id);
                        if (record == null) record = db.TeaCatalogs.Add(new TestTeaCatalog { TestId = test.Id }).Entity;
                        record.Sources = JsonSerializer.Serialize(options);
                        if (chosen != null) current.TEaPercent = chosen.Percent;
                        db.SaveChanges();
                        DataProvider.Ins.DB.Entry(test).Reload();
                        vm.SelectedItem = test;
                        vm.Catalog?.Refresh();
                        win.DialogResult = true;
                    }
                    catch (Exception ex) { MessageBox.Show(win, "Mở lại danh mục để kiểm tra. " + ex.GetBaseException().Message); win.Close(); }
                };
                win.ShowDialog();
            }
            catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number == 208)
            { MessageBox.Show("Cần chạy Database/TestTeaCatalog.sql trên cơ sở dữ liệu QC trước khi quản lý nguồn TEa."); }
            catch (Exception ex) { MessageBox.Show(ex.GetBaseException().Message, "Nguồn TEa"); }
        }
    }
}
