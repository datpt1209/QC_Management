using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using QC_Management.ViewModels;
using DecisionData = QC_Management.ViewModels.SixSigmaViewModel.DecisionData;

namespace QC_Management.Views
{
    public partial class SixSigmaView : UserControl
    {
        public SixSigmaView() => InitializeComponent();

        private void OpenArchive(object sender, RoutedEventArgs e) =>
            new SigmaArchive { Owner = Window.GetWindow(this) }.ShowDialog();

        private void ShowInputs(object sender, RoutedEventArgs e)
        {
            if (DataContext is not SixSigmaViewModel vm || vm.SelectedMetric?.Inputs == null) return;
            var row = vm.SelectedMetric;
            var draft = row.Inputs with { Eqa = row.Inputs.Eqa.Select(x => x with { }).ToArray() };
            var copy = new SigmaMetricRow(row.Metric, row.DeviceName, row.TestName)
                { Inputs = draft, LevelName = row.LevelName };
            OpenReport("Nguồn dữ liệu", "SigmaInputsTemplate", copy);
        }

        private void ApplySigmaInputs(object sender, RoutedEventArgs e)
        {
            if (DataContext is not SixSigmaViewModel vm || sender is not Button button ||
                button.DataContext is not SigmaMetricRow row || row.Inputs == null) return;
            var owner = Window.GetWindow(button);
            try
            {
                vm.ApplyInputs(row, row.Inputs);
                owner.Close();
            }
            catch (InvalidOperationException ex) { MessageBox.Show(owner, ex.Message, "Six Sigma"); }
        }

        private void ResetTea(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is ComboBox list) list.SelectedIndex = -1;
        }

        private void ShowTrend(object sender, RoutedEventArgs e)
        {
            if (DataContext is SixSigmaViewModel vm && vm.SelectedMetric is SigmaMetricRow row && row.Inputs != null)
                OpenReport("Xu hướng theo tháng", "TrendTemplate", new SigmaTrend(row, row.Inputs));
        }

        private void OpenReport(string title, string template, object data)
        {
            new Window
            {
                Title = "Six Sigma · " + title,
                Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = Math.Min(970, SystemParameters.WorkArea.Width),
                Height = Math.Min(660, SystemParameters.WorkArea.Height),
                Background = Brushes.White,
                Content = new ContentControl
                {
                    Content = data,
                    ContentTemplate = (DataTemplate)Resources[template],
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Stretch,
                    Margin = new Thickness(20)
                }
            }.ShowDialog();
        }

