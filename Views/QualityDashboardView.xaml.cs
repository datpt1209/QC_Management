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
            foreach (var tab in new[] { RateTab, RecoveryTab, BandsTab })
                tab.Checked += (_, _) => DrawPlot();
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
            ScorePlot.SizeChanged += (_, _) => DrawScores();
            SetScoreDevices();
            DrawPlot();
        }

        private bool _largeIqc, _largeZ;
        private double IqcHeight => Math.Max(Plot.MinHeight, Plot.ActualHeight);
        private double ScoreHeight => Math.Max(ScorePlot.MinHeight, ScorePlot.ActualHeight);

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
            Plot.MinHeight = _largeIqc ? 310 : 126;
            ScorePlot.MinHeight = _largeZ ? 310 : 126;
            DrawScores();
            DrawPlot();
        }

        private void ShowDetails(object sender, RoutedEventArgs e)
        {
            if (DataContext is not ViewModels.QualityDashboardViewModel vm || vm.Snapshot is not Dashboard data) return;
            var (title, lines) = ((Button)sender).Tag switch
            {
                "Sigma" => ("Sigma < 3 · Đã duyệt gần nhất từng xét nghiệm · Theo xét nghiệm và mức QC", data.Sigma.Details),
                "Snapshot.OpenCount" => ("Lỗi IQC chưa đóng · Tất cả các ngày", vm.OpenDetails),
                "Snapshot.Approval" => ("Phiếu chờ duyệt · Tất cả các ngày", vm.ApprovalDetails),
                "LotCount" => ("LOT sắp hết hạn · 7 ngày tới", vm.LotSummary.Split('\n')),
                "RoundCount" => ("Hạn gửi ngoại kiểm · 14 ngày tới · Toàn khoa", vm.EqaSummary.Split('\n')),
                _ => ($"IQC theo thiết bị · {data.Day:dd/MM/yyyy}", data.Columns.Select(c =>
                    c.Summary + (c.ErrorRate.HasValue ? $" · Lỗi {c.ErrorRate:P1}" : "")).ToArray())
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
                ScoreSummary.Text = data.Sigma.Periods.Count == 0 ? data.Sigma.Details[0] : "Máy này chưa có kỳ Sigma đã duyệt.";
                ScoreSummary.ToolTip = ScoreSummary.Text;
                return;
            }
            var groups = period.Points.GroupBy(p => p.TestId).OrderBy(g => g.Min(p => p.Item.Score!.Value)).ToArray();
            ScoreLegend.Visibility = Visibility.Visible;
            ScoreSummary.Text = $"{groups.Length} XN · {period.Missing.Length} chưa có Sigma     ";
            ScoreSummary.ToolTip = period.Missing.Length == 0 ? period.Name :
                period.Name + "\nChưa có Sigma: " + string.Join(", ", period.Missing);
            Brush ColorFor(double s) => s >= 6 ? Brushes.SeaGreen : s >= 5 ? Brushes.RoyalBlue :
                s >= 4 ? Brushes.Goldenrod : s >= 3 ? Brushes.DarkOrange : Brushes.Crimson;
            string[] bands = { "<3", "3–<4", "4–<5", "5–<6", "≥6" };
            for (int i = 0; i < bands.Length; i++)
                ScoreSummary.Inlines.Add(new System.Windows.Documents.Run($"● {bands[i]}   ") { Foreground = ColorFor(i + 2) });

            if (groups.Length == 0)
            {
                ScoreLegend.Visibility = Visibility.Collapsed;
                ScoreSummary.Text = $"Chưa có Sigma đã duyệt · {period.Missing.Length} xét nghiệm thiếu dữ liệu";
                return;
            }
            double pitch = _largeZ ? 60 : 36;
            double Span(int n) => Math.Max(_largeZ ? 95 : 60, pitch * n + 8);
            double minimum = groups.Sum(g => Span(g.Count()));
            ScorePlot.MinWidth = minimum;
            double width = Math.Max(minimum, ScorePlot.ActualWidth);
            double extra = (width - minimum) / groups.Length;
            double high = Math.Max(6, Math.Ceiling(period.Points.Max(p => p.Item.Score!.Value)));
            double low = Math.Min(0, Math.Floor(period.Points.Min(p => p.Item.Score!.Value)));
            double Y(double value) => 16 + (high - value) / (high - low) * (ScoreHeight - 65);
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
                Label(ScorePlot, System.Text.RegularExpressions.Regex.Replace(group.First().Test, @" \(#\d+\)$", ""), center, ScoreHeight - 16, span - 2, Brushes.MidnightBlue);
                double x = center - (group.Count() - 1) * pitch / 2;
                foreach (var p in group)
                {
                    double value = p.Item.Score!.Value;
                    double y = Y(value);
                    var color = ColorFor(value);
                    Put(ScorePlot, new Rectangle { Width = 14, Height = Math.Max(1, Math.Abs(Y(0) - y)),
                        Fill = color, RadiusX = 2, RadiusY = 2 }, x - 7, Math.Min(y, Y(0)));
                    Label(ScorePlot, value.ToString("0.00"), x, value >= 0 ? y - 15 : y + 1, pitch, color);
                    string level = _largeZ ? p.Level : p.Level.Replace("Level ", "L", StringComparison.OrdinalIgnoreCase);
                    Label(ScorePlot, level, x, ScoreHeight - 32, pitch - 1, Brushes.SlateGray);
                    Put(ScorePlot, new Border { Background = Brushes.Transparent, Height = ScoreHeight - 16,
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
            double bottom = ScoreHeight - (_largeZ ? 55 : 27);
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
                Label(ScorePlot, group.First().Test, center, ScoreHeight - 18, span - 4, Brushes.MidnightBlue);
                double x = center - (group.Count() - 1) * pitch / 2;
                foreach (var p in group)
                {
                    var color = levels[p.LevelId];
                    if (_largeZ) Label(ScorePlot, p.Level, x, ScoreHeight - 35, pitch - 2, color);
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
                    Put(ScorePlot, new Border { Width = pitch, Height = ScoreHeight - 19, Background = Brushes.Transparent,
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
            double left = 40, right = 6, top = _largeIqc ? 28 : 12;
            double height = IqcHeight - top - (_largeIqc ? 50 : 39);
            var columns = data.Columns;
            Plot.MinWidth = left + right + (_largeIqc ? 110 : 48) * columns.Length;
            double width = Math.Max(Plot.MinWidth, Plot.ActualWidth);
            double step = (width - left - right) / columns.Length;
            bool recovery = RecoveryTab.IsChecked == true, bands = BandsTab.IsChecked == true;
            int ticks = recovery ? Math.Clamp(columns.Max(c => c.FirstFailures), 1, 4) : 4;
            double peak = columns.Max(c => Math.Max(c.Baseline ?? 0, (c.ErrorRate ?? 0) + c.WarningRate)) * 100;
            double scale = bands ? 100 : recovery
                ? ticks * Math.Max(1, Math.Ceiling(columns.Max(c => c.FirstFailures) / (double)ticks))
                : new double[] { 1, 2, 4, 8, 12, 20, 40, 60, 80, 100 }.First(n => n + .000001 >= peak);
            Brush[] colors = { Brushes.SeaGreen, Brushes.SteelBlue, Brushes.DarkOrange, Brushes.Crimson };
            string[] ranges = { "|Z| ≤ 1", "1 < |Z| ≤ 2", "2 < |Z| ≤ 3", "|Z| > 3" };
            PlotLegend.Inlines.Clear();
            void Key(string text, Brush brush) =>
                PlotLegend.Inlines.Add(new System.Windows.Documents.Run(text + "    ") { Foreground = brush });
            if (bands)
            {
                for (int i = 0; i < ranges.Length; i++) Key("● " + ranges[i], colors[i]);
                PlotLegend.ToolTip = "Tính trên kết quả có Z-score. Dưới mỗi máy là số có Z-score / tổng số.";
            }
            else if (recovery)
            {
                Key("● Lỗi lần đầu", Brushes.SlateBlue);
                Key("● Còn lỗi", Brushes.Crimson);
                Key("* Chưa xác nhận đạt", Brushes.DarkOrange);
                PlotLegend.ToolTip = "Theo dõi nhóm xét nghiệm, mức QC và LOT có lần đầu không đạt. Dấu * chỉ lần cuối cảnh báo hoặc chưa đánh giá. Không phản ánh phê duyệt.";
            }
            else
            {
                Key("● Lỗi", Brushes.Crimson);
                Key("● Cảnh báo", Brushes.DarkOrange);
                Key("━ Tỷ lệ lỗi 30 ngày trước", Brushes.RoyalBlue);
                PlotLegend.ToolTip = "Tỷ lệ lỗi = số không đạt / số đã đánh giá. Cảnh báo được tính riêng.";
            }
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
                Place(new Rectangle { Width = step, Height = IqcHeight, Fill = Brushes.AliceBlue },
                    left + selected * step, 0);
            double Y(double value) => top + height * (1 - value / scale);
            for (int i = 0; i <= ticks; i++)
            {
                double value = scale * i / ticks;
                double y = Y(value);
                Label(recovery ? $"{value:0}" : $"{value:0.##}%", left / 2, y - 7, left, Brushes.SlateGray);
                Connect(left, y, width - right, y, Brushes.Gainsboro, 1);
            }
            double bar = Math.Min(30, step * .4);
            for (int i = 0; i < columns.Length; i++)
            {
                var c = columns[i];
                double x = left + step * (i + .5);
                string tip = c.Summary;
                string caption;
                Brush ink = Brushes.SlateGray;
                void Block(double center, double w, double offset, double amount, Brush fill)
                {
                    if (amount <= 0) return;
                    double y = Y(offset + amount);
                    Place(new Rectangle { Width = w, Height = Y(offset) - y, Fill = fill }, center - w / 2, y);
                }
                if (c.Total == 0 || (bands ? c.Scored : c.Evaluated) == 0)
                {
                    caption = c.Total == 0 ? "Chưa QC" : bands ? "Thiếu Z" : "Chờ ĐG";
                    Place(new Rectangle { Width = bar, Height = height, Fill = Brushes.LightSlateGray, Opacity = .16 },
                        x - bar / 2, top);
                }
                else if (recovery)
                {
                    double w = bar * .46;
                    Block(x - w * .6, w, 0, c.FirstFailures, Brushes.SlateBlue);
                    Block(x + w * .6, w, 0, c.Remaining, Brushes.Crimson);
                    caption = $"{c.FirstFailures} → {c.Remaining}" + (c.Unconfirmed > 0 ? " *" : "");
                    ink = c.Remaining > 0 ? Brushes.Crimson : c.Unconfirmed > 0 ? Brushes.DarkOrange : Brushes.SeaGreen;
                    tip += $"\nLỗi lần đầu: {c.FirstFailures} · Còn lỗi: {c.Remaining} · Cảnh báo hoặc chờ đánh giá: {c.Unconfirmed}";
                }
                else if (bands)
                {
                    double offset = 0;
                    for (int b = 0; b < 4; b++)
                    {
                        double percent = 100.0 * c.Bands[b] / c.Scored;
                        Block(x, bar, offset, percent, colors[b]);
                        offset += percent;
                        tip += $"\n{ranges[b]}: {c.Bands[b]} ({percent:0.#}%)";
                    }
                    caption = $"{c.Scored}/{c.Total} Z";
                    tip += $"\nThiếu Z-score: {c.Total - c.Scored}";
                }
                else
                {
                    double failed = 100 * c.ErrorRate!.Value;
                    Block(x, bar, 0, failed, Brushes.Crimson);
                    Block(x, bar, failed, 100 * c.WarningRate, Brushes.DarkOrange);
                    caption = $"{failed:0.#}%";
                    ink = failed > 0 ? Brushes.Crimson : Brushes.SeaGreen;
                    tip += $"\nLỗi: {c.ErrorRate:P2} · Cảnh báo: {c.WarningRate:P2}";
                }
                if (!recovery && !bands)
                    tip += "\nTỷ lệ lỗi 30 ngày trước: " + (c.Baseline?.ToString("P2") ?? "Chưa có dữ liệu");
                Label(c.Name, x, top + height + 4, step - 3, Brushes.MidnightBlue);
                Label(caption, x, top + height + 20, step, ink);
                int index = i;
                var hit = new Border { Width = step, Height = IqcHeight, Background = Brushes.Transparent,
                    Cursor = System.Windows.Input.Cursors.Hand, ToolTip = tip };
                hit.MouseLeftButtonUp += (_, _) => ScorePicker.SelectedIndex = index;
                Place(hit, x - step / 2, 0);
            }
            if (bands || recovery) return;
            double? previous = null;
            for (int i = 0; i < columns.Length; i++)
            {
                if (columns[i].Baseline is not double rate) { previous = null; continue; }
                double x = left + step * (i + .5), y = Y(rate * 100);
                if (previous.HasValue) Connect(x - step, previous.Value, x, y, blue, 2);
                Place(new Ellipse { Width = 8, Height = 8, Fill = blue, Stroke = Brushes.White,
                    IsHitTestVisible = false }, x - 4, y - 4);
                previous = y;
            }
        }
    }
}
