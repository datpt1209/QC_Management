using QC_Management.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QC_Management.Views
{
    public partial class SigmaHistoryView : UserControl
    {
        public sealed record Choice(string Id, string Label);
        private Dictionary<int, int> _deviceRanks = new();
        private List<SigmaResult> _all = new();
        private SigmaResult[] _filtered = Array.Empty<SigmaResult>();
        private bool _busy;
        private int _request;

        public SigmaHistoryView()
        {
            InitializeComponent();
            Loaded += Reload;
            Unloaded += (_, _) => _request++;
        }

        private void ChangeSource(object sender, RoutedEventArgs e)
        {
            if (IsLoaded && !_busy) Reload(sender, e);
        }

        private void Clear(object sender, RoutedEventArgs e)
        {
            _busy = true;
            From.SelectedDate = Until.SelectedDate = null;
            Machines.SelectedIndex = Tests.SelectedIndex = Levels.SelectedIndex = -1;
            _busy = false;
            Reload(sender, e);
        }

        private async void Reload(object sender, RoutedEventArgs e)
        {
            int request = ++_request;
            var start = From.SelectedDate;
            var end = Until.SelectedDate;
            bool legacy = Origin.SelectedIndex == 1;
            _all.Clear();
            _filtered = Array.Empty<SigmaResult>();
            Results.ItemsSource = null;
            OpenButton.IsEnabled = false;
            Status.Text = "Đang tải…";
            Draw();
            if (start > end) { Status.Text = "Khoảng ngày không hợp lệ."; return; }
            try
            {
                var (rows, ranks) = await Task.Run(async () =>
                {
                    using var db = new QcManagmentContext();
                    var data = legacy ? await SigmaHistoryViewModel.Legacy(db, start, end) :
                        await SigmaHistoryViewModel.Approved(db, start, end);
                    return (data, await DeviceUsage.RanksAsync(db));
                });
                if (request != _request) return;
                _deviceRanks = ranks;
                _all = rows.OrderByDescending(r => r.End).ThenByDescending(r => r.ReviewId).ToList();
                Filter(this, e);
            }
            catch (Exception ex) { if (request == _request) Status.Text = SigmaReviews.Error(ex); }
        }

        private string Options(ComboBox picker, IEnumerable<Choice> list, string all)
        {
            string selected = picker.SelectedValue as string ?? "";
            var choices = list.DistinctBy(c => c.Id)
                .OrderBy(c => picker == Machines && int.TryParse(c.Id, out int id)
                    ? _deviceRanks.GetValueOrDefault(id, int.MaxValue) : int.MaxValue)
                .ThenBy(c => c.Label).Prepend(new Choice("", all)).ToArray();
            picker.ItemsSource = choices;
            picker.SelectedValue = choices.Any(c => c.Id == selected) ? selected : "";
            return picker.SelectedValue as string ?? "";
        }

        private void Filter(object sender, RoutedEventArgs e)
        {
            if (_busy || Results == null) return;
            _busy = true;
            try
            {
                string device = Options(Machines, _all.Select(r => new Choice(r.DeviceId.ToString(), r.Device)), "Tất cả thiết bị");
                var rows = _all.Where(r => device == "" || r.DeviceId.ToString() == device);
                string test = Options(Tests, rows.Select(r => new Choice(r.TestId.ToString(), r.Test)), "Tất cả xét nghiệm");
                rows = rows.Where(r => test == "" || r.TestId.ToString() == test);
                string level = Options(Levels, rows.Where(r => r.Item.Score.HasValue)
                    .Select(r => new Choice(r.LevelKey, r.Level)), "Tất cả Level");
                _filtered = rows.Where(r => level == "" || r.LevelKey == level).ToArray();
                Results.ItemsSource = _filtered;
                Results.SelectedItem = _filtered.FirstOrDefault();
                Status.Text = $"{_filtered.Length} dòng · " + (Origin.SelectedIndex == 0 ?
                    "Hồ sơ đã duyệt" : "Chưa xác nhận · Không dùng trên Dashboard");
                Draw();
            }
            finally { _busy = false; }
        }

        private void SelectRow(object sender, SelectionChangedEventArgs e)
        {
            if (Plot != null) Draw();
        }

        private void Resize(object sender, SizeChangedEventArgs e) => Draw();

        private void Draw()
        {
            Plot.Children.Clear();
            Legend.Children.Clear();
            ChartLabel.Text = "Chọn một dòng để xem xu hướng theo Level";
            OpenButton.IsEnabled = false;
            if (Results.SelectedItem is not SigmaResult selected) return;
            OpenButton.IsEnabled = selected.ReviewId > 0;
            var levelFilter = Levels.SelectedValue as string ?? "";
            var periods = _all.Where(r => r.DeviceId == selected.DeviceId && r.TestId == selected.TestId)
                .GroupBy(r => (r.Start, r.End)).OrderBy(g => g.Key.End).ThenBy(g => g.Key.Start)
                .Select(g => SigmaHistoryViewModel.Latest(g).ToArray()).ToArray();
            ChartLabel.Text = $"{selected.Device} · {selected.Test} · {periods.Length} kỳ · Bản mới nhất mỗi kỳ";
            var levels = periods.SelectMany(g => g).Where(r => r.Item.Score.HasValue &&
                (levelFilter == "" || r.LevelKey == levelFilter)).GroupBy(r => r.LevelKey).ToArray();
            if (levels.Length == 0) { ChartLabel.Text += " · Chưa đủ dữ liệu"; return; }
            Plot.MinWidth = 50 + periods.Length * 110;
            double width = Math.Max(Plot.ActualWidth, Plot.MinWidth) - 48;
            double X(int i) => 46 + width * (i + .5) / periods.Length;
            var values = levels.SelectMany(g => g).Select(r => r.Item.Score!.Value).ToArray();
            double min = Math.Min(0, Math.Floor(values.Min())), max = Math.Max(7, Math.Ceiling(values.Max()));
            double Y(double v) => 12 + 120 * (max - v) / (max - min);
            void Put(FrameworkElement el, double x, double y)
            {
                Canvas.SetLeft(el, x);
                Canvas.SetTop(el, y);
                Plot.Children.Add(el);
            }
            foreach (double tick in new[] { min, 3, 6, max }.Distinct())
            {
                var color = tick == 3 ? Brushes.Firebrick : tick == 6 ? Brushes.SeaGreen : Brushes.SlateGray;
                Put(new Line { X2 = width, Stroke = color, Opacity = .4 }, 46, Y(tick));
                Put(new TextBlock { Text = tick.ToString("0.#"), Foreground = color }, 6, Y(tick) - 9);
            }
            for (int i = 0; i < periods.Length; i++)
            {
                var r = periods[i][0];
                Put(new TextBlock { Text = r.End.ToString("dd/MM/yyyy"), Width = 108, TextAlignment = TextAlignment.Center,
                    FontSize = 11, ToolTip = r.Period }, X(i) - 54, 140);
            }
            Brush[] colors = { Brushes.RoyalBlue, Brushes.DarkCyan, Brushes.DarkOrange, Brushes.MediumVioletRed, Brushes.Indigo };
            int n = 0;
            foreach (var level in levels)
            {
                var brush = colors[n++ % colors.Length];
                Legend.Children.Add(new TextBlock { Text = "● " + level.First().Level, Foreground = brush, Margin = new Thickness(0,0,14,0) });
                Point? last = null;
                for (int i = 0; i < periods.Length; i++)
                {
                    var row = periods[i].FirstOrDefault(r => r.LevelKey == level.Key);
                    if (row?.Item.Score is not double score) { last = null; continue; }
                    double x = X(i), y = Y(score);
                    if (last is Point p) Put(new Line { X1 = p.X, Y1 = p.Y, X2 = x, Y2 = y, Stroke = brush,
                        StrokeThickness = 2, IsHitTestVisible = false }, 0, 0);
                    Put(new Ellipse { Width = 11, Height = 11, Fill = brush, Stroke = Brushes.White,
                        ToolTip = row.Details }, x - 5.5, y - 5.5);
                    last = new Point(x, y);
                }
            }
        }

        private void Open(object sender, RoutedEventArgs e)
        {
            if (Results.SelectedItem is not SigmaResult selected || selected.ReviewId <= 0) return;
            try
            {
                var (row, _) = SigmaReviews.Read(selected.ReviewId);
                var data = JsonSerializer.Deserialize<SigmaSnapshot>(row.Payload) ?? throw new InvalidOperationException("Không đọc được hồ sơ.");
                var report = new SigmaReportWindow(data.Rows, row.Device, row.PeriodStart, row.PeriodEnd)
                    { Owner = Window.GetWindow(this) };
                report.Restore(row, false, data);
                report.ShowDialog();
            }
            catch (Exception ex) { MessageBox.Show(SigmaReviews.Error(ex), "Hồ sơ Sigma"); }
        }
    }
}
