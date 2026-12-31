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
            var b=new Button { Content=title, Margin=new Thickness(0,0,6,4), Padding=new Thickness(9,4,9,4), MinHeight=32, Foreground=System.Windows.Media.Brushes.Black };
            if (Application.Current.TryFindResource("QC.ActionButton") is Style style) b.Style=style;
            b.Click+=click; return b;
        }
        private static DataGrid Grid(Window dialog,object source,bool editable)
            => new() { ItemsSource=(System.Collections.IEnumerable)source, AutoGenerateColumns=false,
                CanUserAddRows=false, IsReadOnly=!editable, Style=(Style)dialog.FindResource("LotGrid") };
        private static DataGridTextColumn Text(Window dialog,string title,string path, double width=0,bool readOnly=true)
            => new() { Header=title, Binding=new Binding(path) { UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged,
                Mode=readOnly?BindingMode.OneWay:BindingMode.TwoWay }, IsReadOnly=readOnly,
                ElementStyle=(Style)dialog.FindResource("LotCellText"),
                EditingElementStyle=readOnly?null:(Style)dialog.FindResource("LotCellInput"),
                CellStyle=readOnly?null:(Style)dialog.FindResource("LotEditableCell"),
                Width=width>0?new DataGridLength(width):new DataGridLength(1,DataGridLengthUnitType.Star) };
        private static bool Commit(DataGrid grid) => grid.CommitEdit(DataGridEditingUnit.Cell,true) && grid.CommitEdit(DataGridEditingUnit.Row,true);
        private static Window Dialog(Window owner,string title,double width,double height)
        {
            var window=new Window { Owner=owner,Title=title,Foreground=System.Windows.Media.Brushes.Black,
                Width=Math.Min(width,SystemParameters.WorkArea.Width),
                Height=Math.Min(height,SystemParameters.WorkArea.Height),MinWidth=Math.Min(550,SystemParameters.WorkArea.Width),
                MinHeight=Math.Min(350,SystemParameters.WorkArea.Height),WindowStartupLocation=WindowStartupLocation.CenterOwner };
            window.Resources.MergedDictionaries.Add(new ResourceDictionary {
                Source=new Uri("/QC_Management;component/ResourceXAML/LotVerificationTheme.xaml",UriKind.Relative)
            });
            return window;
        }
        private static DockPanel Body(Window window)
        { var panel=new DockPanel {Margin=new Thickness(12)};window.Content=panel;return panel; }
        private static void AddDock(DockPanel panel,UIElement child,Dock dock)
        { DockPanel.SetDock(child,dock);panel.Children.Add(child); }

        private sealed class PickRow : BaseViewModel
        {
            public LotVerificationScope Scope { get; }
            public string NDays { get; }
            public string Lot => Scope.Lot==Scope.DetailLot||string.IsNullOrWhiteSpace(Scope.DetailLot)?Scope.Lot:$"{Scope.Lot} / {Scope.DetailLot}";
            public string Test => Scope.Test;
            public string Level => Scope.Level;
            public string Expires => Scope.ExpirationDate.ToString("dd/MM/yyyy");
            private bool _selected;
            public bool Selected { get=>_selected; set=>SetProperty(ref _selected,value); }
            public PickRow(LotRangeCandidate candidate) { Scope=candidate.Scope; NDays=$"{candidate.Coverage.Count} / {candidate.Coverage.Days}"; }
        }

        public static List<LotVerificationScope>? PickRanges(Window owner,List<LotRangeCandidate> available,
            DateTime start,DateTime end,int minimumCount,int minimumDays)
        {
            var rows=available.Select(c=>new PickRow(c)).ToList();
            var dialog=Dialog(owner,"Chọn LOT / xét nghiệm",900,590);
            var body=Body(dialog);var header=new StackPanel();
            header.Children.Add(new TextBlock {Text=$"LOT đang sử dụng, còn hạn · {start:dd/MM/yyyy} – {end:dd/MM/yyyy} · Tối thiểu {minimumCount} điểm, {minimumDays} ngày (không tính điểm đã loại trừ).",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)});
            var filters=new WrapPanel();header.Children.Add(filters);
            ComboBox Filter(string label,double width,IEnumerable<string> values)
            {
                var combo=new ComboBox {Width=width,Margin=new Thickness(0,0,8,4),
                    ItemsSource=new[]{label}.Concat(values.Distinct().OrderBy(v=>v,StringComparer.CurrentCultureIgnoreCase)).ToArray(),
                    SelectedIndex=0,Style=(Style)dialog.FindResource("LotSystemComboBox")};
                filters.Children.Add(combo);return combo;
            }
            var test=Filter("Tất cả xét nghiệm",220,rows.Select(r=>r.Test));
            var lot=Filter("Tất cả LOT",205,rows.Select(r=>r.Scope.Lot));
            var grid=Grid(dialog,rows,true);
            grid.Columns.Add(new DataGridCheckBoxColumn {Header="Chọn",Binding=new Binding(nameof(PickRow.Selected)){UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},Width=68});
            grid.Columns.Add(Text(dialog,"Xét nghiệm","Test"));grid.Columns.Add(Text(dialog,"LOT / LOT chi tiết","Lot",175));
            grid.Columns.Add(Text(dialog,"Level","Level",75));grid.Columns.Add(Text(dialog,"Điểm / ngày","NDays",110));grid.Columns.Add(Text(dialog,"Hạn sử dụng","Expires",115));
            IEnumerable<PickRow> Filtered()=>rows.Where(r=>(test.SelectedIndex<=0||r.Test==(string)test.SelectedItem)&&
                (lot.SelectedIndex<=0||r.Scope.Lot==(string)lot.SelectedItem));
            var count=new TextBlock {Margin=new Thickness(0,2,0,4),Foreground=System.Windows.Media.Brushes.Black};
            void Refresh()
            {
                if(!Commit(grid))return;
                var visible=Filtered().ToList();grid.ItemsSource=visible;
                count.Text=$"{visible.Count}/{rows.Count} range đủ dữ liệu";
            }
            test.SelectionChanged+=(_,_)=>Refresh();lot.SelectionChanged+=(_,_)=>Refresh();
            filters.Children.Add(Button("Chọn tất cả đang lọc",(_,_)=>{if(Commit(grid))foreach(var r in Filtered())r.Selected=true;}));
            filters.Children.Add(Button("Bỏ chọn tất cả",(_,_)=>{if(Commit(grid))foreach(var r in rows)r.Selected=false;}));
            header.Children.Add(count);Refresh();
            AddDock(body,header,Dock.Top);var bottom=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
            bottom.Children.Add(Button("Thêm các dòng đã chọn",(_,_)=>{if(Commit(grid)&&rows.Any(r=>r.Selected))dialog.DialogResult=true;}));
            bottom.Children.Add(Button("Hủy",(_,_)=>dialog.Close()));AddDock(body,bottom,Dock.Bottom);
            body.Children.Add(grid);
            return dialog.ShowDialog()==true?rows.Where(r=>r.Selected).Select(r=>r.Scope).ToList():null;
        }

        private sealed record ReviewQueueRow(LotVerificationBatch Record,string Device)
        {
            public string Code=>Record.Code;
            public string Title=>Record.Title;
            public string Author=>Record.Author;
            public string Time=>Record.Time;
            public string Status=>Record.State==LotVerificationStage.Approved?"Đã duyệt · Chưa áp dụng":Record.Status;
        }

        public static LotVerificationBatch? PickReviewQueue(Window owner,List<LotVerificationBatch> records,
            IReadOnlyDictionary<int,string> devices)
        {
            if(records.Count==0){MessageBox.Show(owner,"Không có hồ sơ chờ duyệt hoặc chờ áp dụng.","Hồ sơ chờ duyệt");return null;}
            var rows=records.Select(r=>new ReviewQueueRow(r,devices.TryGetValue(r.DeviceId,out var name)?name:$"#{r.DeviceId}")).ToList();
            var dialog=Dialog(owner,"Hồ sơ chờ duyệt / áp dụng · Tất cả thiết bị",1000,550);
            var body=Body(dialog);
            AddDock(body,new TextBlock{Text=$"{rows.Count} hồ sơ · Chọn một hồ sơ để xem xét. Phê duyệt không thay đổi range.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)},Dock.Top);
            var grid=Grid(dialog,rows,false);grid.SelectionMode=DataGridSelectionMode.Single;
            grid.Columns.Add(Text(dialog,"Mã hồ sơ","Code",135));grid.Columns.Add(Text(dialog,"Thiết bị","Device",130));
            grid.Columns.Add(Text(dialog,"Tên hồ sơ","Title"));grid.Columns.Add(Text(dialog,"Người lập","Author",125));
            grid.Columns.Add(Text(dialog,"Thời điểm","Time",130));grid.Columns.Add(Text(dialog,"Trạng thái","Status",155));
            var filter=new ComboBox{Width=230,Margin=new Thickness(0,0,0,8),HorizontalAlignment=HorizontalAlignment.Left,
                Style=(Style)dialog.FindResource("LotSystemComboBox"),ItemsSource=new[]{"Tất cả","Chờ duyệt","Đã duyệt · Chưa áp dụng"},SelectedIndex=0};
            filter.SelectionChanged+=(_,_)=>{grid.ItemsSource=filter.SelectedIndex<=0?rows:rows.Where(x=>x.Status==(string)filter.SelectedItem).ToList();};
            AddDock(body,filter,Dock.Top);
            var bottom=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
            bottom.Children.Add(Button("Mở hồ sơ",(_,_)=>{if(grid.SelectedItem is ReviewQueueRow)dialog.DialogResult=true;}));
            bottom.Children.Add(Button("Đóng",(_,_)=>dialog.Close()));AddDock(body,bottom,Dock.Bottom);
            body.Children.Add(grid);
            return dialog.ShowDialog()==true?(grid.SelectedItem as ReviewQueueRow)?.Record:null;
        }

        public static bool EditMethods(Window owner,int deviceId,string deviceName)
        {
            var rows=LotVerificationBatchService.MethodRows(deviceId);
            var dialog=Dialog(owner,$"Danh mục phương pháp xét nghiệm · {deviceName}",850,620);
            var body=Body(dialog);
            AddDock(body,new TextBlock {Text="Khai báo một lần cho từng xét nghiệm trên thiết bị này. Hồ sơ hiệu chỉnh range mới tự lấy phương pháp; hồ sơ đã gửi duyệt giữ nguyên dữ liệu đã lưu.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)},Dock.Top);
            var grid=Grid(dialog,rows,true);grid.Columns.Add(Text(dialog,"Xét nghiệm","Test",170));grid.Columns.Add(Text(dialog,"Đơn vị","Unit",90));
            grid.Columns.Add(Text(dialog,"Phương pháp xét nghiệm","Method",0,false));grid.Columns.Add(Text(dialog,"Người cập nhật","UpdatedBy",135));
            var searchPanel=new WrapPanel{Margin=new Thickness(0,0,0,6)};
            searchPanel.Children.Add(new TextBlock{Text="Tìm xét nghiệm:",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});
            var search=new TextBox{Width=240,Height=34,Padding=new Thickness(8,3,8,3)};
            searchPanel.Children.Add(search);
            var view=CollectionViewSource.GetDefaultView(rows);
            grid.ItemsSource=view;
            search.TextChanged+=(_,_)=>{
                if(!Commit(grid))return;
                string q=search.Text.Trim();
                view.Filter=o=>o is AnalyticalMethodRow r&&(q.Length==0||r.Test.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0);
                view.Refresh();
            };
            AddDock(body,searchPanel,Dock.Top);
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

        public static bool Detail(Window owner,LotBatchRow row,bool editable,bool showAdditional=false)
        {
            var dialog=Dialog(owner,$"Chi tiết · {row.Scope.Test} · {row.Lot} · {row.Level}",970,720);
            var points=new ObservableCollection<LotVerificationWindow.PointRow>(row.Points.Select(p=>new LotVerificationWindow.PointRow(p)));
            var body=Body(dialog);
            var identity=new StackPanel {Margin=new Thickness(0,0,0,8)};
            identity.Children.Add(new TextBlock {Text=$"Xét nghiệm: {row.Test}",FontWeight=FontWeights.Bold,FontSize=18,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4)});
            identity.Children.Add(new TextBlock {Text=$"LOT: {row.Lot}    |    Level: {row.Level}    |    HSD: {row.Scope.ExpirationDate:dd/MM/yyyy}",FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
            identity.Children.Add(new TextBlock {Text=$"Thiết bị: {row.Scope.Device}    |    Phương pháp: {row.Method}    |    ĐVT: {row.Unit}",TextWrapping=TextWrapping.Wrap});
            AddDock(body,identity,Dock.Top);
            var pointsPanel=new DockPanel {Margin=new Thickness(4)};
            var header=new StackPanel();
            var stats=new TextBlock{Text=$"Số điểm = {row.Stats.Count} · Số ngày = {row.Stats.Days} · Mean = {row.Mean} · SD = {row.Sd} · CV = {row.Cv}%",Margin=new Thickness(0,4,0,4),TextWrapping=TextWrapping.Wrap};header.Children.Add(stats);
            var grid=Grid(dialog,points,editable);
            grid.Columns.Add(Text(dialog,"Ngày chạy","Date",108,!editable));
            var lotColumn=Text(dialog,"LOT",nameof(LotBatchRow.Lot),120);
            // Every observation belongs to this immutable device/test/LOT/level scope.
            lotColumn.Binding=new Binding(nameof(LotBatchRow.Lot)){Source=row,Mode=BindingMode.OneWay};
            grid.Columns.Add(lotColumn);
            grid.Columns.Add(Text(dialog,"Kết quả","Value",90,!editable));grid.Columns.Add(Text(dialog,"ID IQC","ResultId",80));
            grid.Columns.Add(new DataGridCheckBoxColumn {Header="Loại trừ",Binding=new Binding("Excluded"){UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},Width=75,IsReadOnly=!editable});
            grid.Columns.Add(Text(dialog,"Lý do loại trừ","Reason",0,!editable));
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
            fields.Children.Add(new TextBlock {Text="Không cần nhập mục này nếu xét nghiệm dùng chung tiêu chí và căn cứ của hồ sơ. Chỉ bổ sung dữ liệu riêng khi thật sự cần.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
            fields.Children.Add(new TextBlock {Text=$"Mean/SD NSX: {row.Manufacturer}    |    Mean/SD trước hiệu chỉnh: {row.Current}",FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
            fields.Children.Add(new TextBlock{Text="Thông tin nguồn và dữ liệu lịch sử (nếu có)",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,0,4)});
            fields.Children.Add(new TextBlock{Text="Nhập giới hạn NSX theo tài liệu LOT; CV/SD lịch sử chỉ cần cho phương pháp tương ứng, cũng có thể nhập ngay tại bảng bước 2.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)});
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
            fields.Children.Add(new TextBlock{Text="Tiêu chí riêng khác so với SOP chung (không bắt buộc)",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,0,4)});
            fields.Children.Add(new TextBlock{Text="Ví dụ: chỉ tiêu này có tiêu chí được phê duyệt khác với 20 điểm / 20 ngày. Để trống để dùng tiêu chí chung.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)});
            var overrides=new WrapPanel();
            var minN=Field(overrides,"Số điểm riêng (nếu có)",row.MinimumCountOverride?.ToString()??"",145);
            var days=Field(overrides,"Số ngày riêng",row.MinimumDaysOverride?.ToString()??"",125);
            var maxCv=Field(overrides,"CV tối đa riêng (%)",LotBatchRow.Edit(row.MaximumCvOverride),145);
            fields.Children.Add(overrides);
            fields.Children.Add(new TextBlock{Text="Căn cứ, nguồn và lý do riêng (nếu khác hồ sơ chung)",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,0,4)});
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
            if(dialog.TryFindResource("LotTabs") is Style tabStyle)tabs.Style=tabStyle;
            tabs.Items.Add(new TabItem{Header="Điểm đo thực tế",Content=pointsPanel});
            tabs.Items.Add(new TabItem{Header="Bổ sung riêng (nếu cần)",Content=new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
            // Commit the active cell before switching away from the point-entry grid.
            tabs.SelectionChanged+=(_,e)=>{if(e.Source==tabs&&tabs.SelectedIndex==1&&!Commit(grid))tabs.SelectedIndex=0;};
            tabs.SelectedIndex=showAdditional?1:0;
            body.Children.Add(tabs);
            return dialog.ShowDialog()==true;
        }
    }
}
