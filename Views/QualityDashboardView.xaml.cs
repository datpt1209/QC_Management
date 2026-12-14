using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Dashboard = QC_Management.ViewModels.QualityDashboardViewModel.Dashboard;

namespace QC_Management.Views
{
    public partial class QualityDashboardView : UserControl
    {
        public QualityDashboardView()
        {
            InitializeComponent();
            Plot.SizeChanged += (_, _) => DrawPlot();
            Plot.DataContextChanged += (_, _) => DrawPlot();
            DrawPlot();
        }

        private void DrawPlot()
        {
            Plot.Children.Clear();
            if (Plot.DataContext is not Dashboard data || data.Columns.Length == 0) return;
            const double left = 44, top = 30, height = 180, right = 52;
            var columns = data.Columns;
            Plot.MinWidth = left + right + 112 * columns.Length;
            double width = Math.Max(Plot.MinWidth, Plot.ActualWidth);
            double step = (width - left - right) / columns.Length;
            double scale = 4 * Math.Max(1, Math.Ceiling(columns.Max(c => c.Total) / 4.0));
            var blue = Brushes.RoyalBlue;

            void Place(FrameworkElement item, double x, double y)
            {
                Canvas.SetLeft(item, x);
                Canvas.SetTop(item, y);
                Plot.Children.Add(item);
            }
            void Label(string text, double x, double y, double w, Brush brush)
            {
                Place(new TextBlock { Text = text, Width = w, TextAlignment = TextAlignment.Center,
                    Foreground = brush, FontSize = 12, FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis }, x - w / 2, y);
            }
            void Connect(double x, double y, double x2, double y2, Brush color, double thickness)
            {
                Place(new Line { X1 = x, Y1 = y, X2 = x2, Y2 = y2, Stroke = color,
                    StrokeThickness = thickness, IsHitTestVisible = false }, 0, 0);
            }
            for (int i = 0; i <= 4; i++)
            {
                double y = top + height * (4 - i) / 4;
                Label($"{scale * i / 4:0}", left / 2, y - 8, left, Brushes.SlateGray);
                Label($"{25 * i}%", width - right / 2, y - 8, right, blue);
                Connect(left, y, width - right, y, Brushes.Gainsboro, 1);
            }

            double bar = Math.Min(74, step * .58);
            for (int i = 0; i < columns.Length; i++)
            {
                var c = columns[i];
                double x = left + step * (i + .5), bottom = top + height;
                void Stack(int count, Brush fill)
                {
                    if (count == 0) return;
                    double h = height * count / scale;
                    bottom -= h;
                    Place(new Rectangle { Width = bar, Height = h, Fill = fill }, x - bar / 2, bottom);
                    if (h >= 22) Label(count.ToString(), x, bottom + h / 2 - 8, bar, Brushes.White);
                }
                Stack(c.Passed, Brushes.SeaGreen);
                Stack(c.Pending, Brushes.SteelBlue);
                Stack(c.Warning, Brushes.DarkOrange);
                Stack(c.Failed, Brushes.Crimson);
                Label(c.Name, x, top + height + 6, step - 4, Brushes.MidnightBlue);
                string status = c.Total == 0 ? "Chưa QC" : c.Failed > 0 ? $"{c.Failed} lỗi" :
                    c.Warning > 0 ? $"{c.Warning} cảnh báo" : c.Pending > 0 ? "Chưa đánh giá" : "Đạt";
                var color = c.Total == 0 ? Brushes.SlateGray : c.Failed > 0 ? Brushes.Crimson :
                    c.Warning > 0 ? Brushes.DarkGoldenrod : c.Pending > 0 ? Brushes.SteelBlue : Brushes.SeaGreen;
                Label(c.Total == 0 ? status : $"{c.Total} KQ · {status}", x, top + height + 25, step, color);
            }

            // Missing evaluations leave a gap, never a zero-percent point.
            double? previous = null;
            for (int i = 0; i < columns.Length; i++)
            {
                var c = columns[i];
                double x = left + step * (i + .5);
                if (c.Rate is double rate)
                {
                    double y = top + height * (1 - rate);
                    if (previous.HasValue) Connect(x - step, previous.Value, x, y, blue, 2);
                    previous = y;
                    Place(new Ellipse { Width = 10, Height = 10, Fill = blue, Stroke = Brushes.White },
                        x - 5, y - 5);
                    Place(new TextBlock { Text = rate.ToString("P1"), Background = Brushes.White,
                        Width = 64, TextAlignment = TextAlignment.Center, Foreground = blue,
                        FontWeight = FontWeights.Bold, FontSize = 12 }, x - 32, y - 24);
                }
                else previous = null;
                Place(new Border { Width = step, Height = Plot.Height, Background = Brushes.Transparent,
                    ToolTip = c.Summary }, x - step / 2, 0);
            }
        }
    }
}
