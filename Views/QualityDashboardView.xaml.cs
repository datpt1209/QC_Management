using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ScoreDevice = QC_Management.ViewModels.QualityDashboardViewModel.ScoreDevice;
using Dashboard = QC_Management.ViewModels.QualityDashboardViewModel.Dashboard;

namespace QC_Management.Views
{
    public partial class QualityDashboardView : UserControl
    {
        public QualityDashboardView()
        {
            InitializeComponent();
            Plot.SizeChanged += (_, _) => DrawPlot();
            Plot.DataContextChanged += (_, _) => { DrawPlot(); SetScoreDevices(); };
            ScorePicker.SelectionChanged += (_, _) =>
            {
                if (ScorePicker.SelectedItem is ScoreDevice device) _preferredDevice = device.Id;
                ScoreScroll.ScrollToLeftEnd();
                DrawScores();
            };
            AllRuns.Click += (_, _) => { ScoreScroll.ScrollToLeftEnd(); DrawScores(); };
            ScorePlot.SizeChanged += (_, e) => { if (e.WidthChanged) DrawScores(); };
            SetScoreDevices();
            DrawPlot();
        }

        private int? _preferredDevice;
        private void SetScoreDevices()
        {
            var devices = (Plot.DataContext as Dashboard)?.ScoreDevices;
            ScorePicker.ItemsSource = devices;
            ScorePicker.SelectedItem = devices?.FirstOrDefault(d => d.Id == _preferredDevice)
                ?? devices?.FirstOrDefault(d => d.Points.Any(p => p.Z.HasValue))
                ?? devices?.FirstOrDefault();
            DrawScores();
        }

        private void DrawScores()
        {
            ScorePlot.Children.Clear();
            ScoreAxis.Children.Clear();
            ScoreSummary.Text = "";
            if (ScorePicker.SelectedItem is not ScoreDevice device || Plot.DataContext is not Dashboard data)
            {
                ScoreLegend.Visibility = Visibility.Collapsed;
                return;
            }
            var points = AllRuns.IsChecked == true ? device.Points : device.Points
                .GroupBy(p => (p.TestId, p.LevelId, p.ControlId))
                .Select(g => g.OrderByDescending(p => p.Run).ThenByDescending(p => p.RunIndex)
                    .ThenByDescending(p => p.Id).First()).ToArray();
            var rows = points.OrderBy(p => p.Test).ThenBy(p => p.TestId).ThenBy(p => p.LevelId)
                .ThenBy(p => p.Run).ThenBy(p => p.Id).ToArray();
            int count = rows.Count(p => p.Z is double z && double.IsFinite(z));
            ScoreSummary.Text = $"{data.Day:dd/MM/yyyy} · " + (rows.Length == 0 ? "Chưa có kết quả IQC" :
                $"{rows.Select(p => p.TestId).Distinct().Count()} xét nghiệm · {count}/{rows.Length} kết quả có Z-score");
            ScoreLegend.Visibility = rows.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            var groups = rows.GroupBy(p => p.TestId).ToArray();
            const double pitch = 46, barWidth = 14, zero = 127, unit = 35;
            double Y(double value) => zero - Math.Clamp(value, -3, 3) * unit;
            double GroupWidth(int size) => Math.Max(80, size * pitch + 12);
            double minimum = groups.Sum(g => GroupWidth(g.Count()));
            ScorePlot.MinWidth = minimum;
            if (groups.Length == 0) return;
            double width = Math.Max(minimum, ScorePlot.ActualWidth);
            double extra = (width - minimum) / groups.Length;

            void Put(Canvas panel, FrameworkElement item, double x, double y)
            {
                Canvas.SetLeft(item, x);
                Canvas.SetTop(item, y);
                panel.Children.Add(item);
            }
            void Label(Canvas panel, string text, double x, double y, double w, Brush color)
            {
                Put(panel, new TextBlock { Text = text, Width = w, Foreground = color, FontSize = 11,
                    FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text }, x - w / 2, y);
            }
            for (int tick = -3; tick <= 3; tick++)
            {
                var color = Math.Abs(tick) switch
                {
                    3 => Brushes.Crimson, 2 => Brushes.DarkOrange, 0 => Brushes.MidnightBlue,
                    _ => Brushes.SlateGray
                };
                Label(ScoreAxis, tick.ToString("+0;-0;0"), 16, Y(tick) - 8, 32, color);
                Put(ScorePlot, new Rectangle { Width = width, Height = tick == 0 ? 1.5 : 1,
                    Fill = color, Opacity = Math.Abs(tick) == 1 ? .18 : .55 }, 0, Y(tick));
            }

            Brush[] palette = { Brushes.RoyalBlue, Brushes.Teal, Brushes.DarkViolet, Brushes.SaddleBrown };
            var levels = rows.Select(p => p.LevelId).Distinct().OrderBy(id => id)
                .Select((id, i) => (id, color: palette[i % palette.Length])).ToDictionary(l => l.id, l => l.color);
            double left = 0;
            foreach (var group in groups)
            {
                double span = GroupWidth(group.Count()) + extra;
                double center = left + span / 2;
                Label(ScorePlot, group.First().Test, center, 276, span - 4, Brushes.MidnightBlue);
                double x = center - (group.Count() - 1) * pitch / 2;
                foreach (var p in group)
                {
                    var color = levels[p.LevelId];
                    Label(ScorePlot, p.Level, x, 258, pitch - 2, color);
                    if (p.Z is double z && double.IsFinite(z))
                    {
                        double y = Y(z);
                        Put(ScorePlot, new Rectangle { Width = barWidth, Fill = color, RadiusX = 2, RadiusY = 2,
                            Height = Math.Max(1, Math.Abs(zero - y)) }, x - barWidth / 2, Math.Min(zero, y));
                        string marker = z > 3 ? "↑" : z < -3 ? "↓" : "";
                        Label(ScorePlot, marker + z.ToString("0.00"), x, z >= 0 ? y - 18 : y + 2,
                            pitch, marker.Length == 0 ? color : Brushes.Crimson);
                    }
                    else Label(ScorePlot, "—", x, zero - 20, pitch, Brushes.SlateGray);

                    string tip = $"{p.Test} · {p.Level} · LOT {p.Lot ?? "—"} · {p.Run:HH:mm:ss}"
                        + $" · Lần {p.RunIndex?.ToString() ?? "—"}\nZ-score: {p.Z?.ToString() ?? "—"} · Westgard: {p.Rule ?? "—"}";
                    Put(ScorePlot, new Border { Width = pitch, Height = 274, Background = Brushes.Transparent,
                        ToolTip = tip }, x - pitch / 2, 0);
                    x += pitch;
                }
                left += span;
            }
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

            double bar = Math.Min(34, step * .29);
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
                    if (h >= 22 && count < 1000) Label(count.ToString(), x, bottom + h / 2 - 8, bar, Brushes.White);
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
