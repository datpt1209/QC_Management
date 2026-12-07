using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QC_Management.ViewModels;

namespace QC_Management.Views
{
    public static class ExternalDashboardReportWindow
    {
        public static void Open(ExternalDashboardViewModel vm, string mode, FrameworkElement chart, string legend)
        {
            var doc = new FlowDocument { FontFamily = new FontFamily("Segoe UI"), FontSize = 11,
                PageWidth = 1122, PageHeight = 794, PagePadding = new Thickness(36), ColumnWidth = 1050 };
            void Add(string value, double size = 11, bool bold = false)
            {
                doc.Blocks.Add(new Paragraph(new Run(value)) { FontSize = size,
                    FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Margin = new Thickness(0, 3, 0, 5) });
            }
            Add("KHOA XÉT NGHIỆM", 12, true);
            Add("BÁO CÁO TỔNG QUAN NGOẠI KIỂM", 21, true);
            Add(vm.LoadedScope);
            Add($"Thời điểm lập: {DateTime.Now:dd/MM/yyyy HH:mm}");
            Add($"Tổng kết quả: {vm.Total} | Tỷ lệ đạt: {vm.PassRate} | Xem xét: {vm.ReviewCount} | Không đạt: {vm.FailCount} | Cảnh báo: {vm.WarningCount} | Chưa/khác: {vm.OtherCount}", 12, true);
            Add(mode == "Heatmap" ? mode : $"{mode} – {vm.SelectedTest?.Name}", 15, true);
            Add(legend);
            chart.UpdateLayout();
            double width = chart.ActualWidth, height = chart.ActualHeight;
            if (width > 0 && height > 0)
            {
                // Tile the full visual, including heatmap cells outside the scroll viewport.
                const double tileW = 1020, tileH = 430;
                for (double y = 0; y < height; y += tileH)
                for (double x = 0; x < width; x += tileW)
                {
                    double w = Math.Min(tileW, width - x), h = Math.Min(tileH, height - y);
                    var visual = new DrawingVisual();
                    using (var dc = visual.RenderOpen())
                    {
                        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                        var brush = new VisualBrush(chart) { ViewboxUnits = BrushMappingMode.Absolute,
                            Viewbox = new Rect(x, y, w, h), Stretch = Stretch.Fill };
                        dc.DrawRectangle(brush, null, new Rect(0, 0, w, h));
                    }
                    var bitmap = new RenderTargetBitmap((int)Math.Ceiling(w * 2), (int)Math.Ceiling(h * 2), 192, 192, PixelFormats.Pbgra32);
                    bitmap.Render(visual); bitmap.Freeze();
                    if (width > tileW || height > tileH) Add($"Phần biểu đồ: hàng {(int)(y / tileH) + 1}, cột {(int)(x / tileW) + 1}");
                    doc.Blocks.Add(new BlockUIContainer(new Image { Source = bitmap, Width = w, Height = h, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left }));
                }
            }
            else Add("Không có biểu đồ hiển thị.");
            Add("CHI TIẾT KẾT QUẢ", 15, true);
            var rows = mode == "Heatmap" ? vm.AllRows : vm.Rows;
            var table = new Table { CellSpacing = 0 };
            foreach (double w in new double[] { 120, 95, 85, 70, 70, 100, 220, 260 })
                table.Columns.Add(new TableColumn { Width = new GridLength(w) });
            var group = new TableRowGroup(); table.RowGroups.Add(group);
            void Row(string[] values, bool header = false)
            {
                var row = new TableRow(); group.Rows.Add(row);
                foreach (var value in values)
                    row.Cells.Add(new TableCell(new Paragraph(new Run(value ?? "")) { Margin = new Thickness(0) })
                    { Padding = new Thickness(4), BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(.5),
                        Background = header ? Brushes.AliceBlue : Brushes.White,
                        FontWeight = header ? FontWeights.Bold : FontWeights.Normal });
            }
            Row(new[] { "Xét nghiệm", "Đợt", "Kết quả", "Z-score", "Bias (%)", "Đánh giá", "Cảnh báo", "Xử lý / phiếu" }, true);
            foreach (var r in rows)
                Row(new[] { r.Result.IdTestNavigation?.Name ?? "", r.Round, r.Value, r.ZScore?.ToString("0.###") ?? "",
                    r.BiasPercent?.ToString("0.##") ?? "", r.Evaluation, r.Warning,
                    string.Join("\n", new[] { r.Processing == "Không cần xử lý" ? "" : r.Processing, r.Details }.Where(v => !string.IsNullOrWhiteSpace(v))) });
            doc.Blocks.Add(table);
            Add("Thống kê trên toàn bộ bộ lọc; bảng chi tiết theo xét nghiệm đang chọn hoặc toàn bộ khi xem Heatmap. Cảnh báo có thể trùng với các nhóm đánh giá.");
            Add("Người lập: ____________________       Quản lý xem xét: ____________________");
            var viewer = new FlowDocumentScrollViewer { Document = doc, IsToolBarVisible = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var panel = new DockPanel();
            var print = new Button { Content = "In / Lưu PDF qua máy in", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(8) };
            DockPanel.SetDock(print, Dock.Top); panel.Children.Add(print); panel.Children.Add(viewer);
            var window = new Window { Title = "Báo cáo tổng quan ngoại kiểm", Width = 1150, Height = 780, Content = panel,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            if (Application.Current.MainWindow?.IsVisible == true) window.Owner = Application.Current.MainWindow;
            print.Click += (_, _) =>
            {
                try
                {
                    var dialog = new PrintDialog();
                    if (dialog.ShowDialog() != true) return;
                    var paginator = ((IDocumentPaginatorSource)doc).DocumentPaginator;
                    var old = paginator.PageSize;
                    try
                    {
                        paginator.PageSize = new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
                        dialog.PrintDocument(paginator, "Bao cao tong quan EQA");
                    }
                    finally { paginator.PageSize = old; }
                }
                catch (Exception ex) { MessageBox.Show("Không thể in báo cáo: " + ex.Message); }
            };
            window.ShowDialog();
        }
    }
}
