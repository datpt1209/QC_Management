using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;

namespace QC_Management.Views
{
    public partial class SigmaArchive : Window
    {
        private List<SigmaReview> _rows = new();

        public SigmaArchive()
        {
            InitializeComponent();
            Loaded += Reload;
        }

        private void Reload(object sender, RoutedEventArgs e)
        {
            try
            {
                _rows = SigmaReviews.List(History.IsChecked == true);
                Filter(sender, e);
            }
            catch (Exception ex)
            {
                Records.ItemsSource = null;
                _rows.Clear();
                CountLabel.Text = SigmaReviews.Error(ex);
            }
        }

        private void Filter(object sender, RoutedEventArgs e)
        {
            if (Records == null) return;
            string? stage = (Stage.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag as string;
            var rows = _rows.Where(r => (stage == null || r.State.ToString() == stage) &&
                $"{r.Code} {r.Device} {r.Period} {r.Author} {r.Scope}".Contains(Query.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
            Records.ItemsSource = rows;
            Records.SelectedItem = rows.FirstOrDefault();
            CountLabel.Text = $"{rows.Length} dòng · " + (History.IsChecked == true ?
                "Các dòng có nhãn Lịch sử chỉ được xem." : "Hiển thị lần cập nhật mới nhất của mỗi hồ sơ.");
        }

        private void Summary(object sender, RoutedEventArgs e) =>
            new SigmaSummaryWindow { Owner = this }.ShowDialog();

        private void Open(object sender, RoutedEventArgs e)
        {
            if (Records.SelectedItem is not SigmaReview selected) return;
            try
            {
                var (row, latest) = SigmaReviews.Read(selected.Id);
                var data = JsonSerializer.Deserialize<SigmaSnapshot>(row.Payload)
                    ?? throw new InvalidOperationException("Không đọc được dữ liệu hồ sơ.");
                var report = new SigmaReportWindow(data.Rows, row.Device, row.PeriodStart, row.PeriodEnd)
                    { Owner = this };
                report.Restore(row, latest, data);
                report.ShowDialog();
                Reload(sender, e);
            }
            catch (Exception ex) { MessageBox.Show(this, SigmaReviews.Error(ex), "Hồ sơ Sigma"); }
        }
    }
}
