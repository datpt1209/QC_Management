using QC_Management.Models;
using System;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace QC_Management.Views
{
    public partial class ExternalCorrectiveActionPrintWindow : Window
    {
        private readonly ExternalError _error;
        private readonly ExternalCorrectiveAction _action;

        public ExternalCorrectiveActionPrintWindow(ExternalError error, ExternalCorrectiveAction action)
        {
            InitializeComponent();
            _error = error ?? throw new ArgumentNullException(nameof(error));
            _action = action ?? throw new ArgumentNullException(nameof(action));
            DocumentViewer.Document = BuildDocument();
        }

        private FlowDocument BuildDocument()
        {
            var doc = new FlowDocument
            {
                PagePadding = new Thickness(55),
                ColumnWidth = double.PositiveInfinity,
                FontFamily = new FontFamily("Times New Roman"),
                FontSize = 13
            };

            doc.Blocks.Add(new Paragraph(new Run("BỆNH VIỆN TRIỀU AN"))
            {
                TextAlignment = TextAlignment.Center,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 2)
            });
            doc.Blocks.Add(new Paragraph(new Run("KHOA XÉT NGHIỆM"))
            {
                TextAlignment = TextAlignment.Center,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 18)
            });
            doc.Blocks.Add(new Paragraph(new Run("PHIẾU HÀNH ĐỘNG KHẮC PHỤC LỖI NGOẠI KIỂM"))
            {
                TextAlignment = TextAlignment.Center,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 18)
            });

            var result = _error.ExternalResult;
            AddLine(doc, "Mã hồ sơ lỗi", _error.Id.ToString());
            AddLine(doc, "Ngày xác nhận lỗi", _error.DetectedAt.ToString("dd/MM/yyyy HH:mm"));
            AddLine(doc, "Người xác nhận", _error.DetectedBy);
            AddLine(doc, "Chương trình ngoại kiểm", result?.ExternalProgram?.Name);
            AddLine(doc, "Đợt ngoại kiểm", result?.ExternalRound?.DisplayName);
            AddLine(doc, "Thiết bị", result?.IdDeviceNavigation?.Name);
            AddLine(doc, "Xét nghiệm", result?.IdTestNavigation?.Name);
            AddLine(doc, "Mẫu / Batch", $"{result?.Sample} / {result?.Batch}");
            AddLine(doc, "Ngày thực hiện", result?.DateRun.ToString("dd/MM/yyyy"));
            AddLine(doc, "Kết quả ngoại kiểm", result?.TempResult);
            AddLine(doc, "Giá trị tham chiếu", result?.ReferenceText ?? result?.ReferenceValue?.ToString());
            AddLine(doc, "Z-score", result?.ZScore?.ToString("0.###"));
            AddLine(doc, "Đánh giá", result?.Evaluation);
            AddLine(doc, "Loại lỗi", _error.ErrorType);
            AddLine(doc, "Mô tả lỗi", _error.Description);

            AddSection(doc, "1. NGUYÊN NHÂN GỐC RỄ", _action.RootCause);
            AddSection(doc, "2. KHẮC PHỤC TỨC THỜI", _action.ImmediateCorrection);
            AddSection(doc, "3. HÀNH ĐỘNG KHẮC PHỤC", _action.CorrectiveActionText);
            AddSection(doc, "4. HÀNH ĐỘNG PHÒNG NGỪA", _action.PreventiveAction);
            AddSection(doc, "5. ĐÁNH GIÁ HIỆU LỰC / BẰNG CHỨNG", _action.EffectivenessEvidence);

            AddLine(doc, "Trạng thái phiếu", _action.Status);
            AddLine(doc, "Người lập phiếu", _action.CreatedBy);
            AddLine(doc, "Ngày lập phiếu", _action.CreatedAt.ToString("dd/MM/yyyy HH:mm"));
            AddLine(doc, "Người đánh giá", _action.ReviewedBy);
            AddLine(doc, "Ngày đánh giá", _action.ReviewedAt?.ToString("dd/MM/yyyy HH:mm"));

            var signatures = new Table { CellSpacing = 0 };
            signatures.Columns.Add(new TableColumn(new GridLength(1, GridUnitType.Star)));
            signatures.Columns.Add(new TableColumn(new GridLength(1, GridUnitType.Star)));
            var group = new TableRowGroup();
            var row = new TableRow();
            row.Cells.Add(SignatureCell("NGƯỜI LẬP PHIẾU"));
            row.Cells.Add(SignatureCell("NGƯỜI PHÊ DUYỆT"));
            group.Rows.Add(row);
            signatures.RowGroups.Add(group);
            signatures.Margin = new Thickness(0, 30, 0, 0);
            doc.Blocks.Add(signatures);

            return doc;
        }

        private static void AddLine(FlowDocument doc, string label, string? value)
        {
            var p = new Paragraph { Margin = new Thickness(0, 1, 0, 1) };
            p.Inlines.Add(new Run(label + ": ") { FontWeight = FontWeights.Bold });
            p.Inlines.Add(new Run(string.IsNullOrWhiteSpace(value) ? "........................................................" : value));
            doc.Blocks.Add(p);
        }

        private static void AddSection(FlowDocument doc, string heading, string? content)
        {
            doc.Blocks.Add(new Paragraph(new Run(heading))
            {
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 12, 0, 3)
            });
            doc.Blocks.Add(new Paragraph(new Run(string.IsNullOrWhiteSpace(content)
                ? "........................................................................................................\n........................................................................................................"
                : content))
            {
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(0.5),
                Padding = new Thickness(7),
                Margin = new Thickness(0, 0, 0, 4),
                MinHeight = 42
            });
        }

        private static TableCell SignatureCell(string title)
        {
            var p = new Paragraph(new Run(title)) { TextAlignment = TextAlignment.Center, FontWeight = FontWeights.Bold };
            p.Inlines.Add(new LineBreak());
            p.Inlines.Add(new Run("(Ký, ghi rõ họ tên)") { FontWeight = FontWeights.Normal, FontSize = 11 });
            p.Inlines.Add(new LineBreak());
            p.Inlines.Add(new LineBreak());
            p.Inlines.Add(new LineBreak());
            return new TableCell(p) { Padding = new Thickness(5), TextAlignment = TextAlignment.Center };
        }

        private void Print_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new System.Windows.Controls.PrintDialog();
            if (dialog.ShowDialog() == true)
            {
                IDocumentPaginatorSource source = DocumentViewer.Document;
                dialog.PrintDocument(source.DocumentPaginator, "Phiếu hành động khắc phục lỗi ngoại kiểm");
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}