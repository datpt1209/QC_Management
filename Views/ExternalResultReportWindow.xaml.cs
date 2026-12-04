using Microsoft.Reporting.WinForms;
using System;
using System.Collections.Generic;
using System.Data;
using System.Windows;
using System.Windows.Forms.Integration;
using QC_Management.Models;

namespace QC_Management.Views
{
    /// <summary>
    /// Interaction logic for ExternalResultReportWindow.xaml
    /// </summary>
    public partial class ExternalResultReportWindow : Window
    {
        private readonly ReportViewer _reportViewer;

        public ExternalResultReportWindow()
        {
            InitializeComponent();

            _reportViewer = new ReportViewer
            {
                ProcessingMode = ProcessingMode.Local,
                Dock = System.Windows.Forms.DockStyle.Fill
            };

            var host = new WindowsFormsHost
            {
                Child = _reportViewer
            };

            Content = host;

            WindowState = WindowState.Maximized;
        }

        public void LoadReport(DataTable dataTable)
        {
            ArgumentNullException.ThrowIfNull(dataTable);

            _reportViewer.Reset();

            _reportViewer.LocalReport.ReportEmbeddedResource =
                "QC_Management.Report.ExternalResulReport.rdlc";

            _reportViewer.LocalReport.DataSources.Clear();

            _reportViewer.LocalReport.DataSources.Add(
                new ReportDataSource("DataSet1", dataTable));

            _reportViewer.SetDisplayMode(DisplayMode.PrintLayout);
            _reportViewer.ZoomMode = ZoomMode.FullPage;
            _reportViewer.RefreshReport();
        }

        public static DataTable CreateReportTable(
            IEnumerable<ExternalResult> results,
            string programName,
            string deviceName,
            string batch,
            IReadOnlyDictionary<int, string>? processingStates = null)
        {
            ArgumentNullException.ThrowIfNull(results);

            var table = new DataTable("ExternalResultDataSet");

            table.Columns.Add("ProgramName", typeof(string));
            table.Columns.Add("Batch", typeof(string));
            table.Columns.Add("DateRun", typeof(string));
            table.Columns.Add("ReceivedAt", typeof(string));
            table.Columns.Add("Sample", typeof(string));
            table.Columns.Add("DeviceName", typeof(string));
            table.Columns.Add("TestName", typeof(string));
            table.Columns.Add("Unit", typeof(string));
            table.Columns.Add("TempResult", typeof(string));
            table.Columns.Add("ReferenceValue", typeof(string));
            table.Columns.Add("SigmaP", typeof(string));
            table.Columns.Add("ZScore", typeof(string));
            table.Columns.Add("Evaluation", typeof(string));
            table.Columns.Add("Notes", typeof(string));
            table.Columns.Add("ProcessingStatus", typeof(string));

            foreach (var result in results)
            {
                var row = table.NewRow();

                row["ProgramName"] = programName;
                row["Batch"] = batch ?? string.Empty;
                row["DateRun"] = result.DateRun.ToString("dd/MM/yyyy");
                row["ReceivedAt"] = result.ReceivedAt?.ToString("dd/MM/yyyy")
                    ?? string.Empty;
                row["Sample"] = result.Sample ?? string.Empty;
                row["DeviceName"] = deviceName;
                row["TestName"] = result.IdTestNavigation?.Name
                    ?? string.Empty;
                row["Unit"] =
                    result.IdTestNavigation?.IdUnitTableNavigation?.Name
                    ?? string.Empty;
                row["TempResult"] = result.TempResult ?? string.Empty;
                row["ReferenceValue"] =
                    !string.IsNullOrWhiteSpace(result.ReferenceText)
                        ? result.ReferenceText
                        : result.ReferenceValue?.ToString("0.###")
                            ?? string.Empty;
                row["SigmaP"] =
                    result.SigmaP?.ToString("0.###")
                    ?? string.Empty;
                row["ZScore"] =
                    result.ZScore?.ToString("0.###")
                    ?? string.Empty;
                row["Evaluation"] = result.Evaluation ?? string.Empty;
                row["Notes"] = result.Notes ?? string.Empty;
                var processingText =
                    processingStates != null && processingStates.TryGetValue(result.Id, out var processingStatus)
                        ? processingStatus
                        : string.Equals(result.Evaluation, "Đạt", StringComparison.OrdinalIgnoreCase)
                            ? string.Empty
                            : "Chưa xử lý";
                row["ProcessingStatus"] = string.IsNullOrWhiteSpace(result.Notes)
                    ? processingText
                    : string.IsNullOrWhiteSpace(processingText)
                        ? $"Ghi chú: {result.Notes}"
                        : $"{processingText}{Environment.NewLine}Ghi chú: {result.Notes}";

                table.Rows.Add(row);
            }

            return table;
        }
    }
}
