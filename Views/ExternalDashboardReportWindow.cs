using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Forms.Integration;
using Microsoft.Reporting.WinForms;
using QC_Management.ViewModels;

namespace QC_Management.Views
{
    public static class ExternalDashboardReportWindow
    {
        public static void Open(ExternalDashboardViewModel vm, string mode, FrameworkElement chart, string legend)
        {
            chart.UpdateLayout();
            double w = chart.ActualWidth, h = chart.ActualHeight;
            if (w <= 0 || h <= 0) throw new InvalidOperationException("Biểu đồ chưa sẵn sàng.");
            double scale = Math.Min(2200 / w, 1600 / h);
            int pw = Math.Max(1, (int)Math.Ceiling(w * scale));
            int ph = Math.Max(1, (int)Math.Ceiling(h * scale));
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, pw, ph));
                dc.DrawRectangle(new VisualBrush(chart) { Stretch = Stretch.Fill }, null, new Rect(0, 0, pw, ph));
            }
            var bitmap = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            var image = stream.ToArray();
            var rows = (mode == "Heatmap" ? vm.AllRows : vm.Rows).ToList();
            if (rows.Count == 0) throw new InvalidOperationException("Không có kết quả để lập báo cáo.");
            var states = rows.ToDictionary(r => r.Result.Id, r => string.Join("\n",
                new[] { "Đợt: " + r.Round, r.BiasPercent.HasValue ? $"Bias: {r.BiasPercent:0.##}%" : "",
                    r.Warning, r.Processing == "Không cần xử lý" ? "" : r.Processing }.Where(v => !string.IsNullOrWhiteSpace(v))));
            var table = ExternalResultReportWindow.CreateReportTable(rows.Select(r => r.Result), "", rows[0].Result.IdDeviceNavigation?.Name ?? "", "", states);
            foreach (var name in new[] { "Summary", "ChartTitle", "Legend", "Scope" }) table.Columns.Add(name, typeof(string));
            table.Columns.Add("ChartImage", typeof(byte[]));
            foreach (System.Data.DataRow row in table.Rows)
            {
                row["Summary"] = $"Tổng: {vm.Total} | Đạt: {vm.PassRate} | Xem xét: {vm.ReviewCount} | Không đạt: {vm.FailCount} | Cảnh báo: {vm.WarningCount} | Khác: {vm.OtherCount}";
                row["ChartTitle"] = mode == "Heatmap" ? mode : $"{mode} – {vm.SelectedTest?.Name}";
                row["Legend"] = legend;
                row["Scope"] = vm.LoadedScope;
            }
            table.Rows[0]["ChartImage"] = image;
            var viewer = new ReportViewer { ProcessingMode = ProcessingMode.Local, Dock = System.Windows.Forms.DockStyle.Fill };
            viewer.LocalReport.ReportEmbeddedResource = "QC_Management.Report.ExternalDashboardReport.rdlc";
            viewer.LocalReport.DataSources.Add(new ReportDataSource("DataSet1", table));
            var window = new Window { Title = "Báo cáo tổng quan ngoại kiểm", WindowState = WindowState.Maximized,
                Content = new WindowsFormsHost { Child = viewer } };
            if (Application.Current.MainWindow?.IsVisible == true) window.Owner = Application.Current.MainWindow;
            window.Closed += (_, _) => viewer.Dispose();
            viewer.SetDisplayMode(DisplayMode.PrintLayout);
            viewer.ZoomMode = ZoomMode.FullPage;
            viewer.RefreshReport();
            window.ShowDialog();
        }
    }
}
