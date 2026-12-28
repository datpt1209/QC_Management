using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using QC_Management.ViewModels;
using QC_Management.Services;

namespace QC_Management.Views
{
    public partial class ExternalDashboardView : UserControl
    {
        private ExternalDashboardViewModel? _vm;
        public ExternalDashboardView()
        {
            InitializeComponent();
            Loaded += (_, _) => Attach();
            Unloaded += (_, _) => Detach();
            DataContextChanged += (_, _) => { if (IsLoaded) Attach(); };
        }
        private void Attach()
        {
            Detach();
            _vm = DataContext as ExternalDashboardViewModel;
            if (_vm != null) _vm.PropertyChanged += Changed;
            Draw();
        }
        private void Detach()
        {
            if (_vm != null) _vm.PropertyChanged -= Changed;
            _vm = null;
        }
        private void Changed(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ExternalDashboardViewModel.Points) || e.PropertyName == nameof(ExternalDashboardViewModel.BiasPoints) || e.PropertyName == nameof(ExternalDashboardViewModel.AllRows) || e.PropertyName == nameof(ExternalDashboardViewModel.SelectedRow)) Draw();
        }
        private void Mode_Checked(object sender, RoutedEventArgs e) => Draw();
        private void Plot_SizeChanged(object sender, SizeChangedEventArgs e) => Draw();
        private static Brush Color(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
        private void Label(string text, double x, double y, double width, double size = 11)
        {
            var label = new TextBlock { Text = text, FontSize = size, Width = width, TextAlignment = TextAlignment.Center, Foreground = Color("#64748B"), TextTrimming = TextTrimming.CharacterEllipsis };
            Canvas.SetLeft(label, x); Canvas.SetTop(label, y); Plot.Children.Add(label);
        }
        private void Draw()
        {
            if (Plot == null || HeatGrid == null || HeatScroll == null || PlotTitle == null || PlotLegend == null) return;
            bool heat = HeatMode?.IsChecked == true;
            bool bias = BiasMode?.IsChecked == true;
            Plot.Visibility = heat ? Visibility.Collapsed : Visibility.Visible;
            HeatScroll.Visibility = heat ? Visibility.Visible : Visibility.Collapsed;
            PlotTitle.Text = heat ? "Bản đồ chất lượng ngoại kiểm" : (_vm?.SelectedTest?.Name ?? "Xét nghiệm");
            PlotLegend.Text = heat ? "Xanh: đạt · cam: xem xét · đỏ: không đạt · xám: thiếu/chưa đánh giá · !: cảnh báo · n: số kết quả"
                : bias ? "Bias (%) có dấu · đường 0: giá trị ấn định · màu điểm theo đánh giá EQA, không phải giới hạn Bias"
                : "Z-score theo đợt · xanh: đạt · cam: xem xét · đỏ: không đạt · vòng cam: cảnh báo";
            if (heat) { DrawHeatmap(); return; }
            Plot.Children.Clear();
            double w = Plot.ActualWidth, h = Plot.ActualHeight;
            if (w < 100 || h < 70) return;
            var points = bias ? _vm?.BiasPoints : _vm?.Points;
            double? Metric(ExternalDashboardRow p) => bias ? p.BiasPercent : p.ZScore;
            if (points == null || points.Count == 0 || !points.Any(p => Metric(p).HasValue)) { Label(bias ? "Không có Bias% hợp lệ." : "Không có Z-score để vẽ biểu đồ.", 0, h / 2 - 10, w, 13); return; }
            double left = 40, right = w - 18, top = 12, bottom = h - 32;
            double max = bias ? Math.Max(1, points.Where(p => Metric(p).HasValue).Max(p => Math.Abs(Metric(p)!.Value)) * 1.08) : 4;
            double Y(double z) => top + (1 - z / max) * (bottom - top) / 2;
            // Only project the plotted points. Keep raw values for tooltips and evaluation.
            double PointY(double z) => Y(!bias && Math.Abs(z) > 3 ? Math.Sign(z) * 4 : z);
            // Reserve twelve positions for Z-scores without dropping extra rounds.
            int slots = bias ? points.Count : Math.Max(12, points.Count);
            double X(int i) => slots == 1 ? (left + right) / 2 : left + 8 + i * (right - left - 16) / (slots - 1);
            void Band(double lo, double hi, string color)
            {
                var r = new Rectangle { Width = right - left, Height = Y(lo) - Y(hi), Fill = Color(color) };
                Canvas.SetLeft(r, left); Canvas.SetTop(r, Y(hi)); Plot.Children.Add(r);
            }
            if (!bias) { Band(-max, max, "#FDECEC"); Band(-3, 3, "#FFF3D8"); Band(-2, 2, "#EAF7EE"); }
            if (!bias)
            {
                Label("> +3", 0, Y(4) - 8, left - 4);
                Label("< -3", 0, Y(-4) - 8, left - 4);
            }
            foreach (double z in bias ? new[] { -max, -max / 2, 0, max / 2, max } : new double[] { -3, -2, -1, 0, 1, 2, 3 })
            {
                var line = new Line { X1 = left, X2 = right, Y1 = Y(z), Y2 = Y(z), Stroke = Color(!bias && Math.Abs(z) == 3 ? "#DC2626" : !bias && Math.Abs(z) == 2 ? "#D97706" : "#94A3B8"), StrokeThickness = z == 0 ? 1.4 : 1 };
                if (z != 0) line.StrokeDashArray = new DoubleCollection { 4, 3 };
                Plot.Children.Add(line); Label(z.ToString("+0.##;-0.##;0"), 0, Y(z) - 8, left - 4);
            }
            for (int i = 1; i < points.Count; i++)
            {
                if (Metric(points[i - 1]) is double prev && Metric(points[i]) is double next)
                    Plot.Children.Add(new Line { X1 = X(i - 1), Y1 = PointY(prev), X2 = X(i), Y2 = PointY(next), Stroke = Color("#2563EB"), StrokeThickness = 2 });
            }
            int step = Math.Max(1, (int)Math.Ceiling(slots * 85.0 / (right - left)));
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (i % step == 0 || i == points.Count - 1) Label(p.Round, Math.Max(0, Math.Min(w - 80, X(i) - 40)), bottom + 5, 80, 10);
                if (Metric(p) is not double z) continue;
                double size = ReferenceEquals(p, _vm?.SelectedRow) ? 13 : 9;
                var dot = new Ellipse { Width = size, Height = size,
                    Fill = Color(p.Evaluation == "Không đạt" ? "#DC2626" : p.Evaluation == "Xem xét" ? "#D97706" : p.Evaluation == "Đạt" ? "#16804A" : "#64748B"),
                    Stroke = Color(string.IsNullOrEmpty(p.Warning) ? "#FFFFFF" : "#D97706"), StrokeThickness = string.IsNullOrEmpty(p.Warning) ? 1 : 2,
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = $"{p.Round}\n{(bias ? "Bias (%)" : "Z-score")}: {z:0.###}\n{p.Evaluation}\n{p.Warning}\n{p.Processing}" };
                dot.MouseLeftButtonDown += (_, e) => { if (_vm != null) _vm.SelectedRow = p; e.Handled = true; };
                Canvas.SetLeft(dot, X(i) - size / 2); Canvas.SetTop(dot, PointY(z) - size / 2); Plot.Children.Add(dot);
            }
        }
        private void Report_Click(object sender, RoutedEventArgs e)
        {
            if (_vm == null || _vm.Busy || _vm.Total == 0)
            {
                MessageBox.Show("Hãy tải dữ liệu ngoại kiểm trước khi lập báo cáo.");
                return;
            }
            try
            {
                Draw();
                bool heat = HeatMode.IsChecked == true;
                string mode = heat ? "Heatmap" : BiasMode.IsChecked == true ? "Bias (%)" : "Z-score";
                ExternalDashboardReportWindow.Open(_vm, mode, heat ? (FrameworkElement)HeatGrid : Plot, PlotLegend.Text);
            }
            catch (Exception ex) { MessageBox.Show("Không thể lập báo cáo: " + ex.Message); }
        }
        private void DrawHeatmap()
        {
            HeatGrid.Children.Clear();
            HeatGrid.RowDefinitions.Clear();
            HeatGrid.ColumnDefinitions.Clear();
            if (_vm == null) return;
            var rows = _vm.AllRows.Where(x => x.Result.ExternalRoundId.HasValue).ToList();
            var rounds = rows.GroupBy(x => x.Result.ExternalRoundId)
                .Select(g => g.First()).ToList();
            var tests = _vm.Tests;
            HeatGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            foreach (var round in rounds) HeatGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
            for (int i = 0; i <= tests.Count; i++) HeatGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            void AddCell(int row, int col, string label, string bg, string fg, string tooltip, ExternalDashboardRow? selected = null)
            {
                var border = new Border { Background = Color(bg), CornerRadius = new CornerRadius(4), Margin = new Thickness(2), Padding = new Thickness(5), MinHeight = 32,
                    Child = new TextBlock { Text = label, Foreground = Color(fg), TextAlignment = col == 0 ? TextAlignment.Left : TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }, ToolTip = tooltip };
                if (selected != null)
                {
                    border.Cursor = System.Windows.Input.Cursors.Hand;
                    if (ReferenceEquals(selected, _vm.SelectedRow)) { border.BorderBrush = Color("#2563EB"); border.BorderThickness = new Thickness(2); }
                    border.MouseLeftButtonDown += (_, e) =>
                    {
                        _vm.SelectedTest = tests.FirstOrDefault(t => t.Id == selected.Result.IdTest);
                        _vm.SelectedRow = selected;
                        e.Handled = true;
                    };
                }
                Grid.SetRow(border, row); Grid.SetColumn(border, col); HeatGrid.Children.Add(border);
            }
            AddCell(0, 0, "Xét nghiệm", "#F1F5F9", "#334155", "Xét nghiệm");
            for (int c = 0; c < rounds.Count; c++) AddCell(0, c + 1, rounds[c].Round, "#F1F5F9", "#334155", rounds[c].Round);
            var lookup = rows.ToLookup(x => (x.Result.IdTest, x.Result.ExternalRoundId));
            int Severity(ExternalDashboardRow p) => p.Evaluation == "Không đạt" ? 4 : p.Evaluation == "Xem xét" ? 3 : !string.IsNullOrEmpty(p.Warning) ? 2 : p.Evaluation == "Đạt" ? 1 : 0;
            for (int i = 0; i < tests.Count; i++)
            {
                AddCell(i + 1, 0, tests[i].Name, "#F1F5F9", "#334155", tests[i].Name);
                for (int c = 0; c < rounds.Count; c++)
                {
                    var group = lookup[(tests[i].Id, rounds[c].Result.ExternalRoundId)].OrderByDescending(Severity)
                        .ThenByDescending(p => p.Result.ResultSavedAt ?? p.Result.DateRun).ThenByDescending(p => p.Result.Id).ToList();
                    var p = group.FirstOrDefault();
                    if (p == null) { AddCell(i + 1, c + 1, "—", "#F1F5F9", "#64748B", "Không có kết quả"); continue; }
                    string bg = p.Evaluation == "Không đạt" ? "#FECACA" : p.Evaluation == "Xem xét" ? "#FDE68A" : p.Evaluation == "Đạt" ? "#DCFCE7" : "#E2E8F0";
                    string label = p.ZScore?.ToString("0.##") ?? p.Evaluation;
                    if (group.Any(x => !string.IsNullOrEmpty(x.Warning))) label += " !";
                    if (group.Count > 1) label += $" (n={group.Count})";
                    AddCell(i + 1, c + 1, label, bg, "#334155",
                        string.Join("\n", group.Select(x => $"{x.Round} · {x.Value} · Z={x.ZScore:0.##} · {x.Evaluation} · {x.Warning} · {x.Processing}")), p);
                }
            }
        }
    }
}
