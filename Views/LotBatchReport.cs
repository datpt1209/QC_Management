using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace QC_Management.Views
{
    internal static class LotBatchReport
    {
        private static string F(double? x)=>LotBatchRow.Fmt(x);
        private static string Range(double? mean,double? sd)=>LotBatchRow.Range(mean,sd);
        private static void Heading(FlowDocument doc,string value,bool bold=false)
        {
            var p=new Paragraph(new Run(value)){Margin=new Thickness(0,4,0,4)};
            if(bold)p.FontWeight=FontWeights.Bold;doc.Blocks.Add(p);
        }
        private static void Table(FlowDocument doc,string[] headers,IEnumerable<string[]> rows)
        {
            var table=new Table{CellSpacing=0};
            foreach(var _ in headers)table.Columns.Add(new TableColumn{Width=new GridLength(1,GridUnitType.Star)});
            var group=new TableRowGroup();table.RowGroups.Add(group);
            void Row(string[] values,bool header)
            {
                var row=new TableRow();
                foreach(var value in values)
                {
                    var p=new Paragraph(new Run(value)){Margin=new Thickness(3)};
                    if(header)p.FontWeight=FontWeights.Bold;
                    row.Cells.Add(new TableCell(p){BorderBrush=Brushes.Black,BorderThickness=new Thickness(0.5)});
                }
                group.Rows.Add(row);
            }
            Row(headers,true);foreach(var row in rows)Row(row,false);doc.Blocks.Add(table);
        }
        public static void Print(LotVerificationBatch record,IEnumerable<LotVerificationBatch> history)
        {
            var data=record.Snapshot();
            var rows=data.Lines.OrderBy(l=>l.Verification.Scope.Lot).ThenBy(l=>l.Verification.Scope.DetailLot)
                .ThenBy(l=>l.Verification.Scope.Level).ThenBy(l=>l.Verification.Scope.Test).ToArray();
            var doc=new FlowDocument{FontFamily=new FontFamily("Times New Roman"),FontSize=10,PagePadding=new Thickness(25)};
            Heading(doc,"BỆNH VIỆN TRIỀU AN · KHOA XÉT NGHIỆM",true);
            Heading(doc,"HỒ SƠ THỐNG KÊ VÀ HIỆU CHỈNH GIỚI HẠN KIỂM SOÁT",true);
            Heading(doc,$"{data.DeviceName} · {data.Title} · {data.BatchDate:dd/MM/yyyy} · {record.Code} · {record.Status}");
            Heading(doc,$"Người lập: {record.Author} · Người thao tác: {record.Actor} · {record.Time} · {rows.Length} range / {rows.Count(x=>x.Accept)} đề nghị áp dụng");
            Heading(doc,$"SOP: {data.Sop} · n tối thiểu: {data.MinimumCount} · ngày tối thiểu: {data.MinimumDays} · CV tối đa (nếu có): {F(data.MaximumCv)}%");
            foreach(var g in rows.GroupBy(x=>(x.Verification.Scope.Lot,x.Verification.Scope.DetailLot,x.Verification.Scope.Level,x.Verification.Scope.ExpirationDate)))
                Heading(doc,$"LOT {g.Key.Lot} / {g.Key.DetailLot} · Level {g.Key.Level} · HSD {g.Key.ExpirationDate:dd/MM/yyyy}");
            Heading(doc,"1. Thống kê thực nghiệm của phòng xét nghiệm",true);
            Table(doc,new[]{"LOT / Level","Xét nghiệm / ĐVT","Phương pháp XN","n / ngày","Mean","SD","CV (%)","Range ±2SD / khoảng"},
                rows.Select(l=>{var v=l.Verification;var s=v.Statistics;return new[]{
                    $"{v.Scope.Lot}/{v.Scope.DetailLot} · {v.Scope.Level}",$"{v.Scope.Test} / {v.Scope.Unit}",v.Method,
                    $"{s.Count} / {s.Days}",F(s.Mean),F(s.Sd),F(s.Cv),$"{Range(s.Mean,s.Sd)} / {F(s.Sd*4)}"};}));
            Heading(doc,"2. Nhà sản xuất và giới hạn kiểm soát đề xuất tại PXN",true);
            Table(doc,new[]{"LOT / Level","Xét nghiệm","NSX Mean/SD","NSX Range / khoảng","Mean/SD trước đợt","Mean/SD đề xuất","Range ±2SD / khoảng","Cách chọn SD","Đề nghị áp dụng"},
                rows.Select(l=>{var v=l.Verification;return new[]{
                    $"{v.Scope.Lot}/{v.Scope.DetailLot} · {v.Scope.Level}",v.Scope.Test,
                    $"{F(v.Scope.ManufacturerMean)} / {F(v.Scope.ManufacturerSd)}",
                    $"{F(v.ManufacturerLow)} – {F(v.ManufacturerHigh)} / {F(v.ManufacturerHigh-v.ManufacturerLow)}",
                    $"{F(v.Scope.CurrentMean??v.Scope.LabMean)} / {F(v.Scope.CurrentSd??v.Scope.LabSd)}",
                    $"{F(v.ProposedMean)} / {F(v.ProposedSd)}",$"{Range(v.ProposedMean,v.ProposedSd)} / {F(v.ProposedSd*4)}",
                    v.Approach,l.Accept?"Có":$"Không · {l.NotAppliedReason}"};}));
            Heading(doc,"3. Căn cứ và kết luận",true);
            Heading(doc,$"Nguồn NSX chung: {data.ManufacturerReference}");
            Heading(doc,$"Căn cứ chọn giới hạn chung: {data.CommonRationale}");
            foreach(var line in rows)
            {
                var v=line.Verification;
                if(v.HistoricalCv.HasValue||v.HistoricalSd.HasValue||v.RangeRationale!=data.CommonRationale||v.ManufacturerReference!=data.ManufacturerReference||
                    v.MinimumCount!=data.MinimumCount||v.MinimumDays!=data.MinimumDays||v.MaximumCv!=data.MaximumCv)
                    Heading(doc,$"{v.Scope.Label}: {v.Approach} · CV dài hạn {F(v.HistoricalCv)}% · SD lịch sử {F(v.HistoricalSd)} · n/ngày tối thiểu {v.MinimumCount}/{v.MinimumDays}, CV tối đa {F(v.MaximumCv)}% · {v.RangeRationale} · Nguồn NSX: {v.ManufacturerReference}");
            }
            Heading(doc,$"Kết luận: {data.Conclusion}");
            Heading(doc,"4. Lịch sử hồ sơ",true);
            foreach(var h in history.Where(h=>h.FileId==record.FileId&&h.StepNo<=record.StepNo).OrderBy(h=>h.StepNo))
                Heading(doc,$"{h.Time} · {h.Status} · {h.Actor} {h.Reason}");
            Heading(doc,"Khoảng Range = giới hạn trên − dưới. Hồ sơ chỉ ghi đề nghị cho đến khi có trạng thái đã áp dụng; không dùng ±2SD làm quy tắc tự loại điểm.");
            var append=MessageBox.Show("In thêm phụ lục dữ liệu điểm đo gốc? (Có thể nhiều trang.)","In hồ sơ",
                MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.No);
            if(append==MessageBoxResult.Cancel)return;
            if(append==MessageBoxResult.Yes)
            {
                Heading(doc,"PHỤ LỤC. ĐIỂM ĐO GỐC VÀ LÝ DO LOẠI TRỪ",true);
                foreach(var l in rows)
                {
                    var v=l.Verification;
                    Heading(doc,$"{v.Scope.Label} · {v.Method}",true);
                    Table(doc,new[]{"Ngày","Kết quả","ID IQC","Loại trừ","Lý do"},
                        v.Observations.Select(p=>new[]{p.Date.ToString("dd/MM/yyyy"),F(p.Value),p.ResultId?.ToString()??"Nhập tay",p.Excluded?"Có":"Không",p.ExclusionReason}));
                }
            }
            var dialog=new PrintDialog();
            if(dialog.PrintTicket!=null)dialog.PrintTicket.PageOrientation=System.Printing.PageOrientation.Landscape;
            if(dialog.ShowDialog()==true)
            {
                doc.PageWidth=dialog.PrintableAreaWidth;doc.PageHeight=dialog.PrintableAreaHeight;
                doc.ColumnWidth=Math.Max(1,dialog.PrintableAreaWidth-50);
                dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator,record.Code);
            }
        }
    }
}
