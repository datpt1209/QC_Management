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
                ScoreScroll.ScrollToTop();
                DrawScores();
            };
            AllRuns.Click += (_, _) => { ScoreScroll.ScrollToTop(); DrawScores(); };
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
            ScorePlot.Height = 0;
            if (ScorePicker.SelectedItem is not ScoreDevice device || Plot.DataContext is not Dashboard data) return;
            var points = AllRuns.IsChecked == true ? device.Points : device.Points
                .GroupBy(p => (p.TestId, p.LevelId, p.ControlId))
                .Select(g => g.OrderByDescending(p => p.Run).ThenByDescending(p => p.RunIndex)
                    .ThenByDescending(p => p.Id).First()).ToArray();
            var rows = points.OrderBy(p => p.Test).ThenBy(p => p.TestId).ThenBy(p => p.LevelId)
                .ThenBy(p => p.Run).ThenBy(p => p.Id).ToArray();
            int count = rows.Count(p => p.Z is double z && double.IsFinite(z));
            ScoreSummary.Text = $"{data.Day:dd/MM/yyyy} · " + (rows.Length == 0 ? "Chưa có kết quả IQC" :
                $"{rows.Select(p => p.TestId).Distinct().Count()} xét nghiệm · {count}/{rows.Length} kết quả có Z-score");
            double width = ScorePlot.ActualWidth;
            if (rows.Length == 0 || width < 300) return;

            const double row = 29;
            double left = Math.Min(235, width * .34), right = width - 78;
            double X(double z) => left + (Math.Clamp(z, -4, 4) + 4) * (right - left) / 8;
            ScorePlot.Height = rows.Length * row;
            void Put(Canvas panel, FrameworkElement item, double x, double y)
            {
                Canvas.SetLeft(item, x);
                Canvas.SetTop(item, y);
                panel.Children.Add(item);
            }
            void TextAt(Canvas panel, string value, double x, double y, double w, Brush color)
            {
                Put(panel, new TextBlock { Text = value, Foreground = color, Width = w, FontSize = 12,
                    TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold }, x, y);
            }
            TextAt(ScoreAxis, "Xét nghiệm", 4, 2, left * .6, Brushes.SlateGray);
            TextAt(ScoreAxis, "Mức QC", left * .6, 2, left * .4, Brushes.SlateGray);
            for (int tick = -4; tick <= 4; tick++)
            {
                var color = Math.Abs(tick) switch
                {
                    3 => Brushes.Crimson, 2 => Brushes.DarkOrange, 0 => Brushes.MidnightBlue,
                    _ => Brushes.LightSlateGray
                };
                TextAt(ScoreAxis, tick.ToString("+0;-0;0"), X(tick) - 7, 2, 30, color);
                Put(ScorePlot, new Rectangle { Width = tick == 0 ? 2 : 1, Height = ScorePlot.Height,
                    Fill = color, Opacity = .55 }, X(tick), 0);
            }

            Brush[] palette = { Brushes.RoyalBlue, Brushes.Teal, Brushes.DarkViolet, Brushes.SaddleBrown };
            var levels = rows.Select(p => p.LevelId).Distinct().OrderBy(id => id)
                .Select((id, i) => (id, color: palette[i % palette.Length])).ToDictionary(l => l.id, l => l.color);
            for (int i = 0; i < rows.Length; i++)
            {
                var p = rows[i];
                double y = i * row;
                var color = levels[p.LevelId];
                TextAt(ScorePlot, p.Test, 4, y + 6, left * .6 - 8, Brushes.MidnightBlue);
                TextAt(ScorePlot, p.Level, left * .6, y + 6, left * .4 - 12, color);
                if (p.Z is double z && double.IsFinite(z))
                {
                    double x = X(z);
                    Put(ScorePlot, new Ellipse { Width = 11, Height = 11, Fill = color }, x - 5.5, y + 9);
                    TextAt(ScorePlot, z.ToString("+0.00;-0.00;0.00"), x + 8, y + 6,
                        Math.Min(width - x - 8, 85), color);
                }
                else TextAt(ScorePlot, "Không có Z-score", left + 10, y + 6, 130, Brushes.SlateGray);
                string tip = $"{p.Test} · {p.Level} · LOT {p.Lot ?? "—"} · {p.Run:HH:mm:ss}"
                    + $" · Lần {p.RunIndex?.ToString() ?? "—"}\nZ-score: {p.Z?.ToString() ?? "—"} · Westgard: {p.Rule ?? "—"}";
                Put(ScorePlot, new Border { Width = width, Height = row, Background = Brushes.Transparent,
                    BorderBrush = Brushes.Gainsboro, BorderThickness = new Thickness(0, 0, 0, 1), ToolTip = tip }, 0, y);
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
