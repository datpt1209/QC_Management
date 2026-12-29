using QC_Management.Models;
using QC_Management.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace QC_Management.Views
{
    public partial class LotVerificationWindow : Window
    {
        private readonly int _detailId;
        private readonly ObservableCollection<PointRow> _points = new();
        private List<LotVerificationRecord> _records = new();
        private LotVerificationScope? _scope;
        private LotVerificationRecord? _record;
        private bool _manager, _ready, _loading;
        public bool AppliedRange { get; private set; }

        public LotVerificationWindow(int detailId)
        {
            _detailId = detailId;
            InitializeComponent();
            Points.ItemsSource = _points;
            Loaded += (_, _) => Load();
            SetButtons();
        }

        public sealed class PointRow
        {
            public string Date { get; set; } = "";
            public string Value { get; set; } = "";
            public int? ResultId { get; set; }
            public bool Excluded { get; set; }
            public string Reason { get; set; } = "";
            public PointRow() { }
            public PointRow(LotObservation p)
            {
                Date = p.Date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                Value = p.Value.ToString("R", CultureInfo.InvariantCulture);
                ResultId = p.ResultId; Excluded = p.Excluded; Reason = p.ExclusionReason;
            }
        }

        private void Load(int? selectId = null)
        {
            try
            {
                _scope = LotVerificationService.ReadScope(_detailId);
                _manager = LotVerificationService.IsManager();
                _records = LotVerificationService.List(_detailId);
                _ready = true;
                ShowList(selectId);
                if (Records.SelectedItem is LotVerificationRecord r) ShowRecord(r);
                else StartNew();
                Status.Text = "Phê duyệt chỉ xác nhận hồ sơ; áp dụng range là thao tác riêng, không sửa kết quả IQC đã lưu.";
            }
            catch (Exception ex)
            {
                _ready = false;
                Status.Text = LotVerificationService.Error(ex);
                SetButtons();
            }
        }

        private void ShowList(int? selectId = null)
        {
            _loading = true;
            try
            {
                var rows = _records.Where(x => History.IsChecked == true || !x.Historical).ToArray();
                Records.ItemsSource = rows;
                Records.SelectedItem = selectId.HasValue ? rows.FirstOrDefault(r => r.Id == selectId.Value) : null;
            }
            finally { _loading = false; }
        }

        private void Reload(object sender, RoutedEventArgs e) => Load(_record?.Id);
        private void Filter(object sender, RoutedEventArgs e)
        {
            if (!_ready) return;
            ShowList(_record?.Id);
        }
        private void SelectRecord(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || !_ready || Records.SelectedItem is not LotVerificationRecord r) return;
            Run(() => ShowRecord(r));
        }

        private void StartNew()
        {
            _record = null;
            var scope = LotVerificationService.ReadScope(_detailId);
            ShowSnapshot(new LotVerificationSnapshot(scope, new(), null, null, null, "", ""));
            RecordLabel.Text = "Hồ sơ mới";
            DecisionReason.Text = "";
            SetButtons();
        }

        private void New(object sender, RoutedEventArgs e)
        {
            Run(() =>
            {
                _loading = true;
                Records.SelectedItem = null;
                _loading = false;
                StartNew();
            });
        }

        private void ShowRecord(LotVerificationRecord record)
        {
            _record = record;
            ShowSnapshot(record.Snapshot());
            RecordLabel.Text = $"{record.Code} · {record.HistoryStatus} · Người lập: {record.Author}";
            DecisionReason.Text = record.Reason;
            SetButtons();
        }

        private void ShowSnapshot(LotVerificationSnapshot s)
        {
            _scope = s.Scope;
            ScopeLabel.Text = s.Scope.Label + $" · LOT chi tiết: {s.Scope.DetailLot} · ĐVT: {s.Scope.Unit}";
            RangeLabel.Text = $"NSX: Mean {F(s.Scope.ManufacturerMean)} / SD {F(s.Scope.ManufacturerSd)}" +
                $"    •    PXN: Mean {F(s.Scope.LabMean)} / SD {F(s.Scope.LabSd)}" +
                $"    •    Range trước xác nhận: Mean {F(s.Scope.CurrentMean)} / SD {F(s.Scope.CurrentSd)}" +
                $"    •    HSD: {s.Scope.ExpirationDate:dd/MM/yyyy}";
            Sop.Text = s.Sop;
            Method.Text = s.Method;
            ManufacturerLow.Text = s.ManufacturerLow?.ToString("R", CultureInfo.InvariantCulture) ?? "";
            ManufacturerHigh.Text = s.ManufacturerHigh?.ToString("R", CultureInfo.InvariantCulture) ?? "";
            ManufacturerReference.Text = s.ManufacturerReference;
            ProposedMean.Text = s.ProposedMean?.ToString("R", CultureInfo.InvariantCulture) ?? "";
            ProposedSd.Text = s.ProposedSd?.ToString("R", CultureInfo.InvariantCulture) ?? "";
            Rationale.Text = s.RangeRationale;
            Approach.SelectedItem = Approach.Items.OfType<ComboBoxItem>().FirstOrDefault(x => (string)x.Content == s.Approach);
            HistoricalCv.Text = s.HistoricalCv?.ToString("R", CultureInfo.InvariantCulture) ?? "";
            HistoricalSd.Text = s.HistoricalSd?.ToString("R", CultureInfo.InvariantCulture) ?? "";
            MinCount.Text = s.MinimumCount?.ToString(CultureInfo.InvariantCulture) ?? "";
            MinDays.Text = s.MinimumDays?.ToString(CultureInfo.InvariantCulture) ?? "";
            MaxCv.Text = s.MaximumCv?.ToString("R", CultureInfo.InvariantCulture) ?? "";
            Conclusion.Text = s.Conclusion;
            _points.Clear();
            foreach (var p in s.Observations) _points.Add(new PointRow(p));
            var lastDate = DateTime.Today < s.Scope.ExpirationDate ? DateTime.Today : s.Scope.ExpirationDate;
            ToDate.SelectedDate = lastDate;
            var from = lastDate.AddDays(-29);
            FromDate.SelectedDate = from < s.Scope.ProductionDate ? s.Scope.ProductionDate : from;
            ShowStatistics(s);
        }

        private bool Editable => _ready && (_record == null || (!_record.Historical &&
            _record.AuthorId == UserManager.Instance.CurrentUser?.Id &&
            _record.State is LotVerificationStage.Draft or LotVerificationStage.Returned));

        private void SetButtons()
        {
            bool edit = Editable;
            bool pending = _ready && _manager && _record is { Historical: false, State: LotVerificationStage.Pending };
            NewButton.IsEnabled = _ready;
            Points.IsReadOnly = !edit;
            Sop.IsReadOnly = MinCount.IsReadOnly = MinDays.IsReadOnly = MaxCv.IsReadOnly = Conclusion.IsReadOnly = !edit;
            Method.IsReadOnly = ManufacturerLow.IsReadOnly = ManufacturerHigh.IsReadOnly = ManufacturerReference.IsReadOnly =
                ProposedMean.IsReadOnly = ProposedSd.IsReadOnly = Rationale.IsReadOnly = HistoricalCv.IsReadOnly = HistoricalSd.IsReadOnly = !edit;
            Approach.IsEnabled = UseHistoricalButton.IsEnabled = edit;
            AddPointButton.IsEnabled = RemovePointButton.IsEnabled = ImportButton.IsEnabled = UseStatsButton.IsEnabled = edit;
            PrintButton.IsEnabled = _ready && _record != null;
            SummaryButton.IsEnabled = _ready;
            FromDate.IsEnabled = ToDate.IsEnabled = edit;
            SaveButton.IsEnabled = SubmitButton.IsEnabled = edit;
            ApproveButton.IsEnabled = ReturnButton.IsEnabled = pending;
            DecisionReason.IsReadOnly = !pending;
            ApplyButton.IsEnabled = _ready && _manager && _record is { Historical: false, State: LotVerificationStage.Approved };
        }

        private static string F(double? x) => x?.ToString("G6", CultureInfo.CurrentCulture) ?? "—";
        private static double Number(string text, string label)
        {
            // No thousands separators; respect either decimal comma or decimal point, never both.
            if (!double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                || !double.IsFinite(v))
                throw new InvalidOperationException($"Giá trị {label} không hợp lệ.");
            return v;
        }

        private static double? OptionalNumber(string text, string label) => string.IsNullOrWhiteSpace(text) ? null : Number(text, label);

        private static int? Integer(string text, string label)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n))
                throw new InvalidOperationException($"{label} phải là số nguyên.");
            return n;
        }

        private LotVerificationSnapshot EditorSnapshot()
        {
            if (_scope == null) throw new InvalidOperationException("Chưa tải range.");
            if (!Points.CommitEdit(DataGridEditingUnit.Cell, true) || !Points.CommitEdit(DataGridEditingUnit.Row, true))
                throw new InvalidOperationException("Hoàn thành dữ liệu đang nhập trong bảng.");
            var data = new List<LotObservation>();
            foreach (var row in _points)
            {
                if (!DateTime.TryParseExact(row.Date.Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
                    throw new InvalidOperationException($"Ngày chạy không hợp lệ: {row.Date}");
                data.Add(new LotObservation(date.Date, Number(row.Value, "điểm đo"), row.ResultId, row.Excluded, row.Reason.Trim()));
            }
            return new LotVerificationSnapshot(_scope, data, Integer(MinCount.Text, "Số điểm tối thiểu"),
                Integer(MinDays.Text, "Số ngày tối thiểu"), string.IsNullOrWhiteSpace(MaxCv.Text) ? null : Number(MaxCv.Text, "CV tối đa"),
                Sop.Text.Trim(), Conclusion.Text.Trim(), Method.Text.Trim(),
                OptionalNumber(ManufacturerLow.Text, "giới hạn NSX thấp"), OptionalNumber(ManufacturerHigh.Text, "giới hạn NSX cao"),
                ManufacturerReference.Text.Trim(), OptionalNumber(ProposedMean.Text, "Mean đề xuất"),
                OptionalNumber(ProposedSd.Text, "SD đề xuất"), Rationale.Text.Trim(),
                (Approach.SelectedItem as ComboBoxItem)?.Content as string ?? "",
                OptionalNumber(HistoricalCv.Text, "CV dài hạn"), OptionalNumber(HistoricalSd.Text, "SD lịch sử"));
        }

        private void ShowStatistics(LotVerificationSnapshot snapshot)
        {
            var s = snapshot.Statistics;
            string criteria = snapshot.MinimumCount.HasValue && snapshot.MinimumDays.HasValue
                ? (snapshot.MeetsCriteria ? "Đáp ứng tiêu chí số học đã nhập; cần đánh giá phê duyệt" : "Chưa đáp ứng tiêu chí đã nhập")
                : "Chưa thiết lập đầy đủ tiêu chí";
            Statistics.Text = $"n = {s.Count} · {s.Days} ngày · Mean = {F(s.Mean)} · SD (mẫu) = {F(s.Sd)} · CV = {F(s.Cv)}%\n" +
                $"Range thực nghiệm: {Range(s.Mean, s.Sd)} · Khoảng Range: {F(s.Sd * 4)} | {criteria}";
            ProposedRangeLabel.Text = $"Đề xuất: {Range(snapshot.ProposedMean, snapshot.ProposedSd)} · Khoảng Range: {F(snapshot.ProposedSd * 4)}" +
                $" | NSX: {F(snapshot.ManufacturerLow)} – {F(snapshot.ManufacturerHigh)} · Khoảng: {F(snapshot.ManufacturerHigh - snapshot.ManufacturerLow)}";
        }

        private static string Range(double? mean, double? sd) =>
            mean.HasValue && sd.HasValue && sd.Value > 0 ? $"{F(mean - 2 * sd)} – {F(mean + 2 * sd)}" : "—";

        private void UseStatistics(object sender, RoutedEventArgs e) => Run(() =>
        {
            if (!Editable) return;
            var current = EditorSnapshot();
            var stats = current.Statistics;
            if (!stats.Mean.HasValue || stats.Sd is not > 0)
                throw new InvalidOperationException("Chưa có Mean và SD thực nghiệm hợp lệ.");
            ProposedMean.Text = stats.Mean.Value.ToString("R", CultureInfo.InvariantCulture);
            ProposedSd.Text = stats.Sd.Value.ToString("R", CultureInfo.InvariantCulture);
            Approach.SelectedIndex = 0;
            ShowStatistics(EditorSnapshot());
        });

        private void UseHistorical(object sender, RoutedEventArgs e) => Run(() =>
        {
            if (!Editable) return;
            var snapshot = EditorSnapshot();
            if (snapshot.Approach == "CV dài hạn")
            {
                double mean = snapshot.ProposedMean ?? snapshot.Statistics.Mean ??
                    throw new InvalidOperationException("Nhập hoặc tính Mean LOT mới trước.");
                double cv = snapshot.HistoricalCv ?? throw new InvalidOperationException("Nhập CV dài hạn đã được đánh giá phù hợp.");
                ProposedMean.Text = mean.ToString("R", CultureInfo.InvariantCulture);
                ProposedSd.Text = LotVerificationMath.SdFromCv(mean, cv).ToString("R", CultureInfo.InvariantCulture);
            }
            else if (snapshot.Approach == "SD lịch sử")
            {
                double sd = snapshot.HistoricalSd ?? throw new InvalidOperationException("Nhập SD lịch sử đã được đánh giá phù hợp.");
                if (sd <= 0) throw new InvalidOperationException("SD lịch sử phải dương.");
                ProposedSd.Text = sd.ToString("R", CultureInfo.InvariantCulture);
            }
            else throw new InvalidOperationException("Chọn CV dài hạn hoặc SD lịch sử trước.");
            ShowStatistics(EditorSnapshot());
        });

        private void Calculate(object sender, RoutedEventArgs e) => Run(() => ShowStatistics(EditorSnapshot()));
        private void AddPoint(object sender, RoutedEventArgs e)
        {
            if (!Editable) return;
            var row = new PointRow { Date = DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) };
            _points.Add(row);
            Points.SelectedItem = row;
            Points.ScrollIntoView(row);
        }
        private void RemovePoint(object sender, RoutedEventArgs e)
        {
            if (!Editable) return;
            foreach (PointRow row in Points.SelectedItems.OfType<PointRow>().ToArray()) _points.Remove(row);
        }
        private void Import(object sender, RoutedEventArgs e) => Run(() =>
        {
            if (!Editable || _scope == null || !FromDate.SelectedDate.HasValue || !ToDate.SelectedDate.HasValue)
                throw new InvalidOperationException("Chọn khoảng ngày lấy dữ liệu.");
            var data = LotVerificationService.ImportResults(_scope, FromDate.SelectedDate.Value, ToDate.SelectedDate.Value);
            var existing = _points.Where(p => p.ResultId.HasValue).Select(p => p.ResultId).ToHashSet();
            int count = 0;
            foreach (var p in data.Where(p => !existing.Contains(p.ResultId))) { _points.Add(new PointRow(p)); count++; }
            Status.Text = $"Đã lấy {count} kết quả IQC mới của đúng range; bỏ qua ID đã có.";
        });

        private void SaveDraft(object sender, RoutedEventArgs e) => Save(LotVerificationStage.Draft);
        private void Submit(object sender, RoutedEventArgs e) => Save(LotVerificationStage.Pending);
        private void Approve(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, "Phê duyệt hồ sơ đã gửi? Range đang dùng chưa thay đổi.", "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                Save(LotVerificationStage.Approved);
        }
        private void Return(object sender, RoutedEventArgs e) => Save(LotVerificationStage.Returned);
        private void Apply(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, "Áp dụng Mean/SD đề xuất đã duyệt cho đúng range LOT này? Không đổi trạng thái LOT và không tính lại các kết quả IQC đã lưu.", "Xác nhận áp dụng", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                Save(LotVerificationStage.Applied);
        }

        private void Save(LotVerificationStage stage) => Run(() =>
        {
            LotVerificationSnapshot? data = stage is LotVerificationStage.Draft or LotVerificationStage.Pending ? EditorSnapshot() : null;
            var row = LotVerificationService.Save(_detailId, _record, stage, data, stage == LotVerificationStage.Returned ? DecisionReason.Text : "");
            if (stage == LotVerificationStage.Applied) AppliedRange = true;
            Load(row.Id);
            Status.Text = $"Đã lưu: {row.Code} · {row.Status}.";
            if (stage == LotVerificationStage.Applied) Status.Text += " Range đã cập nhật; kết quả cũ không bị thay đổi.";
        });

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception ex) { Status.Text = LotVerificationService.Error(ex); MessageBox.Show(this, Status.Text, "Xác nhận LOT QC"); }
        }

        private void PrintRecord(object sender, RoutedEventArgs e) => Run(() =>
        {
            if (_record == null) return;
            var data = _record.Snapshot(); // Print the saved version, not uncommitted editor changes.
            var stats = data.Statistics;
            var doc = new FlowDocument { FontFamily = new FontFamily("Times New Roman"), FontSize = 11,
                PagePadding = new Thickness(32) };
            void Para(string value, bool bold = false)
            {
                var run = new Run(value);
                var paragraph = new Paragraph(run) { Margin = new Thickness(0,4,0,4) };
                if (bold) paragraph.FontWeight = FontWeights.Bold;
                doc.Blocks.Add(paragraph);
            }
            Para("BỆNH VIỆN TRIỀU AN · KHOA XÉT NGHIỆM", true);
            Para("HỒ SƠ XÁC NHẬN LOT QC VÀ THIẾT LẬP GIỚI HẠN KIỂM SOÁT", true);
            Para($"{_record.Code} · {_record.Status} · Người lập: {_record.Author} · Người thao tác: {_record.Actor} · {_record.Time}");
            Para($"{data.Scope.Label} · LOT chi tiết: {data.Scope.DetailLot} · HSD: {data.Scope.ExpirationDate:dd/MM/yyyy}");
            Para($"Phương pháp: {data.Method} · ĐVT: {data.Scope.Unit} · SOP: {data.Sop}");
            Para("1. Thông số nhà sản xuất", true);
            Para($"Mean: {F(data.Scope.ManufacturerMean)}   SD: {F(data.Scope.ManufacturerSd)}   Range: {F(data.ManufacturerLow)} – {F(data.ManufacturerHigh)}   Khoảng Range: {F(data.ManufacturerHigh - data.ManufacturerLow)}");
            Para($"Nguồn / ghi chú: {data.ManufacturerReference}");
            Para("2. Thống kê thực nghiệm tại PXN", true);
            Para($"n: {stats.Count}   Số ngày: {stats.Days}   Mean: {F(stats.Mean)}   SD: {F(stats.Sd)}   CV: {F(stats.Cv)}%   Range (±2SD): {Range(stats.Mean, stats.Sd)}   Khoảng Range: {F(stats.Sd * 4)}");
            Para($"Tiêu chí: n ≥ {data.MinimumCount}; số ngày ≥ {data.MinimumDays}; CV tối đa: {F(data.MaximumCv)}%.");
            Para("3. Giới hạn kiểm soát đề xuất áp dụng tại PXN", true);
            Para($"Range trước xác nhận: Mean {F(data.Scope.CurrentMean ?? data.Scope.LabMean)} · SD {F(data.Scope.CurrentSd ?? data.Scope.LabSd)}");
            Para($"Mean: {F(data.ProposedMean)}   SD: {F(data.ProposedSd)}   Range (±2SD): {Range(data.ProposedMean, data.ProposedSd)}   Khoảng Range: {F(data.ProposedSd * 4)}");
            Para($"Phương án chọn SD: {data.Approach} · CV dài hạn: {F(data.HistoricalCv)}% · SD lịch sử: {F(data.HistoricalSd)}");
            Para($"Căn cứ/lý do: {data.RangeRationale}");
            Para($"Kết luận: {data.Conclusion}");
            if (!string.IsNullOrWhiteSpace(_record.Reason)) Para($"Lý do trả lại: {_record.Reason}");
            Para("4. Dữ liệu thực nghiệm gốc", true);
            var table = new Table { CellSpacing = 0 };
            foreach (var width in new[] { 95d, 85d, 65d, 45d, 180d }) table.Columns.Add(new TableColumn { Width = new GridLength(width) });
            var group = new TableRowGroup(); table.RowGroups.Add(group);
            void Row(params string[] values)
            {
                var row = new TableRow();
                foreach (var value in values)
                    row.Cells.Add(new TableCell(new Paragraph(new Run(value)) { Margin = new Thickness(3) })
                        { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0.5) });
                group.Rows.Add(row);
            }
            Row("Ngày", "Giá trị", "ID IQC", "Loại", "Lý do");
            foreach (var p in data.Observations) Row(p.Date.ToString("dd/MM/yyyy"), F(p.Value),
                p.ResultId?.ToString() ?? "Nhập tay", p.Excluded ? "Có" : "", p.ExclusionReason);
            doc.Blocks.Add(table);
            Para("5. Lịch sử hồ sơ", true);
            foreach (var h in _records.Where(r => r.FileId == _record.FileId && r.StepNo <= _record.StepNo).OrderBy(r => r.StepNo))
                Para($"{h.Time} · {h.Status} · {h.Actor} {h.Reason}");
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() == true)
            {
                doc.PageWidth = dialog.PrintableAreaWidth;
                doc.PageHeight = dialog.PrintableAreaHeight;
                doc.ColumnWidth = Math.Max(1, dialog.PrintableAreaWidth - 64);
                dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, _record.Code);
            }
        });

        private void PrintSummary(object sender, RoutedEventArgs e) => Run(() =>
        {
            if (_scope == null) return;
            var records = LotVerificationService.Summary(_scope);
            if (records.Count == 0) throw new InvalidOperationException("LOT và thiết bị này chưa có hồ sơ đã duyệt.");
            var data = records.Select(r => (Record: r, Snapshot: r.Snapshot())).ToArray();
            var doc = new FlowDocument { FontFamily = new FontFamily("Times New Roman"), FontSize = 10,
                PagePadding = new Thickness(24) };
            void Heading(string text, bool bold = false)
            {
                var p = new Paragraph(new Run(text)) { Margin = new Thickness(0,4,0,4) };
                if (bold) p.FontWeight = FontWeights.Bold;
                doc.Blocks.Add(p);
            }
            void AddTable(string[] headers, IEnumerable<string[]> rows)
            {
                var table = new Table { CellSpacing = 0 };
                foreach (var _ in headers) table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
                var group = new TableRowGroup(); table.RowGroups.Add(group);
                void AddRow(string[] values, bool header)
                {
                    var row = new TableRow();
                    foreach (string value in values)
                    {
                        var para = new Paragraph(new Run(value)) { Margin = new Thickness(3) };
                        if (header) para.FontWeight = FontWeights.Bold;
                        row.Cells.Add(new TableCell(para) { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.5) });
                    }
                    group.Rows.Add(row);
                }
                AddRow(headers, true);
                foreach (var row in rows) AddRow(row, false);
                doc.Blocks.Add(table);
            }
            Heading("BỆNH VIỆN TRIỀU AN · KHOA XÉT NGHIỆM", true);
            Heading("TỔNG HỢP THIẾT LẬP GIỚI HẠN KIỂM SOÁT", true);
            Heading($"{_scope.Device} · LOT {_scope.Lot} · HSD {_scope.ExpirationDate:dd/MM/yyyy} · {data.Length} range đã duyệt");
            Heading("Chỉ gồm phiên bản đã duyệt/áp dụng mới nhất theo range; không phải danh sách tất cả xét nghiệm.");
            Heading("1. Nhà sản xuất và giới hạn kiểm soát tại PXN", true);
            AddTable(new[] { "LOT chi tiết / Level / Test", "Phương pháp / ĐVT", "NSX Mean / SD", "NSX Range / khoảng", "PXN Mean / SD", "PXN Range / khoảng", "Hồ sơ / trạng thái" },
                data.Select(x => new[] {
                    $"{x.Snapshot.Scope.DetailLot} / {x.Snapshot.Scope.Level} / {x.Snapshot.Scope.Test}",
                    $"{x.Snapshot.Method} / {x.Snapshot.Scope.Unit}",
                    $"{F(x.Snapshot.Scope.ManufacturerMean)} / {F(x.Snapshot.Scope.ManufacturerSd)}",
                    $"{F(x.Snapshot.ManufacturerLow)} – {F(x.Snapshot.ManufacturerHigh)} / {F(x.Snapshot.ManufacturerHigh-x.Snapshot.ManufacturerLow)}",
                    $"{F(x.Snapshot.ProposedMean)} / {F(x.Snapshot.ProposedSd)}",
                    $"{Range(x.Snapshot.ProposedMean,x.Snapshot.ProposedSd)} / {F(4*x.Snapshot.ProposedSd)}",
                    $"{x.Record.Code} / {x.Record.Status}"
                }));
            Heading("2. Thống kê SD – CV thực nghiệm tại PXN", true);
            AddTable(new[] { "LOT chi tiết / Level / Test", "Phương pháp / ĐVT", "n / số ngày", "Mean", "SD", "Range (±2SD)", "Khoảng Range", "CV%" },
                data.Select(x => { var s = x.Snapshot.Statistics; return new[] {
                    $"{x.Snapshot.Scope.DetailLot} / {x.Snapshot.Scope.Level} / {x.Snapshot.Scope.Test}", $"{x.Snapshot.Method} / {x.Snapshot.Scope.Unit}",
                    $"{s.Count} / {s.Days}", F(s.Mean), F(s.Sd), Range(s.Mean,s.Sd), F(4*s.Sd), F(s.Cv) }; }));
            Heading("Khoảng Range = giới hạn trên − giới hạn dưới. Giá trị NSX nhập theo nguồn; PXN và thực nghiệm trình bày Mean ±2SD.");
            Heading("Chi tiết điểm đo, căn cứ chọn SD, người duyệt và lịch sử xem tại từng hồ sơ.");
            var dialog = new PrintDialog();
            if (dialog.PrintTicket != null) dialog.PrintTicket.PageOrientation = System.Printing.PageOrientation.Landscape;
            if (dialog.ShowDialog() == true)
            {
                doc.PageWidth = dialog.PrintableAreaWidth;
                doc.PageHeight = dialog.PrintableAreaHeight;
                doc.ColumnWidth = Math.Max(1, dialog.PrintableAreaWidth - 48);
                dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, $"LOT {_scope.Lot}");
            }
        });

        private void CloseWindow(object sender, RoutedEventArgs e) => Close();
    }
}
