using Microsoft.Reporting.WinForms;
using QC_Management.Models;
using System;
using System.Data;
using System.Windows;
using System.Windows.Forms.Integration;

namespace QC_Management.Views
{
 public partial class ExternalCorrectiveActionReportWindow : Window
 {
  private readonly ReportViewer _viewer;
  public ExternalCorrectiveActionReportWindow(ExternalError error, ExternalCorrectiveAction action)
  {
   if(error == null) throw new ArgumentNullException(nameof(error));
   if(action == null) throw new ArgumentNullException(nameof(action));
   InitializeComponent();
   _viewer = new ReportViewer {
       ProcessingMode = ProcessingMode.Local, 
       Dock = System.Windows.Forms.DockStyle.Fill };
   Content = new WindowsFormsHost { Child = _viewer };

            WindowState = WindowState.Maximized;
            LoadReport(error, action);
  }
  private void LoadReport(ExternalError error, ExternalCorrectiveAction action)
  {
   var result = error.ExternalResult;
   var table = new DataTable("ExternalCorrectiveActionDataSet");
   string[] cols = { "Hospital","Department","ActionNumber","ErrorId","DetectedAt","DetectedBy","RunBy","ProgramName","RoundName","DeviceName","TestName","SampleBatch","DateRun","ResultValue","ReferenceValue","ZScore","Evaluation","ErrorType","ErrorDescription","RootCause","ImmediateCorrection","CorrectiveAction","PreventiveAction","EffectivenessEvidence","ActionStatus","CreatedBy","CreatedAt","ReviewedBy","ReviewedAt","ApprovalStatus","ApprovedBy","ApprovedAt","ReviewComment" };
   foreach(var col in cols) table.Columns.Add(col, typeof(string));
   var row = table.NewRow();
   row["Hospital"]="BỆNH VIỆN TRIỀU AN"; row["Department"]="KHOA XÉT NGHIỆM";
   row["ActionNumber"]=action.ActionNumber;
   row["ErrorId"]=error.Id.ToString(); row["DetectedAt"]=error.DetectedAt.ToString("dd/MM/yyyy HH:mm");
   row["DetectedBy"]=error.DetectedBy ?? ""; row["RunBy"]=result?.RunBy ?? ""; row["ProgramName"]=result?.ExternalProgram?.Name ?? "";
   row["RoundName"]=result?.ExternalRound?.DisplayName ?? ""; row["DeviceName"]=result?.IdDeviceNavigation?.Name ?? "";
   row["TestName"]=result?.IdTestNavigation?.Name ?? ""; row["SampleBatch"]=$"{result?.Sample ?? ""} / {result?.Batch ?? ""}";
   row["DateRun"]=result?.DateRun.ToString("dd/MM/yyyy") ?? ""; row["ResultValue"]=result?.TempResult ?? "";
   row["ReferenceValue"]=result?.ReferenceText ?? result?.ReferenceValue?.ToString("0.###") ?? "";
   row["ZScore"]=result?.ZScore?.ToString("0.###") ?? ""; row["Evaluation"]=result?.Evaluation ?? "";
   row["ErrorType"]=error.ErrorType ?? ""; row["ErrorDescription"]=error.Description ?? "";
   row["RootCause"]=action.RootCause ?? ""; row["ImmediateCorrection"]=action.ImmediateCorrection ?? "";
   row["CorrectiveAction"]=action.CorrectiveActionText ?? ""; row["PreventiveAction"]=action.PreventiveAction ?? "";
   row["EffectivenessEvidence"]=action.EffectivenessEvidence ?? ""; row["ActionStatus"]=action.Status ?? "";
   row["CreatedBy"]=action.CreatedBy ?? ""; row["CreatedAt"]=action.CreatedAt.ToString("dd/MM/yyyy HH:mm");
   row["ReviewedBy"]=action.ApprovedBy ?? ""; row["ReviewedAt"]=action.ApprovedAt?.ToString("dd/MM/yyyy HH:mm") ?? "";
   row["ApprovalStatus"]=action.ApprovalStatus ?? ""; row["ApprovedBy"]=action.ApprovedBy ?? ""; row["ApprovedAt"]=action.ApprovedAt?.ToString("dd/MM/yyyy HH:mm") ?? ""; row["ReviewComment"]=action.ReviewComment ?? "";
   table.Rows.Add(row);
   _viewer.Reset();
   _viewer.LocalReport.ReportEmbeddedResource="QC_Management.Report.ExternalCorrectiveActionReport.rdlc";
   _viewer.LocalReport.DataSources.Clear();
   _viewer.LocalReport.DataSources.Add(new ReportDataSource("DataSet1", table));
   _viewer.SetDisplayMode(DisplayMode.PrintLayout); _viewer.ZoomMode=ZoomMode.FullPage; _viewer.RefreshReport();
  }
 }
}