        private void ExpandDecision(object sender, RoutedEventArgs e)
        {
            var host = new ContentControl
            {
                Content = DataContext,
                ContentTemplate = (DataTemplate)Resources["DecisionTemplate"],
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Margin = new Thickness(16)
            };
            new Window
            {
                Title = "Six Sigma · Biểu đồ quyết định phương pháp",
                Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = Math.Min(1080, SystemParameters.WorkArea.Width),
                Height = Math.Min(760, SystemParameters.WorkArea.Height),
                Background = Brushes.White, Content = host
            }.ShowDialog();
        }
    }

    public sealed class SigmaTrendCanvas : Canvas
    {
        public SigmaTrendCanvas()
        {
            Loaded += (_, _) => Draw();
            SizeChanged += (_, _) => Draw();
            DataContextChanged += (_, _) => Draw();
        }

        private void Draw()
        {
            Children.Clear();
            if (DataContext is not SigmaTrend trend || trend.Months.Count == 0) return;
            var months = trend.Months;
            MinWidth = 48 + months.Count * 74;
            if (ActualWidth < MinWidth || ActualHeight < 100) return;
            var values = months.Where(m => m.Sigma.HasValue).Select(m => m.Sigma!.Value).ToArray();
            double low = Math.Min(0, Math.Floor(values.DefaultIfEmpty().Min()));
            double high = Math.Max(7, Math.Ceiling(values.DefaultIfEmpty().Max()));
            double Y(double v) => 23 + (high - v) / (high - low) * (ActualHeight - 62);
            void Label(string value, double x, double y, double width, Brush color)
            {
                var text = new TextBlock { Text = value, Width = width, TextAlignment = TextAlignment.Center,
                    FontSize = 12, Foreground = color };
                SetLeft(text, x - width / 2);
                SetTop(text, y);
                Children.Add(text);
            }
            double lastY = double.NegativeInfinity;
            foreach (double tick in new[] { high, 6d, 5d, 4d, 3d, 0d, low }.Distinct())
            {
                double y = Y(tick);
                Brush color = tick == 3 ? Brushes.Crimson : tick == 6 ? Brushes.SeaGreen : Brushes.SlateGray;
                Children.Add(new Line { X1 = 44, X2 = ActualWidth, Y1 = y, Y2 = y, Stroke = color,
                    Opacity = tick == 3 || tick == 6 ? .65 : .18 });
                if (y - lastY < 15) continue;
                Label(tick.ToString("0"), 21, y - 8, 42, color);
                lastY = y;
            }
            Point? previous = null;
            for (int i = 0; i < months.Count; i++)
            {
                var m = months[i];
                double x = 44 + (i + .5) * (ActualWidth - 44) / months.Count;
                Label(m.Label, x, ActualHeight - 26, 74, Brushes.SlateGray);
                if (m.Sigma is not double value)
                {
                    Label("—", x, Y(low) - 19, 60, Brushes.Gray);
                    previous = null;
                    continue;
                }
                double y = Y(value);
                if (previous is Point p)
                    Children.Add(new Line { X1 = p.X, Y1 = p.Y, X2 = x, Y2 = y,
                        Stroke = Brushes.SteelBlue, StrokeThickness = 2 });
                previous = new Point(x, y);
                var color = value < 3 ? Brushes.Crimson : value >= 6 ? Brushes.SeaGreen : Brushes.SteelBlue;
                var dot = new Ellipse { Width = 10, Height = 10, Fill = m.Partial ? Brushes.White : color,
                    Stroke = color, StrokeThickness = 2, ToolTip = $"{m.Label} · σ {m.Value} · {m.Status}" };
                SetLeft(dot, x - 5);
                SetTop(dot, y - 5);
                Children.Add(dot);
                Label(m.Value, x, y - 23, 72, color);
            }
        }
    }

    public sealed class SigmaDecisionCanvas : Canvas
    {
        public SigmaDecisionCanvas()
        {
            SizeChanged += (_, _) => Draw();
            DataContextChanged += (_, _) => Draw();
            Loaded += (_, _) => Draw();
        }

        private void Put(FrameworkElement element, double x, double y)
        {
            SetLeft(element, x);
            SetTop(element, y);
            Children.Add(element);
        }

        private void Draw()
        {
            Children.Clear();
            if (DataContext is not DecisionData data || ActualWidth < 180 || ActualHeight < 140) return;
            const double left = 38, top = 23;
            double width = ActualWidth - left - 20, height = ActualHeight - top - 43;
            var points = data.Points;
            double maxX = Math.Max(40, Math.Ceiling(points.Select(r => r.NormalCv).DefaultIfEmpty().Max() / 10) * 10);
            double maxY = Math.Max(100, Math.Ceiling(points.Select(r => r.NormalBias).DefaultIfEmpty().Max() / 20) * 20);
            double X(double cv) => left + width * (cv / maxX);
            double Y(double bias) => top + height * (1 - bias / maxY);
            void Label(string text, double x, double y, double w) =>
                Put(new TextBlock { Text = text, Width = w, FontSize = 11, Foreground = Brushes.SlateGray,
                    TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }, x - w / 2, y);
            void Segment(double x1, double y1, double x2, double y2, Brush brush) =>
                Put(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = brush, StrokeThickness = 1 }, 0, 0);

            Put(new Rectangle { Width = width, Height = height, Fill = Brushes.MistyRose }, left, top);
            // Normalized axes in percent: sigma = (100 - y) / x.
            Brush[] zones = { Brushes.PapayaWhip, Brushes.LemonChiffon, Brushes.LightBlue, Brushes.Honeydew };
            for (int sigma = 3; sigma <= 6; sigma++)
            {
                double intercept = X(100.0 / sigma);
                Put(new Polygon
                {
                    Points = new PointCollection { new Point(left, Y(100)), new Point(intercept, Y(0)), new Point(left, Y(0)) },
                    Fill = zones[sigma - 3]
                }, 0, 0);
                Segment(left, Y(100), intercept, Y(0), Brushes.SlateGray);
            }
            for (int i = 0; i <= 4; i++)
            {
                double x = X(maxX * i / 4), y = Y(maxY * i / 4);
                Segment(x, top, x, Y(0), Brushes.LightGray);
                Segment(left, y, X(maxX), y, Brushes.LightGray);
                Label($"{maxX * i / 4:0.#}", x, Y(0) + 3, 42);
                Label($"{maxY * i / 4:0.#}", left / 2, y - 8, left);
            }
            Label("|Bias| / TEa (%)", left + 41, 1, 96);
            Label("CV / TEa (%)", left + width / 2, Y(0) + 22, 140);

            double radius = ActualWidth > 500 ? 6 : 4;
            foreach (var row in points.OrderBy(p => p == data.Selected))
            {
                double x = X(row.NormalCv), y = Y(row.NormalBias);
                int kind = Array.IndexOf(data.LevelIds, row.Metric.IdLevel) % 4;
                Shape mark = kind switch
                {
                    0 => new Ellipse(),
                    1 => new Rectangle(),
                    2 => new Rectangle { RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(45) },
                    _ => new Polygon { Stretch = Stretch.Fill, Points = new PointCollection
                        { new Point(0, 10), new Point(5, 0), new Point(10, 10) } }
                };
                mark.Width = mark.Height = radius * 2;
                mark.Fill = row.SigmaBrush;
                mark.Stroke = Brushes.White;
                if (row == data.Selected)
                    Put(new Ellipse { Width = radius * 2 + 8, Height = radius * 2 + 8, Stroke = Brushes.MidnightBlue,
                        StrokeThickness = 2, IsHitTestVisible = false }, x - radius - 4, y - radius - 4);
                var hit = new Border { Background = Brushes.Transparent, Width = radius * 2 + 4, Height = radius * 2 + 4,
                    Child = mark, ToolTip = row.PointTip, Cursor = Cursors.Hand };
                hit.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    var nearby = points.Where(p => Math.Abs(X(p.NormalCv) - x) <= radius &&
                        Math.Abs(Y(p.NormalBias) - y) <= radius).ToArray();
                    if (nearby.Length == 1) { data.Select(row); return; }
                    var menu = new ContextMenu { PlacementTarget = hit };
                    foreach (var point in nearby)
                    {
                        var item = new MenuItem { Header = $"{point.DeviceName} · {point.TestName} · {point.LevelLine}" };
                        item.Click += (_, _) => data.Select(point);
                        menu.Items.Add(item);
                    }
                    menu.IsOpen = true;
                };
                Put(hit, x - radius - 2, y - radius - 2);
            }
        }
    }
}
