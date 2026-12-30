using QC_Management.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace QC_Management.Views
{
    internal static class LotBatchDialogs
    {
        private static Button Button(string title, RoutedEventHandler click)
        {
            var b=new Button { Content=title, Margin=new Thickness(0,0,6,4), Padding=new Thickness(9,4,9,4), MinHeight=32 };
            if (Application.Current.TryFindResource("QC.ActionButton") is Style style) b.Style=style;
            b.Click+=click; return b;
        }
        private static DataGrid Grid(object source,bool editable)
            => new() { ItemsSource=(System.Collections.IEnumerable)source, AutoGenerateColumns=false,
                CanUserAddRows=false, IsReadOnly=!editable, ColumnHeaderHeight=38, MinRowHeight=28 };
        private static DataGridTextColumn Text(string title,string path, double width=0,bool readOnly=true)
            => new() { Header=title, Binding=new Binding(path) { UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged,
                Mode=readOnly?BindingMode.OneWay:BindingMode.TwoWay }, IsReadOnly=readOnly,
                Width=width>0?new DataGridLength(width):new DataGridLength(1,DataGridLengthUnitType.Star) };
        private static bool Commit(DataGrid grid) => grid.CommitEdit(DataGridEditingUnit.Cell,true) && grid.CommitEdit(DataGridEditingUnit.Row,true);
        private static Window Dialog(Window owner,string title,double width,double height)
            => new() { Owner=owner,Title=title,Width=Math.Min(width,SystemParameters.WorkArea.Width),
                Height=Math.Min(height,SystemParameters.WorkArea.Height),MinWidth=Math.Min(550,SystemParameters.WorkArea.Width),
                MinHeight=Math.Min(350,SystemParameters.WorkArea.Height),WindowStartupLocation=WindowStartupLocation.CenterOwner };
        private static DockPanel Body(Window window)
        { var panel=new DockPanel {Margin=new Thickness(12)};window.Content=panel;return panel; }
        private static void AddDock(DockPanel panel,UIElement child,Dock dock)
        { DockPanel.SetDock(child,dock);panel.Children.Add(child); }

        private sealed class PickRow : BaseViewModel
        {
            public LotVerificationScope Scope { get; }
            public string Lot => $"{Scope.Lot} / {Scope.DetailLot}";
            public string Test => Scope.Test;
            public string Level => Scope.Level;
            public string Expires => Scope.ExpirationDate.ToString("dd/MM/yyyy");
            private bool _selected;
            public bool Selected { get=>_selected; set=>SetProperty(ref _selected,value); }
            public PickRow(LotVerificationScope s) { Scope=s; }
        }

        public static List<LotVerificationScope>? PickRanges(Window owner,List<LotVerificationScope> available)
        {
            var rows=available.Select(s=>new PickRow(s)).ToList();
            var dialog=Dialog(owner,"Chọn các LOT, level và xét nghiệm trong đợt",820,590);
            var body=Body(dialog);var header=new StackPanel();
            header.Children.Add(new TextBlock {Text="Có thể chọn nhiều LOT và level. Mỗi range chỉ thêm một lần.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)});
            var filters=new WrapPanel();header.Children.Add(filters);
            var lot=new ComboBox {Width=235,Margin=new Thickness(0,0,8,4),ItemsSource=new[]{"Tất cả LOT"}.Concat(rows.Select(r=>r.Lot).Distinct()).ToArray(),SelectedIndex=0};
            filters.Children.Add(lot);var grid=Grid(rows,true);
            grid.Columns.Add(new DataGridCheckBoxColumn {Header="Chọn",Binding=new Binding(nameof(PickRow.Selected)){UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},Width=55});
            grid.Columns.Add(Text("LOT / LOT chi tiết","Lot",170)); grid.Columns.Add(Text("Level","Level",80));
            grid.Columns.Add(Text("Xét nghiệm","Test"));grid.Columns.Add(Text("Hạn sử dụng","Expires",110));
            IEnumerable<PickRow> Filtered() => lot.SelectedIndex<=0?rows:rows.Where(r=>r.Lot==(string)lot.SelectedItem);
            lot.SelectionChanged+=(_,_)=>{Commit(grid);grid.ItemsSource=Filtered().ToList();};
            filters.Children.Add(Button("Chọn tất cả đang lọc",(_,_)=>{Commit(grid);foreach(var r in Filtered())r.Selected=true;}));
            filters.Children.Add(Button("Bỏ chọn tất cả",(_,_)=>{Commit(grid);foreach(var r in rows)r.Selected=false;}));
            AddDock(body,header,Dock.Top);var bottom=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
            bottom.Children.Add(Button("Thêm các dòng đã chọn",(_,_)=>{if(Commit(grid))dialog.DialogResult=true;}));
            bottom.Children.Add(Button("Hủy",(_,_)=>dialog.Close()));AddDock(body,bottom,Dock.Bottom);
            body.Children.Add(grid);
            return dialog.ShowDialog()==true?rows.Where(r=>r.Selected).Select(r=>r.Scope).ToList():null;
        }

        public static bool EditMethods(Window owner,int deviceId,string deviceName)
        {
            var rows=LotVerificationBatchService.MethodRows(deviceId);
            var dialog=Dialog(owner,$"Danh mục phương pháp xét nghiệm · {deviceName}",850,620);
            var body=Body(dialog);
            AddDock(body,new TextBlock {Text="Khai báo một lần theo thiết bị và xét nghiệm, dùng chung mọi LOT/level; hồ sơ cũ giữ phương pháp đã lưu.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)},Dock.Top);
            var grid=Grid(rows,true);grid.Columns.Add(Text("Xét nghiệm","Test",170));grid.Columns.Add(Text("Đơn vị","Unit",90));
            grid.Columns.Add(Text("Phương pháp xét nghiệm","Method",0,false));grid.Columns.Add(Text("Người cập nhật","UpdatedBy",135));
            var bottom=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
            bottom.Children.Add(Button("Lưu danh mục",(_,_)=>{
                try { if(!Commit(grid))return;LotVerificationBatchService.SaveMethods(deviceId,rows);dialog.DialogResult=true; }
                catch(Exception ex){MessageBox.Show(dialog,LotVerificationBatchService.Error(ex),"Phương pháp xét nghiệm");}
            }));
            bottom.Children.Add(Button("Đóng",(_,_)=>dialog.Close()));AddDock(body,bottom,Dock.Bottom);
            body.Children.Add(grid);return dialog.ShowDialog()==true;
        }

        private static DateTime Day(string text)
        {
            if(!DateTime.TryParseExact(text.Trim(),new[]{"dd/MM/yyyy","d/M/yyyy","yyyy-MM-dd"},
                CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))
                throw new InvalidOperationException($"Ngày không hợp lệ: {text}");
            return date.Date;
        }

        public static bool Detail(Window owner,LotBatchRow row,bool editable)
        {
            var dialog=Dialog(owner,$"Chi tiết · {row.Scope.Test} · {row.Lot} · {row.Level}",970,720);
            var points=new ObservableCollection<LotVerificationWindow.PointRow>(row.Points.Select(p=>new LotVerificationWindow.PointRow(p)));
            var body=Body(dialog);
            AddDock(body,new TextBlock{Text=$"{row.Scope.Device} | {row.Method} | {row.Unit} | HSD {row.Scope.ExpirationDate:dd/MM/yyyy}",FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)},Dock.Top);
            var pointsPanel=new DockPanel {Margin=new Thickness(4)};
            var header=new StackPanel();
            var stats=new TextBlock{Text=$"Số điểm = {row.Stats.Count} · Số ngày = {row.Stats.Days} · Mean = {row.Mean} · SD = {row.Sd} · CV = {row.Cv}%",Margin=new Thickness(0,4,0,4),TextWrapping=TextWrapping.Wrap};header.Children.Add(stats);
            var grid=Grid(points,editable);
            grid.Columns.Add(Text("Ngày chạy","Date",110,!editable));grid.Columns.Add(Text("Kết quả","Value",100,!editable));grid.Columns.Add(Text("ID IQC","ResultId",90));
            grid.Columns.Add(new DataGridCheckBoxColumn {Header="Loại trừ",Binding=new Binding("Excluded"){UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},Width=75,IsReadOnly=!editable});
            grid.Columns.Add(Text("Lý do loại trừ","Reason",0,!editable));
            List<LotObservation> ReadPoints()
            {
                if(!Commit(grid))throw new InvalidOperationException("Hoàn thành ô đang nhập.");
                return points.Select(p=>new LotObservation(Day(p.Date),LotBatchRow.Number(p.Value,"Kết quả")??
                    throw new InvalidOperationException("Kết quả không được để trống."),p.ResultId,p.Excluded,p.Reason.Trim())).ToList();
            }
            void Refresh()
            {
                var s=LotVerificationMath.Calculate(ReadPoints());
                stats.Text=$"n={s.Count} · {s.Days} ngày · Mean={LotBatchRow.Fmt(s.Mean)} · SD={LotBatchRow.Fmt(s.Sd)} · CV={LotBatchRow.Fmt(s.Cv)}%";
            }
            void Safe(Action a){try{a();}catch(Exception ex){MessageBox.Show(dialog,LotVerificationBatchService.Error(ex),"Chi tiết");}}
            if(editable)
            {
                var toolbar=new WrapPanel();
                toolbar.Children.Add(Button("+ Điểm đo",(_,_)=>{var p=new LotVerificationWindow.PointRow{Date=DateTime.Today.ToString("dd/MM/yyyy")};points.Add(p);grid.SelectedItem=p;}));
                toolbar.Children.Add(Button("Xóa điểm chọn",(_,_)=>{foreach(var p in grid.SelectedItems.OfType<LotVerificationWindow.PointRow>().ToArray())points.Remove(p);}));
                toolbar.Children.Add(Button("Dán ngày + kết quả (Excel)",(_,_)=>Safe(()=>{
                    var added=new List<LotVerificationWindow.PointRow>();
                    foreach(var line in Clipboard.GetText().Replace("\r","").Split('\n',StringSplitOptions.RemoveEmptyEntries))
                    {
                        var parts=line.Split('\t');if(parts.Length!=2)parts=line.Split(';');
                        if(parts.Length!=2)throw new InvalidOperationException("Mỗi dòng cần có ngày và kết quả (hai cột Excel hoặc phân cách dấu ;).");
                        var d=Day(parts[0]);var v=LotBatchRow.Number(parts[1],"Kết quả")??throw new InvalidOperationException("Thiếu kết quả.");
                        added.Add(new LotVerificationWindow.PointRow(new LotObservation(d,v)));
                    }
                    foreach(var p in added)points.Add(p); Refresh();
                })));
                toolbar.Children.Add(Button("Tính thống kê",(_,_)=>Safe(Refresh)));
                header.Children.Add(toolbar);
            }
            AddDock(pointsPanel,header,Dock.Top);
            pointsPanel.Children.Add(grid);
            var fields=new StackPanel {Margin=new Thickness(6)};
            fields.Children.Add(new TextBlock {Text="Chỉ bổ sung nếu xét nghiệm này dùng thông tin hoặc tiêu chí khác với hồ sơ chung.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
            fields.Children.Add(new TextBlock {Text=$"Mean/SD NSX: {row.Manufacturer}    |    Mean/SD trước hiệu chỉnh: {row.Current}",FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
            var first=new WrapPanel();
            TextBox Field(Panel parent,string label,string value,double width)
            { var stack=new StackPanel{Margin=new Thickness(0,0,8,8)};stack.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap});
              var x=new TextBox{Text=value,Width=width,IsReadOnly=!editable};
              if(double.IsNaN(width)){x.AcceptsReturn=true;x.TextWrapping=TextWrapping.Wrap;x.MinHeight=44;}
              stack.Children.Add(x);parent.Children.Add(stack);return x; }
            var lo=Field(first,"NSX giới hạn thấp",LotBatchRow.Edit(row.ManufacturerLow),125);
            var hi=Field(first,"NSX giới hạn cao",LotBatchRow.Edit(row.ManufacturerHigh),125);
            var cv=Field(first,"CV dài hạn (%)",LotBatchRow.Edit(row.HistoricalCv),120);
            var sd=Field(first,"SD lịch sử",LotBatchRow.Edit(row.HistoricalSd),120);
            fields.Children.Add(first);
            var overrides=new WrapPanel();
            var minN=Field(overrides,"Số điểm riêng (nếu có)",row.MinimumCountOverride?.ToString()??"",145);
            var days=Field(overrides,"Số ngày riêng",row.MinimumDaysOverride?.ToString()??"",125);
            var maxCv=Field(overrides,"CV tối đa riêng (%)",LotBatchRow.Edit(row.MaximumCvOverride),145);
            fields.Children.Add(overrides);
            var source=Field(fields,"Nguồn NSX riêng (để trống nếu dùng nguồn chung)",row.ManufacturerReference,double.NaN);
            var rationale=Field(fields,"Căn cứ chọn giới hạn riêng (để trống nếu dùng căn cứ chung)",row.Rationale,double.NaN);
            var declined=Field(fields,"Lý do không đề nghị áp dụng (nếu không đạt/không chọn)",row.NotApplied,double.NaN);
            var bottom=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
            if(editable)bottom.Children.Add(Button("Lưu chi tiết vào hồ sơ",(_,_)=>Safe(()=>{
                var read=ReadPoints();var lower=LotBatchRow.Number(lo.Text,"Giới hạn NSX thấp");var upper=LotBatchRow.Number(hi.Text,"Giới hạn NSX cao");
                var hcv=LotBatchRow.Number(cv.Text,"CV dài hạn");var hsd=LotBatchRow.Number(sd.Text,"SD lịch sử");
                var ownN=LotBatchRow.Integer(minN.Text,"n riêng");var ownDays=LotBatchRow.Integer(days.Text,"số ngày riêng");
                var ownCv=LotBatchRow.Number(maxCv.Text,"CV tối đa riêng");
                if(ownN is <2||ownDays is <1||ownCv is <=0)throw new InvalidOperationException("Tiêu chí riêng không hợp lệ.");
                _=LotVerificationMath.Calculate(read);
                foreach(var p in read)
                    if(p.Date.Date<row.Scope.ProductionDate || p.Date.Date>row.Scope.ExpirationDate || p.Date.Date>DateTime.Today ||
                       (p.Excluded && string.IsNullOrWhiteSpace(p.ExclusionReason)))
                        throw new InvalidOperationException("Kiểm tra ngày trong hạn LOT và lý do loại trừ.");
                if(lower.HasValue!=upper.HasValue || (lower.HasValue && lower.Value>=upper!.Value) || hcv is <=0 || hsd is <=0)
                    throw new InvalidOperationException("Giới hạn NSX, CV/SD lịch sử không hợp lệ.");
                row.ManufacturerLow=lower;row.ManufacturerHigh=upper;row.HistoricalCv=hcv;row.HistoricalSd=hsd;
                row.MinimumCountOverride=ownN;row.MinimumDaysOverride=ownDays;row.MaximumCvOverride=ownCv;
                row.ManufacturerReference=source.Text.Trim();row.Rationale=rationale.Text.Trim();row.NotApplied=declined.Text.Trim();row.Points=read;row.Accept=false;
                dialog.DialogResult=true;
            })));
            bottom.Children.Add(Button(editable?"Hủy":"Đóng",(_,_)=>dialog.Close()));AddDock(body,bottom,Dock.Bottom);
            var tabs=new TabControl();
            if(Application.Current.TryFindResource("QC.SigmaTabs") is Style tabStyle)tabs.Style=tabStyle;
            tabs.Items.Add(new TabItem{Header="Điểm đo thực nghiệm",Content=pointsPanel});
            tabs.Items.Add(new TabItem{Header="Thông tin riêng / căn cứ",Content=new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
            // Commit the active cell before switching away from the point-entry grid.
            tabs.SelectionChanged+=(_,e)=>{if(e.Source==tabs&&tabs.SelectedIndex==1&&!Commit(grid))tabs.SelectedIndex=0;};
            body.Children.Add(tabs);
            return dialog.ShowDialog()==true;
        }
    }
}
