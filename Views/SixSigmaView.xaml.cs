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

        private void ShowInputs(object sender, RoutedEventArgs e)
        {
            if (DataContext is not SixSigmaViewModel vm || vm.SelectedMetric?.Inputs == null) return;
            new Window
            {
                Title = "Six Sigma · Nguồn dữ liệu",
                Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = Math.Min(970, SystemParameters.WorkArea.Width),
                Height = Math.Min(660, SystemParameters.WorkArea.Height),
                Background = Brushes.White,
                Content = new ContentControl
                {
                    Content = vm.SelectedMetric,
                    ContentTemplate = (DataTemplate)Resources["SigmaInputsTemplate"],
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
