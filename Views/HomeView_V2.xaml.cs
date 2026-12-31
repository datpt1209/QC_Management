using LiveCharts;
using LiveCharts.Configurations;
using LiveCharts.Dtos;
using LiveCharts.Wpf;
using System.Linq;
using System.Windows.Data;
using System.Windows.Threading;
using QC_Management.Models;
using QC_Management.ViewModels;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QC_Management.Views
{
    /// <summary>
    /// Interaction logic for HomeView.xaml
    /// </summary>
    public partial class HomeView_V2 : UserControl
    {
        public HomeView_V2()
        {
            InitializeComponent();
            Loaded += HomeView_V2_Loaded;
        }
        private void HomeView_V2_Loaded(object? sender, RoutedEventArgs e)
        {
            UpdateChartHeights();
        }
        private void HomeView_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateChartHeights();
        }
        private bool _layoutPending;
        private void ChartArea_SizeChanged(object sender, SizeChangedEventArgs e) => QueueChartLayout();
        private void ChartVisibility_Changed(object sender, DependencyPropertyChangedEventArgs e) => QueueChartLayout();
        private void QueueChartLayout()
        {
            if (_layoutPending || !IsLoaded) return;
            _layoutPending = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                _layoutPending = false;
                UpdateChartHeights();
            }));
        }
        private void UpdateChartHeights()
        {
            if (ChartAreaGrid == null || Chart1Grid == null || Chart2Grid == null ||
                Chart3Grid == null || Chart4Grid == null || DataContext is not HomeViewModel_V2 vm)
                return;
            double available = ChartAreaGrid.ActualHeight;
            if (available <= 0) return;
            // Always reserve three equal chart rows, independent of the QC level count.
            // Four levels use the same row height and scroll vertically.
            double height = Math.Max(1, Math.Floor(available / 3.0 - 30));
            if (Math.Abs(vm.ChartHeight - height) >= 1) vm.ChartHeight = height;
        }
        //private void HomeView_SizeChanged(object sender, System.Windows.SizeChangedEventArgs e)
        //{
        //    var vm = DataContext as HomeViewModel_V2;
        //    if (vm != null)
        //    {
        //        double headerHeight = 130;
        //        double margin = 20;
        //        double availableHeight = e.NewSize.Height - headerHeight - margin;
        //        vm.ChartHeight = availableHeight / 3;

        //        // Cập nhật chiều rộng vùng chart để ViewModel tính SD line length đúng.
        //        // Trừ: cột test list (130) + panel thống kê (130) + margins (~30)
        //        double chartAreaWidth = e.NewSize.Width - 130 - 130 - 30;
        //        if (chartAreaWidth > 0)
        //            vm.ChartAreaWidth = chartAreaWidth;
        //    }
        //}

        private void ChartHorizontal_Loaded(object sender, RoutedEventArgs e)
            => QueueHorizontalChart(sender as CartesianChart, true);

        private void ChartSeries_TargetUpdated(object sender, DataTransferEventArgs e)
        {
            if (ReferenceEquals(e.TargetObject, sender) && e.Property.Name == "Series")
                QueueHorizontalChart(sender as CartesianChart, true);
        }

        private void ChartHorizontal_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (sender is not ScrollViewer scroll || !ReferenceEquals(e.OriginalSource, scroll) ||
                scroll.Content is not CartesianChart chart ||
                (Math.Abs(e.ViewportWidthChange) < .1 && Math.Abs(e.ExtentWidthChange) < .1)) return;

            // Resize keeps the latest result visible if the user was already at the end.
            // A pure offset change (user scrolling to older results) never resets the position.
            var oldScrollable = Math.Max(0, scroll.ScrollableWidth - e.ExtentWidthChange + e.ViewportWidthChange);
            var oldOffset = e.HorizontalOffset - e.HorizontalChange;
            QueueHorizontalChart(chart, oldOffset + 1 >= oldScrollable);
        }

        private void QueueHorizontalChart(CartesianChart? chart, bool followEnd)
        {
            if (chart == null) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (!chart.IsLoaded || FindParent<ScrollViewer>(chart) is not ScrollViewer scroll) return;
                var viewport = scroll.ViewportWidth;
                if (viewport <= 0 || double.IsNaN(viewport) || double.IsInfinity(viewport)) return;

                // Add blank positions to reference lines so the plot fills the viewport
                // even when only a single measurement is present. No fake QC results.
                var pixelsPerPoint = HomeViewModel_V2.CmToPixels(1.4f);
                var naturalWidth = double.IsNaN(chart.Width) ? 0.0 : chart.Width;
                var measuredCount = (int)Math.Round(naturalWidth / pixelsPerPoint);
                var desiredCount = Math.Max(2, Math.Max(measuredCount,
                    (int)Math.Ceiling(viewport / pixelsPerPoint)) + 1);
                if (chart.Series != null)
                    foreach (var series in chart.Series.OfType<LineSeries>())
                    {
                        if (series.Values is not ChartValues<double> reference || reference.Count == 0) continue;
                        var value = reference[0];
                        while (reference.Count < desiredCount) reference.Add(value);
                        while (reference.Count > desiredCount) reference.RemoveAt(reference.Count - 1);
                    }

                // Wait until WPF has applied the new width/extent before scrolling.
                if (followEnd) Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,
                    new Action(() => { if (scroll.IsLoaded) scroll.ScrollToRightEnd(); }));
            }));
        }

        private void ListView_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // find the nearest enclosing ScrollViewer (the one wrapping the ListView)
            var origin = sender as DependencyObject;
            var scroll = FindParent<ScrollViewer>(origin);
            if (scroll != null)
            {
                // scroll amount: adjust divisor to taste (120 is standard Delta)
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta / 3.0);
                e.Handled = true;
            }
        }

        private static T FindParent<T>(DependencyObject child) where T : DependencyObject
        {
            if (child == null) return null;
            DependencyObject parent = VisualTreeHelper.GetParent(child);
            while (parent != null && !(parent is T))
            {
                parent = VisualTreeHelper.GetParent(parent);
            }
            return parent as T;
        }

        // New: route mouse wheel on charts to the outer vertical ScrollViewer so vertical wheel scrolls the charts area.
        private void Chart_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // Prefer the named outer ScrollViewer if available
            var outer = ChartsScrollViewer;
            if (outer == null)
            {
                // fallback: find nearest enclosing ScrollViewer
                outer = FindParent<ScrollViewer>(sender as DependencyObject);
            }

            if (outer != null)
            {
                outer.ScrollToVerticalOffset(outer.VerticalOffset - e.Delta / 3.0);
                e.Handled = true;
            }
        }
    }
}
