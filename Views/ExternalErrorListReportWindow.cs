using System;
using System.Data;
using System.Windows;
using System.Windows.Forms.Integration;
using Microsoft.Reporting.WinForms;

namespace QC_Management.Views
{
    public sealed class ExternalErrorListReportWindow : Window
    {
        private readonly ReportViewer _viewer;
        public ExternalErrorListReportWindow(DataTable data, string scope)
        {
            ArgumentNullException.ThrowIfNull(data);
            Title = "Báo cáo danh sách lỗi ngoại kiểm";
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            WindowState = WindowState.Maximized;
            _viewer = new ReportViewer { ProcessingMode = ProcessingMode.Local, Dock = System.Windows.Forms.DockStyle.Fill };
            Content = new WindowsFormsHost { Child = _viewer };
            _viewer.LocalReport.ReportEmbeddedResource = "QC_Management.Report.ExternalErrorListReport.rdlc";
            _viewer.LocalReport.DataSources.Add(new ReportDataSource("DataSet1", data));
            _viewer.LocalReport.SetParameters(new[] { new ReportParameter("ReportTitle", "DANH SÁCH LỖI NGOẠI KIỂM"), new ReportParameter("FilterScope", scope) });
            _viewer.SetDisplayMode(DisplayMode.PrintLayout);
            _viewer.ZoomMode = ZoomMode.FullPage;
            Loaded += (_, _) => _viewer.RefreshReport();
            Closed += (_, _) => _viewer.Dispose();
        }
    }
}
