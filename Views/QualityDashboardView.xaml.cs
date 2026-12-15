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
            SigmaTab.Checked += ChangeMode;
            ZTab.Checked += ChangeMode;
            PeriodPicker.SelectionChanged += (_, _) =>
            {
                ScoreScroll.ScrollToLeftEnd();
                DrawScores();
            };
            Plot.SizeChanged += (_, _) => DrawPlot();
            Plot.DataContextChanged += (_, _) => { DrawPlot(); SetScoreDevices(); };
            ScorePicker.SelectionChanged += (_, _) =>
            {
                if (ScorePicker.SelectedItem is ScoreDevice device) _preferredDevice = device.Id;
                DrawPlot();
                SetPeriods();
                ScoreScroll.ScrollToLeftEnd();
                DrawScores();
            };
            AllRuns.Click += (_, _) => { ScoreScroll.ScrollToLeftEnd(); DrawScores(); };
            ScorePlot.SizeChanged += (_, e) => { if (e.WidthChanged) DrawScores(); };
            SetScoreDevices();
            DrawPlot();
        }

        private bool _largeIqc, _largeZ;

        private void ToggleChart(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            if ((string)button.Tag == "IQC") _largeIqc = !_largeIqc;
            else _largeZ = !_largeZ;
            bool expanded = _largeIqc || _largeZ;
            button.Content = expanded ? "↙" : "⤢";
            IqcCard.Visibility = _largeZ ? Visibility.Collapsed : Visibility.Visible;
            ZCard.Visibility = _largeIqc ? Visibility.Collapsed : Visibility.Visible;
            Grid.SetColumn(ZCard, _largeZ ? 0 : 1);
            Grid.SetColumnSpan(IqcCard, _largeIqc ? 2 : 1);
            Grid.SetColumnSpan(ZCard, _largeZ ? 2 : 1);
            Plot.Height = _largeIqc ? 310 : 162;
            ScoreAxis.Height = ScorePlot.Height = _largeZ ? 310 : 162;
            DrawScores();
            DrawPlot();
        }

        private void ShowDetails(object sender, RoutedEventArgs e)
        {
            if (DataContext is not ViewModels.QualityDashboardViewModel vm || vm.Snapshot is not Dashboard data) return;
            var (title, lines) = ((Button)sender).Tag switch
            {
                "Sigma" => ("Sigma < 3 · Kỳ gần nhất từng máy · Theo xét nghiệm và mức QC", data.Sigma.Details),
                "Snapshot.OpenCount" => ("Lỗi IQC chưa đóng · Tất cả các ngày", vm.OpenDetails),
                "Snapshot.Approval" => ("Phiếu chờ duyệt · Tất cả các ngày", vm.ApprovalDetails),
                "LotCount" => ("LOT sắp hết hạn · 7 ngày tới", vm.LotSummary.Split('\n')),
                "RoundCount" => ("Hạn gửi ngoại kiểm · 14 ngày tới · Toàn khoa", vm.EqaSummary.Split('\n')),
                _ => ($"IQC theo thiết bị · {data.Day:dd/MM/yyyy}", data.Columns.Select(c =>
                    c.Summary + (c.Rate.HasValue ? $" · Đạt {c.Rate:P1}" : "")).ToArray())
            };
            var list = new ListBox { Margin = new Thickness(14), FontSize = 14,
                ItemsSource = lines.Length == 0 ? new[] { "Không có dữ liệu" } : lines };
            new Window { Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Title = title, Width = Math.Min(820, SystemParameters.WorkArea.Width),
                Height = Math.Min(440, SystemParameters.WorkArea.Height), Content = list }.ShowDialog();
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

        private void ChangeMode(object sender, RoutedEventArgs e)
        {
            bool sigma = SigmaTab.IsChecked == true;
            AllRuns.Visibility = sigma ? Visibility.Collapsed : Visibility.Visible;
            PeriodPicker.Visibility = sigma ? Visibility.Visible : Visibility.Collapsed;
            ScoreScroll.ScrollToLeftEnd();
            DrawScores();
        }

        private void SetPeriods()
        {
            PeriodPicker.ItemsSource = Plot.DataContext is Dashboard d &&
                ScorePicker.SelectedItem is ScoreDevice device && device.Id is int id &&
                d.Sigma.Periods.TryGetValue(id, out var periods) ? periods : null;
            PeriodPicker.SelectedIndex = PeriodPicker.Items.Count > 0 ? 0 : -1;
        }

        private void DrawSigma(Dashboard data)
        {
            if (PeriodPicker.SelectedItem is not ViewModels.QualityDashboardViewModel.SigmaPeriod period)
            {
                ScoreLegend.Visibility = Visibility.Collapsed;
                ScoreSummary.Text = data.Sigma.Periods.Count == 0 ? data.Sigma.Details[0] : "Máy này chưa có kỳ Sigma đã lưu.";
                ScoreSummary.ToolTip = ScoreSummary.Text;
                return;
            }
            var groups = period.Points.GroupBy(p => p.Metric.IdTest).OrderBy(g => g.Min(p => p.Metric.Sigma)).ToArray();
            ScoreLegend.Visibility = Visibility.Visible;
            ScoreSummary.Text = $"{groups.Length} XN · {period.Missing.Length} chưa có Sigma     ";
            ScoreSummary.ToolTip = period.Missing.Length == 0 ? period.Name :
                period.Name + "\nChưa có Sigma: " + string.Join(", ", period.Missing);
            Brush ColorFor(double s) => s >= 6 ? Brushes.SeaGreen : s >= 5 ? Brushes.RoyalBlue :
                s >= 4 ? Brushes.Goldenrod : s >= 3 ? Brushes.DarkOrange : Brushes.Crimson;
            string[] bands = { "<3", "3–<4", "4–<5", "5–<6", "≥6" };
            for (int i = 0; i < bands.Length; i++)
                ScoreSummary.Inlines.Add(new System.Windows.Documents.Run($"● {bands[i]}   ") { Foreground = ColorFor(i + 2) });

            double pitch = _largeZ ? 60 : 36;
            double Span(int n) => Math.Max(_largeZ ? 95 : 60, pitch * n + 8);
            double minimum = groups.Sum(g => Span(g.Count()));
            ScorePlot.MinWidth = minimum;
            double width = Math.Max(minimum, ScorePlot.ActualWidth);
            double extra = (width - minimum) / groups.Length;
            double high = Math.Max(6, Math.Ceiling(period.Points.Max(p => p.Metric.Sigma)));
            double low = Math.Min(0, Math.Floor(period.Points.Min(p => p.Metric.Sigma)));
            double Y(double value) => 16 + (high - value) / (high - low) * (ScorePlot.Height - 65);
            void Put(Canvas host, FrameworkElement element, double x, double y)
            {
                Canvas.SetLeft(element, x);
                Canvas.SetTop(element, y);
                host.Children.Add(element);
            }
            void Label(Canvas host, string label, double x, double y, double w, Brush color)
            {
                Put(host, new TextBlock { Text = label, Width = w, TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = label, FontSize = 11,
                    Foreground = color, FontWeight = FontWeights.SemiBold }, x - w / 2, y);
            }
            foreach (var tick in new[] { 0d, 3d, 6d, low, high }.Distinct())
            {
                var color = tick == 3 ? Brushes.Crimson : tick == 6 ? Brushes.SeaGreen : Brushes.SlateGray;
                if (tick == 0 || tick == 3 || tick == 6 || new[] { 0d, 3d, 6d }.All(t => Math.Abs(Y(tick) - Y(t)) > 13))
                    Label(ScoreAxis, tick.ToString("0"), 14, Y(tick) - 8, 28, color);
                Put(ScorePlot, new Line { X2 = width, Stroke = color, StrokeThickness = 1,
                    StrokeDashArray = tick == 0 ? null : new DoubleCollection { 4, 3 } }, 0, Y(tick));
            }

            double left = 0;
            foreach (var group in groups)
            {
                double span = Span(group.Count()) + extra;
                double center = left + span / 2;
                Label(ScorePlot, group.First().Test, center, ScorePlot.Height - 16, span - 2, Brushes.MidnightBlue);
                double x = center - (group.Count() - 1) * pitch / 2;
                foreach (var p in group)
                {
                    double value = p.Metric.Sigma;
                    double y = Y(value);
                    var color = ColorFor(value);
                    Put(ScorePlot, new Rectangle { Width = 14, Height = Math.Max(1, Math.Abs(Y(0) - y)),
                        Fill = color, RadiusX = 2, RadiusY = 2 }, x - 7, Math.Min(y, Y(0)));
                    Label(ScorePlot, value.ToString("0.00"), x, value >= 0 ? y - 15 : y + 1, pitch, color);
                    string level = _largeZ ? p.Level : p.Level.Replace("Level ", "L", StringComparison.OrdinalIgnoreCase);
                    Label(ScorePlot, level, x, ScorePlot.Height - 32, pitch - 1, Brushes.SlateGray);
                    Put(ScorePlot, new Border { Background = Brushes.Transparent, Height = ScorePlot.Height - 16,
                        Width = pitch, ToolTip = p.Details }, x - pitch / 2, 0);
                    x += pitch;
                }
                left += span;
            }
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
            if (SigmaTab.IsChecked == true)
            {
                DrawSigma(data);
                return;
            }
            ScoreSummary.ToolTip = "↑ ↓ vượt ±3 · — thiếu Z-score";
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
            double pitch = _largeZ ? 46 : 17, barWidth = _largeZ ? 14 : 10;
            double bottom = ScorePlot.Height - (_largeZ ? 55 : 27);
            double top = _largeZ ? 22 : 15;
            double zero = (top + bottom) / 2, unit = (bottom - top) / 6;
            double Y(double value) => zero - Math.Clamp(value, -3, 3) * unit;
            double GroupWidth(int size) => Math.Max(_largeZ ? 80 : 46, size * pitch + 10);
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
            ScoreSummary.Inlines.Add("    ");
            foreach (var level in rows.DistinctBy(p => p.LevelId))
                ScoreSummary.Inlines.Add(new System.Windows.Documents.Run($"● {level.Level}   ") { Foreground = levels[level.LevelId] });
            double left = 0;
            foreach (var group in groups)
            {
                double span = GroupWidth(group.Count()) + extra;
                double center = left + span / 2;
                Label(ScorePlot, group.First().Test, center, ScorePlot.Height - 18, span - 4, Brushes.MidnightBlue);
                double x = center - (group.Count() - 1) * pitch / 2;
                foreach (var p in group)
                {
                    var color = levels[p.LevelId];
                    if (_largeZ) Label(ScorePlot, p.Level, x, ScorePlot.Height - 35, pitch - 2, color);
                    if (p.Z is double z && double.IsFinite(z))
                    {
                        double y = Y(z);
                        // Only the visual emphasis changes. Westgard status comes from the saved result.
                        double distance = Math.Abs(z);
                        Brush fill = distance > 3 ? Brushes.Crimson :
                            distance > 2 ? Brushes.DarkOrange : color;
                        Put(ScorePlot, new Rectangle { Width = barWidth, Fill = fill, RadiusX = 2, RadiusY = 2,
                            Height = Math.Max(1, Math.Abs(zero - y)) }, x - barWidth / 2, Math.Min(zero, y));
                        if (distance > 2)
                            Put(ScorePlot, new Rectangle { Width = barWidth, Height = 3, Fill = color },
                                x - barWidth / 2, z > 0 ? zero - 3 : zero);
                        string marker = z > 3 ? "↑" : z < -3 ? "↓" : "";
                        if (!_largeZ && marker.Length > 0) Label(ScorePlot, marker, x, z > 0 ? y - 15 : y, pitch, Brushes.Crimson);
                        if (_largeZ) Label(ScorePlot, marker + z.ToString("0.00"), x, z >= 0 ? y - 18 : y + 2,
                            pitch, fill);
                    }
                    else Label(ScorePlot, "—", x, zero - 20, pitch, Brushes.SlateGray);

                    string tip = $"{p.Test} · {p.Level} · LOT {p.Lot ?? "—"} · {p.Run:HH:mm:ss}"
                        + $" · Lần {p.RunIndex?.ToString() ?? "—"}\nZ-score: {p.Z?.ToString() ?? "—"} · Westgard: {p.Rule ?? "—"}";
                    Put(ScorePlot, new Border { Width = pitch, Height = ScorePlot.Height - 19, Background = Brushes.Transparent,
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
            double left = 32, right = 38, top = _largeIqc ? 28 : 12;
            double height = Plot.Height - top - (_largeIqc ? 50 : 39);
            var columns = data.Columns;
            Plot.MinWidth = left + right + (_largeIqc ? 110 : 48) * columns.Length;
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
                    Foreground = brush, FontSize = _largeIqc ? 12 : 10, FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis }, x - w / 2, y);
            }
            void Connect(double x, double y, double x2, double y2, Brush color, double thickness)
            {
                Place(new Line { X1 = x, Y1 = y, X2 = x2, Y2 = y2, Stroke = color,
                    StrokeThickness = thickness, IsHitTestVisible = false }, 0, 0);
            }
            int selected = ScorePicker.SelectedIndex;
            if (selected >= 0 && selected < columns.Length)
                Place(new Rectangle { Width = step, Height = Plot.Height, Fill = Brushes.AliceBlue },
                    left + selected * step, 0);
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
                    if (_largeIqc && h >= 22 && count < 1000) Label(count.ToString(), x, bottom + h / 2 - 8, bar, Brushes.White);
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
                Label(!_largeIqc || c.Total == 0 ? status : $"{c.Total} KQ · {status}", x, top + height + 21, step, color);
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
                    if (_largeIqc) Place(new TextBlock { Text = rate.ToString("P1"), Background = Brushes.White,
                        Width = 64, TextAlignment = TextAlignment.Center, Foreground = blue,
                        FontWeight = FontWeights.Bold, FontSize = _largeIqc ? 12 : 10 }, x - 32, y - 24);
                }
                else previous = null;
                int index = i;
                var hit = new Border { Width = step, Height = Plot.Height, Background = Brushes.Transparent,
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = c.Summary + (c.Rate.HasValue ? $" · Đạt {c.Rate:P1}" : "") };
                hit.MouseLeftButtonUp += (_, _) => ScorePicker.SelectedIndex = index;
                Place(hit, x - step / 2, 0);
            }
        }
    }
}
