using System;
using System.Data;
using System.Windows;
using System.Windows.Forms.Integration;
using Microsoft.Reporting.WinForms;

namespace QC_Management.Views
{
    public sealed class ExternalScheduleReportWindow : Window
    {
        private readonly ReportViewer _viewer;
        public ExternalScheduleReportWindow(DataTable data, bool monthly, string reportTitle)
        {
            ArgumentNullException.ThrowIfNull(data);
            Title = reportTitle;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            WindowState = WindowState.Maximized;
            _viewer = new ReportViewer { ProcessingMode = ProcessingMode.Local, Dock = System.Windows.Forms.DockStyle.Fill };
            Content = new WindowsFormsHost { Child = _viewer };
            _viewer.LocalReport.ReportEmbeddedResource = monthly
                ? "QC_Management.Report.ExternalMonthlyScheduleReport.rdlc"
                : "QC_Management.Report.ExternalAnnualScheduleReport.rdlc";
            _viewer.LocalReport.DataSources.Add(new ReportDataSource("DataSet1", data));
            _viewer.LocalReport.SetParameters(new[] { new ReportParameter("ReportTitle", reportTitle) });
            _viewer.SetDisplayMode(DisplayMode.PrintLayout);
            _viewer.ZoomMode = ZoomMode.FullPage;
            Loaded += (_, _) => _viewer.RefreshReport();
            Closed += (_, _) => _viewer.Dispose();
        }
    }
}
