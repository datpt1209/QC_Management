using Microsoft.Reporting.WinForms;
using QC_Management.Services;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;

namespace QC_Management.Views
{
    internal static class LotBatchReport
    {
        private static string F(double? x) => LotBatchRow.Fmt(x);
        private static string Range(double? mean, double? sd) => LotBatchRow.Range(mean, sd);
        private static string Lot(LotVerificationScope s) => string.IsNullOrWhiteSpace(s.DetailLot) || s.DetailLot == s.Lot ? s.Lot : $"{s.Lot} / {s.DetailLot}";
        private static string LotLevel(LotVerificationScope s) => $"{Lot(s)}\n{s.Level}";
        private static string Cv(double? mean, double? sd) => mean.HasValue && sd.HasValue && double.IsFinite(mean.Value) && double.IsFinite(sd.Value) && mean.Value != 0 && sd.Value >= 0 ? F(sd.Value / Math.Abs(mean.Value) * 100) : "—";
        private static string Spread(double? mean, double? sd) =>
            $"{Range(mean, sd)}\nKhoảng: {F(sd * 4)}";
        private static string Text(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

        private static DataTable Table(params string[] columns)
        {
            var table = new DataTable();
            foreach (var column in columns) table.Columns.Add(column, typeof(string));
            return table;
        }

        private static DataTable PointsTable(IEnumerable<LotBatchLine> lines)
        {
            var table = Table("TestLot", "Method", "RunDate", "Result", "IQCId", "Excluded", "Reason");
            foreach (var line in lines)
            {
                var v = line.Verification;
                foreach (var p in v.Observations.OrderBy(p => p.Date))
                    table.Rows.Add($"{v.Scope.Test}\n{LotLevel(v.Scope)}", Text(v.Method), p.Date.ToString("dd/MM/yyyy"),
                        p.Value.ToString("G",CultureInfo.CurrentCulture), p.ResultId?.ToString() ?? "Nhập tay", p.Excluded ? "Có" : "Không", Text(p.ExclusionReason));
            }
            return table;
        }

        public static void Print(LotVerificationBatch record, IEnumerable<LotVerificationBatch> history)
        {
            // Report exclusively from the selected immutable saved snapshot, never the editable grid.
            var data = record.Snapshot();
            var rows = data.Lines.OrderBy(l => l.Verification.Scope.Test, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(l => l.Verification.Scope.Level).ThenBy(l => l.Verification.Scope.Lot)
                .ThenBy(l => l.Verification.Scope.DetailLot).ThenBy(l => l.Verification.Scope.DetailId).ToArray();
            var trail = history.Where(h => h.FileId == record.FileId && h.StepNo <= record.StepNo)
                .Append(record).GroupBy(h => h.StepNo).Select(g => g.Last()).OrderBy(h => h.StepNo).ToArray();

            var statistics = Table("TestKey", "TestUnit", "Level", "Lot", "Expiry", "Method", "CountDays", "Mean", "SD", "CV", "Range");
            var limits = Table("TestKey", "TestUnit", "Level", "Lot", "NsxMean", "NsxSD", "NsxCV", "CurrentMean", "CurrentSD", "CurrentCV", "ProposedMean", "ProposedSD", "ProposedCV", "Approach", "Decision");
            var justifications = Table("TestLot", "HistoryValues", "Criteria", "Rationale", "Source");
            var ranges = Table("TestLot", "ManufacturerRange", "CurrentRange", "ProposedRange");
            foreach (var line in rows)
            {
                var v = line.Verification;
                var s = v.Statistics;
                var testKey = $"{v.Scope.TestId}|{v.Scope.Unit}";
                var testUnit = $"{v.Scope.Test}\n({Text(v.Scope.Unit)})";
                statistics.Rows.Add(testKey, testUnit, v.Scope.Level, Lot(v.Scope),
                    v.Scope.ExpirationDate.ToString("dd/MM/yyyy"), Text(v.Method), $"{s.Count} / {s.Days}",
                    F(s.Mean), F(s.Sd), F(s.Cv), Spread(s.Mean, s.Sd));

                // Manufacturer limits come from the recorded reference, not inferred as +/- 2 SD.
                string manufacturerRange = v.ManufacturerLow.HasValue && v.ManufacturerHigh.HasValue
                    ? $"{F(v.ManufacturerLow)} – {F(v.ManufacturerHigh)}\nKhoảng: {F(v.ManufacturerHigh - v.ManufacturerLow)}" : "—";
                var currentMean = v.Scope.CurrentMean ?? v.Scope.LabMean;
                var currentSd = v.Scope.CurrentSd ?? v.Scope.LabSd;
                ranges.Rows.Add($"{v.Scope.Test}\n{LotLevel(v.Scope)}", manufacturerRange, Spread(currentMean,currentSd), Spread(v.ProposedMean,v.ProposedSd));
                limits.Rows.Add(testKey, testUnit, v.Scope.Level, Lot(v.Scope),
                    F(v.Scope.ManufacturerMean), F(v.Scope.ManufacturerSd), Cv(v.Scope.ManufacturerMean,v.Scope.ManufacturerSd),
                    F(currentMean), F(currentSd), Cv(currentMean,currentSd),
                    F(v.ProposedMean), F(v.ProposedSd), Cv(v.ProposedMean,v.ProposedSd), Text(v.Approach),
                    line.Accept ? record.State == LotVerificationStage.Applied ? "Đã áp dụng" : "Đề nghị cập nhật"
                        : $"Giữ nguyên\n{Text(line.NotAppliedReason)}");

                if (v.HistoricalCv.HasValue || v.HistoricalSd.HasValue || v.RangeRationale != data.CommonRationale ||
                    v.ManufacturerReference != data.ManufacturerReference || v.MinimumCount != data.MinimumCount ||
                    v.MinimumDays != data.MinimumDays || v.MaximumCv != data.MaximumCv)
                    justifications.Rows.Add($"{v.Scope.Test}\n{LotLevel(v.Scope)}", $"CV dài hạn: {F(v.HistoricalCv)}%\nSD lịch sử: {F(v.HistoricalSd)}",
                        $"n/ngày: {v.MinimumCount}/{v.MinimumDays}\nCV tối đa: {F(v.MaximumCv)}%",
                        v.RangeRationale == data.CommonRationale || v.RangeRationale == data.Conclusion ? "—" : Text(v.RangeRationale),
                        v.ManufacturerReference == data.ManufacturerReference ? "—" : Text(v.ManufacturerReference));
            }
            var historyTable = Table("Time", "Status", "Actor", "Reason");
            foreach (var h in trail)
                historyTable.Rows.Add(h.Time, h.Status, Text(h.Actor), Text(h.Reason));

            var summary = $"Thiết bị: {data.DeviceName}    |    Người lập: {record.Author}    |    Ngày lập đợt: {data.BatchDate:dd/MM/yyyy}\n" +
                $"Tên đợt: {data.Title}\n" +
                $"SOP: {Text(data.Sop)}    |    n tối thiểu: {data.MinimumCount}    |    Số ngày tối thiểu: {data.MinimumDays}    |    CV tối đa (nếu có): {F(data.MaximumCv)}%";
            var rationale = Text(LotBatchPresentation.MergeNotes(data.Conclusion,data.CommonRationale,data.ManufacturerReference));
            var approval = trail.LastOrDefault(h => h.State == LotVerificationStage.Approved);
            string scope = $"{record.Code}  |  {record.Status}  |  {rows.Length} dòng, {rows.Count(l => l.Accept)} dòng " +
                (record.State == LotVerificationStage.Applied ? "đã áp dụng" : "đề nghị cập nhật");
            if (record.Historical) scope += "  |  Lịch sử";

            var viewer = new ReportViewer { ProcessingMode = ProcessingMode.Local, Dock = System.Windows.Forms.DockStyle.Fill };
            viewer.LocalReport.ReportEmbeddedResource = "QC_Management.Report.LotBatchReport.rdlc";
            viewer.LocalReport.DataSources.Add(new ReportDataSource("StatisticsData", statistics));
            viewer.LocalReport.DataSources.Add(new ReportDataSource("LimitsData", limits));
            viewer.LocalReport.DataSources.Add(new ReportDataSource("JustificationData", justifications));
            viewer.LocalReport.DataSources.Add(new ReportDataSource("HistoryData", historyTable));
            viewer.LocalReport.DataSources.Add(new ReportDataSource("RangeEvidenceData", ranges));
            var points = PointsTable(Array.Empty<LotBatchLine>());
            var pointsSource = new ReportDataSource("PointsData", points);
            viewer.LocalReport.DataSources.Add(pointsSource);
            viewer.LocalReport.SetParameters(new[]
            {
                new ReportParameter("ReportTitle", "HỒ SƠ HIỆU CHỈNH GIỚI HẠN KIỂM SOÁT"),
                new ReportParameter("FilterScope", scope),
                new ReportParameter("Summary", summary),
                new ReportParameter("Rationale", rationale),
                new ReportParameter("Author", Text(record.Author)),
                new ReportParameter("Approver", approval == null ? "Chưa duyệt" : $"{approval.Actor} · {approval.Time}"),
                new ReportParameter("IncludeAppendix", "false")
            });
            var checkbox = new CheckBox
            {
                Content = "Kèm phụ lục giới hạn và điểm đo gốc",
                Margin = new Thickness(12, 8, 12, 8),
                ToolTip = "Hiện giới hạn thấp/cao, khoảng range, từng điểm đo IQC nguồn và lý do loại trừ."
            };
            var panel = new DockPanel();
            DockPanel.SetDock(checkbox, Dock.Top);
            panel.Children.Add(checkbox);
            panel.Children.Add(new WindowsFormsHost { Child = viewer });
            var window = new Window
            {
                Title = "Xem trước hồ sơ hiệu chỉnh range",
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowState = WindowState.Maximized,
                Content = panel
            };
            var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
            if (owner != null && owner.IsVisible) window.Owner = owner;
            viewer.SetDisplayMode(DisplayMode.PrintLayout);
            viewer.ZoomMode = ZoomMode.FullPage;
            window.Loaded += (_, _) => viewer.RefreshReport();
            DataTable? completePoints = null;
            void UpdateAppendix(object sender, RoutedEventArgs args)
            {
                var include = checkbox.IsChecked == true;
                if (include) completePoints ??= PointsTable(rows);
                pointsSource.Value = include ? completePoints! : points;
                viewer.LocalReport.SetParameters(new[] { new ReportParameter("IncludeAppendix", include ? "true" : "false") });
                viewer.RefreshReport();
            }
            checkbox.Checked += UpdateAppendix;
            checkbox.Unchecked += UpdateAppendix;
            window.Closed += (_, _) => viewer.Dispose();
            window.ShowDialog();
        }
    }
}
