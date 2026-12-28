using LiveCharts.Wpf;
using LiveCharts;
using System.ComponentModel;
using System.Collections.Generic;
using System.Linq;
using System;
using QC_Management.Models;
using QC_Management.ViewModels;
using System.Windows;


namespace QC_Management.Views
{
    /// <summary>
    /// Interaction logic for UserControl_CustomersTooltip.xaml
    /// </summary>
    public partial class CustomersTooltip : IChartTooltip
    {
        private TooltipData _data;
        public CustomersTooltip()
        {
            InitializeComponent();
            //DataContext = this;
        }
        public static readonly DependencyProperty SelectedFilterProperty =
            DependencyProperty.Register(
                nameof(SelectedFilter),
                typeof(string),
                typeof(CustomersTooltip),
                new PropertyMetadata(null));


        private string _selectedFilter;
        public string SelectedFilter
        {
            get => (string)GetValue(SelectedFilterProperty);
            set
            {
                SetValue(SelectedFilterProperty, value);
                OnPropertyChanged(nameof(SelectedFilter));
                OnPropertyChanged(nameof(FilteredPoints));
                OnPropertyChanged(nameof(DisplayPoints));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public TooltipData Data
        {
            get { return _data; }
            set
            {
                _data = value;
                OnPropertyChanged("Data");
                OnPropertyChanged("FilteredPoints");
                OnPropertyChanged(nameof(DisplayPoints));
            }
        }

        public TooltipSelectionMode? SelectionMode { get; set; }

        public IEnumerable<DataPointViewModel> FilteredPoints
        {
            get
            {
                if (_data == null) return null;
                return _data.Points.Where(p => p.Series.Title == "result");
            }
        }

        public IEnumerable<TooltipDisplayModel> DisplayPoints
        {
            get
            {
                if (_data == null) yield break;

                var interestingTitles = new[] { "result", "excluded" };

                foreach (var point in _data.Points.Where(p => interestingTitles.Contains(p.Series?.Title)))
                {
                    var chartPoint = point.ChartPoint;
                    if (chartPoint == null) continue;

                    Result result = null;

                    // Trường hợp 1: điểm bình thường — Instance là Result
                    result = chartPoint.Instance as Result;

                    // Trường hợp 2: điểm excluded — Instance là ExcludedResult
                    if (result == null)
                    {
                        var ex = chartPoint.Instance as HomeViewModel_V2.ExcludedResult;
                        result = ex?.Source;
                    }

                    if (result == null) continue;

                    var detail = result.IdControlDetailNavigation;
                    yield return new TooltipDisplayModel
                    {
                        Lot = detail?.Lot ?? detail?.IdControlInfoNavigation?.Lot,
                        AppliedSummary = (string.IsNullOrEmpty(result.ChartChange) ? "" : result.ChartChange + "\n") +
                            (result.AppliedMean.HasValue || result.AppliedSd.HasValue
                            ? $"Đã áp dụng · Mean {result.AppliedMean?.ToString("G6") ?? "—"} · SD {result.AppliedSd?.ToString("G6") ?? "—"}"
                            : "Không có Mean/SD lịch sử cho kết quả này."),
                        ScoreSummary = $"Z-score: {result.ZScore:0.##} ({result.ChartScoreSource})" +
                            (result.IsExclude == true ? " · Đã loại trừ" : ""),
                        DateRun = result.DateRun,
                        Result1 = result.Result1,
                        Time = result.Time,
                        WestgardErrors = result.WestgardRule
                    };
                }
            }
        }

        protected virtual void OnPropertyChanged(string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
    public class TooltipDisplayModel
    {
        public string AppliedSummary { get; set; } = "";
        public string ScoreSummary { get; set; } = "";
        public string Lot { get; set; }
        public DateTime DateRun { get; set; }
        public double? Result1 { get; set; }
        public TimeSpan? Time { get; set; }
        public string WestgardErrors { get; set; }
    }
}