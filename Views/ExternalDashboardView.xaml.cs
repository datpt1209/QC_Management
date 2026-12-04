using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using QC_Management.ViewModels;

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
            if (e.PropertyName == nameof(ExternalDashboardViewModel.Points) || e.PropertyName == nameof(ExternalDashboardViewModel.SelectedRow)) Draw();
        }
        private void Plot_SizeChanged(object sender, SizeChangedEventArgs e) => Draw();
        private static Brush Color(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
        private void Label(string text, double x, double y, double width, double size = 11)
        {
            var label = new TextBlock { Text = text, FontSize = size, Width = width, TextAlignment = TextAlignment.Center, Foreground = Color("#64748B"), TextTrimming = TextTrimming.CharacterEllipsis };
            Canvas.SetLeft(label, x); Canvas.SetTop(label, y); Plot.Children.Add(label);
        }
        private void Draw()
        {
            if (Plot == null) return;
            Plot.Children.Clear();
            double w = Plot.ActualWidth, h = Plot.ActualHeight;
            if (w < 100 || h < 70) return;
            var points = _vm?.Points;
            if (points == null || points.Count == 0) { Label("Không có Z-score để vẽ biểu đồ.", 0, h / 2 - 10, w, 13); return; }
            double left = 40, right = w - 18, top = 12, bottom = h - 32;
            double max = Math.Max(4, points.Max(p => Math.Abs(p.ZScore!.Value)));
            double Y(double z) => top + (1 - z / max) * (bottom - top) / 2;
            double X(int i) => points.Count == 1 ? (left + right) / 2 : left + 8 + i * (right - left - 16) / (points.Count - 1);
            void Band(double lo, double hi, string color)
            {
                var r = new Rectangle { Width = right - left, Height = Y(lo) - Y(hi), Fill = Color(color) };
                Canvas.SetLeft(r, left); Canvas.SetTop(r, Y(hi)); Plot.Children.Add(r);
            }
            Band(-max, max, "#FDECEC"); Band(-3, 3, "#FFF3D8"); Band(-2, 2, "#EAF7EE");
            foreach (int z in new[] { -3, -2, -1, 0, 1, 2, 3 })
            {
                var line = new Line { X1 = left, X2 = right, Y1 = Y(z), Y2 = Y(z), Stroke = Color(Math.Abs(z) == 3 ? "#DC2626" : Math.Abs(z) == 2 ? "#D97706" : "#94A3B8"), StrokeThickness = z == 0 ? 1.4 : 1 };
                if (z != 0) line.StrokeDashArray = new DoubleCollection { 4, 3 };
                Plot.Children.Add(line); Label(z > 0 ? "+" + z : z.ToString(), 0, Y(z) - 8, left - 4);
            }
            var curve = new Polyline { Stroke = Color("#2563EB"), StrokeThickness = 2 };
            for (int i = 0; i < points.Count; i++) curve.Points.Add(new Point(X(i), Y(points[i].ZScore!.Value)));
            Plot.Children.Add(curve);
            int step = Math.Max(1, (int)Math.Ceiling(points.Count * 85.0 / (right - left)));
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i]; double z = p.ZScore!.Value;
                double size = ReferenceEquals(p, _vm?.SelectedRow) ? 13 : 9;
                var dot = new Ellipse { Width = size, Height = size,
                    Fill = Color(p.Evaluation == "Không đạt" ? "#DC2626" : p.Evaluation == "Xem xét" ? "#D97706" : p.Evaluation == "Đạt" ? "#16804A" : "#64748B"),
                    Stroke = Color(string.IsNullOrEmpty(p.Warning) ? "#FFFFFF" : "#D97706"), StrokeThickness = string.IsNullOrEmpty(p.Warning) ? 1 : 2,
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = $"{p.Round}\nZ-score: {z:0.###}\n{p.Evaluation}\n{p.Warning}\n{p.Processing}" };
                dot.MouseLeftButtonDown += (_, e) => { if (_vm != null) _vm.SelectedRow = p; e.Handled = true; };
                Canvas.SetLeft(dot, X(i) - size / 2); Canvas.SetTop(dot, Y(z) - size / 2); Plot.Children.Add(dot);
                if (i % step == 0 || i == points.Count - 1) Label(p.Round, Math.Max(0, Math.Min(w - 80, X(i) - 40)), bottom + 5, 80, 10);
            }
        }
    }
}
