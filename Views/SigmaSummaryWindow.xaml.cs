using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Reporting.WinForms;
using Microsoft.Win32;

namespace QC_Management.Views
{
    public partial class SigmaSummaryWindow : System.Windows.Controls.UserControl
    {
        private SigmaSummary? _summary;
        private int _request;

        public SigmaSummaryWindow()
        {
            InitializeComponent();
            int year = DateTime.Today.Year;
            Year.ItemsSource = Enumerable.Range(2000, year - 1999).Reverse().ToArray();
            Year.SelectedItem = year;
            Quarter.SelectedIndex = 0;
            Loaded += Reload;
            Unloaded += (_, _) => { _request++; };
        }

        private void Clear(string message)
        {
            Host.Visibility = Visibility.Collapsed;
            PrintButton.IsEnabled = PdfButton.IsEnabled = false;
            Info.Text = message;
        }

        private void PeriodChanged(object sender, RoutedEventArgs e)
        {
            if (IsLoaded) Reload(sender, e);
        }

        private async void Reload(object sender, RoutedEventArgs e)
        {
            if (Year.SelectedItem is not int year || Quarter.SelectedIndex < 0) return;
            int request = ++_request;
            var summary = new SigmaSummary(year, Quarter.SelectedIndex);
            var device = Device.SelectedValue as string ?? "";
            _summary = null;
            Device.ItemsSource = null;
            Clear("Đang đọc hồ sơ đã duyệt…");
            try
            {
                var ranks = await Task.Run(async () =>
                {
                    summary.Load();
                    using var db = new QcManagmentContext();
                    return await DeviceUsage.RanksAsync(db);
                });
                if (request != _request) return;
                var devices = new Dictionary<string, string> { [""] = "Tất cả thiết bị" };
                foreach (var pair in summary.Devices.OrderBy(p => int.TryParse(p.Key, out int id)
                    ? ranks.GetValueOrDefault(id, int.MaxValue) : int.MaxValue))
                    devices.Add(pair.Key, pair.Value);
                Device.ItemsSource = devices;
                Device.SelectedValue = devices.ContainsKey(device) ? device : "";
                _summary = summary;
                DeviceChanged(sender, e);
            }
            catch (Exception ex) { if (request == _request) Clear(SigmaReviews.Error(ex)); }
        }

        private void DeviceChanged(object sender, RoutedEventArgs e)
        {
            if (_summary == null || Device.SelectedValue is not string key) return;
            Clear("");
            try
            {
                var data = _summary.Build(key);
                if (data.Lines.Count == 0)
                {
                    Clear("Không có hồ sơ đã duyệt kết thúc trong kỳ này với thiết bị đang chọn.");
                    return;
                }
                Viewer.Reset();
                var report = Viewer.LocalReport;
                report.ReportEmbeddedResource = "QC_Management.Report.SigmaSummary.rdlc";
                report.DataSources.Add(new ReportDataSource("Distribution", data.Stats));
                report.DataSources.Add(new ReportDataSource("Results", data.Lines));
                report.DataSources.Add(new ReportDataSource("Actions", data.Actions));
                report.SetParameters(new[] {
                    new ReportParameter("Period", _summary.Label),
                    new ReportParameter("DeviceName", key == "" ? "Tất cả thiết bị" : _summary.Devices[key]),
                    new ReportParameter("Overview", data.Overview)
                });
                Info.Text = data.Overview;
                Host.Visibility = Visibility.Visible;
                Viewer.SetDisplayMode(DisplayMode.PrintLayout);
                Viewer.ZoomMode = ZoomMode.PageWidth;
                Viewer.RefreshReport();
                PrintButton.IsEnabled = PdfButton.IsEnabled = true;
            }
            catch (Exception ex) { Clear(SigmaReviews.Error(ex)); }
        }

        private void Print(object sender, RoutedEventArgs e) => Viewer.PrintDialog();

        private void Export(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog { Filter = "PDF|*.pdf",
                FileName = $"Sigma_{Year.SelectedItem}_{(Quarter.SelectedIndex == 0 ? "Nam" : "Q" + Quarter.SelectedIndex)}.pdf" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                var bytes = Viewer.LocalReport.Render("PDF", null, out _, out _, out _, out _, out _);
                File.WriteAllBytes(dialog.FileName, bytes);
            }
            catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "Xuất PDF"); }
        }
    }
}
