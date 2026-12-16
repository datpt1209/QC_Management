using Microsoft.Reporting.WinForms;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace QC_Management.Views
{
    public partial class SigmaReportWindow : Window
    {
        private readonly IReadOnlyList<SigmaReportItem> _items;
        private readonly string _deviceName;
        private readonly DateTime _periodStart;
        private readonly DateTime _periodEnd;

        public sealed class Plan
        {
            public string Identity { get; init; } = "";
            public string Hint { get; init; } = "";
            public string Action { get; set; } = "";
            public string Owner { get; set; } = "";
            public string Deadline { get; set; } = "";
            public string Ticket { get; set; } = "";
            public bool HasInput => new[] { Action, Owner, Deadline, Ticket }.Any(s => !string.IsNullOrWhiteSpace(s));
            public override string ToString() =>
                $"{Identity} — {TextOrBlank(Action)}  ·  Phụ trách {TextOrBlank(Owner)}  ·  Hạn {TextOrBlank(Deadline)}  ·  Phiếu {TextOrBlank(Ticket)}";
        }

        private readonly List<Plan> _plans;
        private static string TextOrBlank(string? text) => string.IsNullOrWhiteSpace(text) ? "...................." : text.Trim();

        private static Plan MakePlan(IGrouping<string, SigmaReportItem> group)
        {
            var first = group.First();
            var lowest = group.Where(i => i.Score.HasValue).OrderBy(i => i.Score).FirstOrDefault();
            var hints = new List<string>();
            if (group.Any(i => !i.Score.HasValue)) hints.Add("Rà soát dữ liệu còn thiếu");
            if (lowest != null)
            {
                hints.Add($"{lowest.Level} · σ {lowest.Sigma}");
                if (lowest.Score < 3) hints.Add(lowest.ReviewHint);
                else if (lowest.Score < 4) hints.Add("Đối chiếu quy tắc và tần suất IQC với SOP");
            }
            return new Plan
            {
                Identity = $"{group.Key}. {first.DeviceName} · {first.TestName}",
                Hint = string.Join(" · ", hints)
            };
        }

        private void EditReview_Click(object sender, RoutedEventArgs e)
        {
            PreviewHost.Visibility = Visibility.Collapsed;
            Toolbar.Visibility = Visibility.Collapsed;
            ReviewPanel.Visibility = Visibility.Visible;
        }

        private void ApplyReview_Click(object sender, RoutedEventArgs e)
        {
            if (!Plans.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell, true) ||
                !Plans.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true)) return;
            var incomplete = _plans.FirstOrDefault(p => p.HasInput && string.IsNullOrWhiteSpace(p.Action));
            if (incomplete != null)
            {
                Plans.ScrollIntoView(incomplete);
                MessageBox.Show($"Vui lòng nhập hành động cho {incomplete.Identity}.", "Kế hoạch cải tiến");
                return;
            }
            SetReportParameters();
            ReviewPanel.Visibility = Visibility.Collapsed;
            Toolbar.Visibility = Visibility.Visible;
            PreviewHost.Visibility = Visibility.Visible;
            ReportViewer.RefreshReport();
        }

        public SigmaReportWindow(
            IReadOnlyList<SigmaReportItem> items,
            string deviceName,
            DateTime periodStart,
            DateTime periodEnd)
        {
            InitializeComponent();

            _items = items;
            var pairs = items.GroupBy(i => i.Seq).ToList();
            _plans = pairs.Select(MakePlan).ToList();
            Plans.ItemsSource = _plans;
            int low = pairs.Count(g => g.Any(i => i.Score < 3));
            int missing = pairs.Count(g => g.Any(i => !i.Score.HasValue));
            Notes.Text = $"Trong {pairs.Count} cặp máy–xét nghiệm, có {low} cặp có ít nhất một Level dưới 3 Sigma. " +
                $"Có {missing} cặp thiếu một phần hoặc toàn bộ dữ liệu.";
            _deviceName = deviceName;
            _periodStart = periodStart;
            _periodEnd = periodEnd;

            Loaded += SigmaReportWindow_Loaded;
        }

        private void SigmaReportWindow_Loaded(
            object sender,
            RoutedEventArgs e)
        {
            ReportViewer.LocalReport.ReportEmbeddedResource =
                "QC_Management.Report.SigmaReport.rdlc";

            var dataSource = new ReportDataSource(
                "DataSet1",
                _items);

            ReportViewer.LocalReport.DataSources.Clear();
            ReportViewer.LocalReport.DataSources.Add(dataSource);

            SetReportParameters();
            ReportViewer.SetDisplayMode(DisplayMode.PrintLayout);
            ReportViewer.ZoomMode = ZoomMode.PageWidth;
            ReportViewer.RefreshReport();
        }

        private void SetReportParameters()
        {
            string actions = string.Join(Environment.NewLine, _plans.Where(p => p.HasInput));
            ReportViewer.LocalReport.SetParameters(new[]
            {
                new ReportParameter(
                    "DeviceName",
                    _deviceName),

                new ReportParameter(
                    "Period",
                    $"{_periodStart:dd/MM/yyyy} - {_periodEnd:dd/MM/yyyy}"),

                new ReportParameter(
                    "CalculationInfo",
                    _items[0].Trace),
                new ReportParameter("ReviewNotes", TextOrBlank(Notes.Text)),
                new ReportParameter("StrategyText", TextOrBlank(Strategy.Text)),
                new ReportParameter("ActionText", TextOrBlank(actions)),
                new ReportParameter("ConclusionText", TextOrBlank(Conclusion.Text))
            });
        }

        private void PrintReport_Click(
            object sender,
            RoutedEventArgs e)
        {
            ReportViewer.PrintDialog();
        }

        private void ExportPdf_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                var bytes = ReportViewer.LocalReport.Render(
                    "PDF",
                    null,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _);

                var dialog = new SaveFileDialog
                {
                    FileName =
                        $"SigmaReport_{DateTime.Now:yyyyMMdd_HHmmss}.pdf",
                    Filter = "PDF file|*.pdf"
                };

                if (dialog.ShowDialog() == true)
                {
                    File.WriteAllBytes(dialog.FileName, bytes);

                    MessageBox.Show(
                        "Xuất báo cáo PDF thành công.",
                        "Báo cáo Six Sigma",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Xuất báo cáo thất bại: {ex.Message}",
                    "Báo cáo Six Sigma",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void Close_Click(
            object sender,
            RoutedEventArgs e)
        {
            Close();
        }
    }
}