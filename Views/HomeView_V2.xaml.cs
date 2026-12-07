using LiveCharts;
using LiveCharts.Configurations;
using LiveCharts.Dtos;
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
            int count = 0;
            foreach (var grid in new[] { Chart1Grid, Chart2Grid, Chart3Grid, Chart4Grid })
                if (grid.Visibility == Visibility.Visible) count++;
            if (count == 0) return;
            double height = Math.Max(140, Math.Min(1200, Math.Floor(available / count - 30)));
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
