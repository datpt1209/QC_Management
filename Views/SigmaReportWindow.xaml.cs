using Microsoft.Reporting.WinForms;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using QC_Management.Services;
using QC_Management.Models;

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
            public string? Sequence { get; set; }
            public SigmaAssessment? Assessment { get; set; }
            [System.Text.Json.Serialization.JsonIgnore]
            public string LinkLabel => Assessment == null ? "Đối chiếu" : "Đã liên kết";
            public string Identity { get; init; } = "";
            public string Hint { get; init; } = "";
            public string[] References { get; set; } = Array.Empty<string>();
            [System.Text.Json.Serialization.JsonIgnore]
            public bool AllowManual => References.Length == 0;
            private string _teaReference = "";
            public string TeaReference
            {
                get => _teaReference;
                set { if (value != null) _teaReference = value; }
            }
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
                Sequence = group.Key,
                TeaReference = first.SelectedReference,
                References = first.References,
                Identity = $"{group.Key}. {first.DeviceName} · {first.TestName}",
                Hint = string.Join(" · ", hints)
            };
        }

        private SigmaReview? _record;
        private string _legacyTea = "";
        private bool _latest = true;
        private bool _editing = true;
        private bool _dirty;
        private bool _prepared;
        private string Stamp => _dirty ? "BẢN NHÁP CHƯA LƯU" : _record?.Stamp ?? "CHƯA LƯU";

        internal void Restore(SigmaReview row, bool latest, SigmaSnapshot data)
        {
            _record = row;
            _latest = latest;
            _editing = false;
            Plans.ItemsSource = null;
            // Older snapshots may lack Sequence. Only recover an exact identity match.
            foreach (var plan in data.Plans.Where(p => string.IsNullOrEmpty(p.Sequence)))
                plan.Sequence = _plans.FirstOrDefault(p => p.Identity == plan.Identity)?.Sequence;
            _plans.Clear();
            _plans.AddRange(data.Plans);
            ShowPlans();
            _legacyTea = data.TeaReference ?? "";
            LegacyTea.Text = $"Nguồn TEa chung của hồ sơ cũ    {_legacyTea}";
            LegacyTea.Visibility = string.IsNullOrWhiteSpace(_legacyTea) ? Visibility.Collapsed : Visibility.Visible;
            SopReference.Text = data.SopReference;
            Notes.Text = data.Notes;
            Strategy.Text = data.Strategy;
            Conclusion.Text = data.Conclusion;
            UpdateActions();
        }

        private void UpdateActions()
        {
            var user = QC_Management.Models.UserManager.Instance.CurrentUser;
            bool author = _latest && (_record == null || _record.IsAuthor(user.Id));
            bool pending = _record?.State == ReviewStage.Pending;
            bool revise = _record?.State is ReviewStage.Approved or ReviewStage.Returned;
            bool write = author && !pending && (!revise || _editing);
            bool decide = _latest && pending && SigmaReviews.Manager(user.RoleNavigation?.DisplayName);
            bool draft = _record?.State == ReviewStage.Draft;
            ReviewLabel.Text = !write ? "Xem nhận xét" : draft ? "Sửa bản nháp" : "Nhận xét và cải tiến";
            ReadHelp.Text = !_latest ? "Bạn đang xem lịch sử. Hãy mở phiên bản hiện hành để chỉnh sửa nếu còn là bản nháp."
                : draft ? $"Bản nháp chỉ cho phép tài khoản người lập ({_record!.Author}) chỉnh sửa."
                : "Chế độ chỉ xem. Bạn có thể xem nhận xét, kế hoạch và kết luận đã lưu.";
            ConclusionTemplates.Visibility = write ? Visibility.Visible : Visibility.Collapsed;
            SopReference.IsReadOnly = !write;
            System.Windows.Automation.AutomationProperties.SetName(EditButton, ReviewLabel.Text);
            Notes.IsReadOnly = Strategy.IsReadOnly = Conclusion.IsReadOnly = Plans.IsReadOnly = !write;
            DraftButton.Visibility = SendButton.Visibility = ApplyButton.Visibility = EditHelp.Visibility =
                write ? Visibility.Visible : Visibility.Collapsed;
            BackButton.Visibility = ReadHelp.Visibility = write ? Visibility.Collapsed : Visibility.Visible;
            ReviseButton.Visibility = author && revise && !_editing ? Visibility.Visible : Visibility.Collapsed;
            Decisions.Visibility = decide ? Visibility.Visible : Visibility.Collapsed;
            StatusLine.Text = (_latest ? "" : "LỊCH SỬ · ") + Stamp;
            Title = "Báo cáo Six Sigma · " + (_record?.Code ?? "Hồ sơ mới");
        }

        private void Revise_Click(object sender, RoutedEventArgs e)
        {
            _editing = true;
            _dirty = true;
            UpdateActions();
            EditReview_Click(sender, e);
        }

        private void Transition_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var stage = Enum.Parse<ReviewStage>((string)((FrameworkElement)sender).Tag);
                string reason = stage is ReviewStage.Returned or ReviewStage.Approved ? Comment.Text.Trim() : "";
                string? question = stage switch
                {
                    ReviewStage.Pending => "Gửi hồ sơ để phê duyệt và khóa chỉnh sửa?",
                    ReviewStage.Approved => "Phê duyệt và khóa phiên bản này?",
                    ReviewStage.Returned => "Trả hồ sơ cho người lập để chỉnh sửa?",
                    _ => null
                };
                if (stage == ReviewStage.Returned && reason.Length == 0)
                {
                    MessageBox.Show(this, "Nhập lý do yêu cầu sửa.", "Six Sigma");
                    Comment.Focus();
                    return;
                }
                if (question != null && MessageBox.Show(this, question, "Six Sigma",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                if (!Plans.IsReadOnly && (!Plans.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell, true)
                    || !Plans.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true))) return;
                var data = new SigmaSnapshot(_items.ToList(), _plans, Notes.Text, Strategy.Text, Conclusion.Text)
                {
                    TeaReference = _legacyTea,
                    SopReference = SopReference.Text.Trim()
                };
                _record = SigmaReviews.Append(_record, stage, data, _deviceName, _periodStart, _periodEnd, reason);
                _dirty = _editing = false;
                Comment.Clear();
                UpdateActions();
                SetReportParameters();
                ReportViewer.RefreshReport();
            }
            catch (Exception ex) { MessageBox.Show(this, SigmaReviews.Error(ex), "Hồ sơ Sigma"); }
        }

        private void EditReview_Click(object sender, RoutedEventArgs e)
        {
            PreviewHost.Visibility = Visibility.Collapsed;
            Toolbar.Visibility = Visibility.Collapsed;
            ReviewPanel.Visibility = Visibility.Visible;
        }

        private void Assess_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: Plan plan }) return;
            if (Plans.IsReadOnly)
            {
                if (plan.Assessment != null)
                    MessageBox.Show(this, plan.Assessment.ToString(), "Đối chiếu đã lưu");
                return;
            }
            if (!Plans.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell, true) ||
                !Plans.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true)) return;
            try
            {
                var group = _items.GroupBy(i => i.Seq).ElementAt(_plans.IndexOf(plan));
                if (plan.Sequence != null && group.Key != plan.Sequence)
                    throw new InvalidOperationException("Không khớp mã xét nghiệm trong hồ sơ.");
                var window = new SigmaFollowUp(plan, group.ToList(), _periodStart, _periodEnd) { Owner = this };
                if (window.ShowDialog() != true) return;
                plan.Assessment = window.Result;
                Plans.Items.Refresh();
                _dirty = true;
            }
            catch (Exception ex) { MessageBox.Show(this, SigmaReviews.Error(ex), "Đánh giá cải tiến"); }
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            ReviewPanel.Visibility = Visibility.Collapsed;
            Toolbar.Visibility = Visibility.Visible;
            PreviewHost.Visibility = Visibility.Visible;
        }

        private void ApplyReview_Click(object sender, RoutedEventArgs e)
        {
            if (Plans.IsReadOnly) return;
            if (!Plans.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell, true) ||
                !Plans.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true)) return;
            var incomplete = _plans.FirstOrDefault(p => p.HasInput && string.IsNullOrWhiteSpace(p.Action));
            if (incomplete != null)
            {
                AllPlans.IsChecked = true;
                ShowPlans();
                Plans.ScrollIntoView(incomplete);
                MessageBox.Show($"Vui lòng nhập hành động cho {incomplete.Identity}.", "Kế hoạch cải tiến");
                return;
            }
            _dirty = true;
            UpdateActions();
            SetReportParameters();
            Back_Click(sender, e);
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
            ShowPlans();
            _deviceName = deviceName;
            _periodStart = periodStart;
            _periodEnd = periodEnd;

            UpdateActions();
            Closing += (_, args) =>
            {
                if ((_dirty || (!Plans.IsReadOnly && ReviewPanel.Visibility == Visibility.Visible)) &&
                    MessageBox.Show(this, "Đóng và bỏ nội dung chưa lưu?", "Six Sigma", MessageBoxButton.YesNo,
                        MessageBoxImage.Warning) != MessageBoxResult.Yes) args.Cancel = true;
            };
            Loaded += SigmaReportWindow_Loaded;
        }

        private void ShowPlans()
        {
            var priority = _items.Where(i => !i.Score.HasValue || i.Score < 3)
                .Select(i => i.Seq).ToHashSet();
            var visible = AllPlans.IsChecked == true ? _plans : _plans.Where(p =>
                p.Sequence == null || priority.Contains(p.Sequence) || p.HasInput || p.Assessment != null).ToList();
            Plans.ItemsSource = visible;
            PlanCount.Text = visible.Count == 0 ? "Không có xét nghiệm ưu tiên · chọn Xem tất cả để bổ sung kế hoạch"
                : $"Kế hoạch cải tiến · {visible.Count}/{_plans.Count} xét nghiệm" +
                    (AllPlans.IsChecked == true ? "" : " · σ < 3, thiếu dữ liệu hoặc đã có kế hoạch");
        }

        private void FilterPlans_Click(object sender, RoutedEventArgs e)
        {
            if (!Plans.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell, true) ||
                !Plans.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true))
            {
                AllPlans.IsChecked = AllPlans.IsChecked != true;
                return;
            }
            ShowPlans();
        }

        private void Template_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (sender is not System.Windows.Controls.ComboBox box || box.SelectedIndex <= 0 || !IsLoaded) return;
            var choice = box.SelectedIndex;
            box.SelectedIndex = 0;
            if (Conclusion.IsReadOnly) return;
            if (!string.IsNullOrWhiteSpace(Conclusion.Text) && MessageBox.Show(this,
                "Thay nội dung kết luận hiện có bằng mẫu đã chọn?", "Kết luận",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Conclusion.Text = choice switch
            {
                1 => "Duy trì chiến lược IQC hiện hành theo SOP. Theo dõi các thay đổi và đánh giá lại vào kỳ tiếp theo.",
                2 => "Thực hiện các hành động đã phân công trong kế hoạch cải tiến. Đối chiếu CV, Bias và Sigma sau khắc phục vào kỳ tiếp theo.",
                _ => "Chưa đủ dữ liệu để kết luận cho các xét nghiệm còn thiếu. Bổ sung dữ liệu và đánh giá lại khi đủ điều kiện."
            };
            Conclusion.Focus();
        }

        private async System.Threading.Tasks.Task PrepareNewReviewAsync()
        {
            try { SopReference.Text = await SystemAdministration.GetSigmaSopAsync(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Không tải được SOP mặc định. Có thể nhập trực tiếp trong hồ sơ.\n" +
                    ex.GetBaseException().Message, "Six Sigma");
            }

            var pairs = _items.GroupBy(i => i.Seq).ToList();
            var minima = pairs.Select(g => g.Where(i => i.Score.HasValue).OrderBy(i => i.Score).FirstOrDefault())
                .OfType<SigmaReportItem>().OrderBy(i => i.Score).ToList();
            var low = minima.Where(i => i.Score < 3).ToList();
            int partial = pairs.Count(g => g.Any(i => i.Score.HasValue) && g.Any(i => !i.Score.HasValue));
            var notes = new List<string>
            {
                $"Tính được Sigma cho {minima.Count}/{pairs.Count} xét nghiệm, trong đó {partial} xét nghiệm thiếu một số Level. Chưa tính được {pairs.Count - minima.Count} xét nghiệm."
            };
            if (minima.Count > 0)
                notes.Add($"Theo Level thấp nhất có kết quả: σ < 3: {low.Count}, 3 ≤ σ < 4: {minima.Count(i => i.Score >= 3 && i.Score < 4)}, " +
                    $"4 ≤ σ < 5: {minima.Count(i => i.Score >= 4 && i.Score < 5)}, 5 ≤ σ < 6: {minima.Count(i => i.Score >= 5 && i.Score < 6)}, σ ≥ 6: {minima.Count(i => i.Score >= 6)}.");
            foreach (var item in low.Take(3))
                notes.Add($"{item.TestName} · {item.Level} · σ {item.Sigma}, CV {item.Cv}%, |Bias| {item.Bias}%, QGI {item.Qgi}. {item.ReviewHint}");
            if (low.Count > 3) notes.Add($"Còn {low.Count - 3} xét nghiệm dưới 3 Sigma trong bảng chi tiết.");
            Notes.Text = string.Join(Environment.NewLine, notes);

            if (minima.Count == 0)
            {
                Strategy.Text = "Bổ sung dữ liệu còn thiếu trước khi đề xuất thay đổi quy tắc IQC.";
                return;
            }
            if (minima.Any(i => i.QcRules.StartsWith("Hiện tại: Chưa cấu hình\n")))
            {
                var defaults = string.Join(", ", await SystemAdministration.GetDefaultRulesAsync());
                foreach (var item in _items.Where(i => i.Score.HasValue))
                    item.QcRules = item.QcRules.Replace("Hiện tại: Chưa cấu hình\n", $"Mặc định: {defaults}\n");
            }
            var groups = minima.GroupBy(i => i.QcRules).OrderByDescending(g => g.Count()).ToList();
            var lines = new List<string> { "Đề xuất theo Level có Sigma thấp nhất. Đối chiếu SOP trước khi điều chỉnh." };
            foreach (var group in groups.Take(4))
                lines.Add($"{group.Count()} xét nghiệm ({string.Join(", ", group.Take(2).Select(i => i.TestName))}{(group.Count() > 2 ? ", …" : "")}) · {group.Key.Replace("\n", " · ")}");
            if (groups.Count > 4) lines.Add("Xem các nhóm quy tắc còn lại trong cột Westgard.");
            Strategy.Text = string.Join(Environment.NewLine, lines);
        }

        private async void SigmaReportWindow_Loaded(
            object sender,
            RoutedEventArgs e)
        {
            if (_record == null && !_prepared)
            {
                _prepared = true;
                IsEnabled = false;
                try { await PrepareNewReviewAsync(); }
                finally { IsEnabled = true; }
                if (!IsLoaded) return;
            }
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
            // Sequence identifies a device/test pair across all its QC levels.
            var sources = _plans.Where(p => !string.IsNullOrEmpty(p.Sequence))
                .ToDictionary(p => p.Sequence!, p => p.TeaReference?.Trim());
            foreach (var row in _items)
            {
                sources.TryGetValue(row.Seq, out var reference);
                row.ReportSource = !string.IsNullOrWhiteSpace(reference) ? reference
                    : !string.IsNullOrWhiteSpace(_legacyTea) ? "Xem nguồn chung"
                    : string.IsNullOrWhiteSpace(row.Tea) ? "—" : "Chưa ghi";
            }
            var legacy = string.IsNullOrWhiteSpace(_legacyTea) ? "" : $"Nguồn TEa chung (hồ sơ cũ)    {_legacyTea}          ";
            string actions = string.Join(Environment.NewLine, _plans.Where(p => p.HasInput));
            var exclusions = _items.Where(i => !string.IsNullOrWhiteSpace(i.Exclusions))
                .GroupBy(i => i.Seq).Select(g => $"{g.Key}. {g.First().TestName} · {g.First().DeviceName}\n{g.First().Exclusions}").ToArray();
            if (exclusions.Length > 0)
                actions += "\nEQA LOẠI KHỎI PHÉP TÍNH BIAS\n" + string.Join(Environment.NewLine, exclusions);
            var assessments = _plans.Where(p => p.Assessment != null)
                .Select(p => $"{p.Identity} · {p.Assessment}").ToArray();
            if (assessments.Length > 0)
                actions += "\nĐÁNH GIÁ HIỆU QUẢ KỲ TRƯỚC\n" + string.Join(Environment.NewLine, assessments);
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
                new ReportParameter("ReviewStamp", StatusLine.Text),
                new ReportParameter("AuthorName", TextOrBlank(_record?.Author ?? UserManager.Instance.CurrentUser?.DisplayName)),
                new ReportParameter("ApproverName", _record?.State == ReviewStage.Approved && !_editing && !_dirty
                    ? TextOrBlank(_record.Actor) : TextOrBlank(null)),
                new ReportParameter("ReferencesText", $"{legacy}SOP tham chiếu    {TextOrBlank(SopReference.Text)}"),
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