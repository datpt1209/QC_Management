using Microsoft.Win32;
using QC_Management.Models;
using QC_Management.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QC_Management.Views
{
    public partial class DxHControlImportWindow : Window
    {
        private readonly ObservableCollection<LotRow> _lots=new();
        private readonly ObservableCollection<ParameterRow> _rows=new();
        private readonly List<LevelQc> _levels;
        private readonly int? _initialType;
        private DxHControlPayload? _payload;
        private bool _ready;
        public int[] ImportedLotIds {get;private set;}=Array.Empty<int>();
        public int? ImportedTypeId {get;private set;}

        public DxHControlImportWindow(int? deviceId=null,int? typeId=null)
        {
            _initialType=typeId;InitializeComponent();
            var area=SystemParameters.WorkArea;Width=Math.Min(1360,area.Width);Height=Math.Min(850,area.Height);
            MinWidth=Math.Min(850,area.Width);MinHeight=Math.Min(620,area.Height);
            _levels=DxHControlImportService.Levels();
            LotRows.ItemsSource=_lots;MappingGrid.ItemsSource=_rows;
            var devices=DxHControlImportService.Devices();DevicePicker.ItemsSource=devices;
            _ready=true;
            DevicePicker.SelectedItem=devices.FirstOrDefault(d=>d.Id==deviceId)??(devices.Count==1?devices[0]:null);
            if(devices.Count==0)ParseStatus.Text="Chưa tìm thấy thiết bị có tên DxH. Khai báo thiết bị và gán xét nghiệm trước.";
            Recount(null,new RoutedEventArgs());
        }

        public sealed class LotRow : BaseViewModel
        {
            public DxHControlLot Source {get;}
            public IReadOnlyList<LevelQc> Choices {get;}
            public LevelQc? SuggestedLevel {get;}
            public bool DefaultApplied {get;set;}
            private LevelQc? _selectedLevel;
            private DateTime? _productionDate;
            public LevelQc? SelectedLevel {get=>_selectedLevel;set=>SetProperty(ref _selectedLevel,value);}
            public DateTime? ProductionDate {get=>_productionDate;set=>SetProperty(ref _productionDate,value);}
            public string Label=>$"Level {Source.Level} · LOT {Source.Lot}";
            public string ExpirationDisplay=>$"HSD: {Source.Expiration:dd/MM/yyyy}"+(Source.Expiration<DateTime.Today?" · Hết hạn":"");
            public LotRow(DxHControlLot source,IReadOnlyList<LevelQc> choices)
            {
                Source=source;Choices=choices;
                var id=DxHControlParser.DefaultLevelId(source.Level,choices.Select(l=>(l.Id,l.Name)));
                SuggestedLevel=choices.FirstOrDefault(l=>l.Id==id);
                _selectedLevel=SuggestedLevel;
            }
        }

        // Apply the suggestion after the template and its ItemsSource binding
        // are loaded; keep the editable ComboBox and all subsequent user changes.
        private void LotLevelLoaded(object sender,RoutedEventArgs e)
        {
            if(sender is ComboBox combo&&combo.DataContext is LotRow row&&!row.DefaultApplied)
            {
                row.DefaultApplied=true;
                if(combo.SelectedItem==null&&row.SuggestedLevel!=null)
                {
                    row.SelectedLevel=row.SuggestedLevel;
                    combo.SetCurrentValue(ComboBox.SelectedItemProperty,row.SuggestedLevel);
                }
            }
        }

        public sealed class ParameterRow : BaseViewModel
        {
            public DxHControlParameter Source {get;}
            public IReadOnlyList<DxHTestChoice> Tests {get;}
            private DxHTestChoice? _selectedTest;
            private bool _confirmUnprinted,_include;
            private readonly string[] _numbers=new string[6];
            public bool Verified=>Source.Verified;
            public string Code=>Source.Code+(Source.ResearchOnly?" (RUO)":Source.Values.Any(v=>v.UpperOnly)?" *":"");
            public bool AutoInclude=>CanInclude&&!Source.ResearchOnly;
            public string Unit=>string.IsNullOrEmpty(Source.Unit)?"—":Source.Unit;
            public DxHTestChoice? SelectedTest
            {
                get=>_selectedTest;
                set
                {
                    if(!SetProperty(ref _selectedTest,value))return;
                    _confirmUnprinted=false;OnPropertyChanged(nameof(ConfirmUnprinted));
                    ResetNumbers();Refresh();Include=AutoInclude;
                }
            }
            public bool ConfirmUnprinted
            {
                get=>_confirmUnprinted;
                set{if(SetProperty(ref _confirmUnprinted,value)){ResetNumbers();Refresh();Include=AutoInclude;}}
            }
            public Visibility UnprintedVisibility=>Source.Verified&&Source.Unit.Length==0&&SelectedTest!=null?Visibility.Visible:Visibility.Collapsed;
            public decimal? Factor=>SelectedTest==null?null:DxHControlParser.UnitFactor(Source.Unit,SelectedTest.Unit,ConfirmUnprinted);
            public bool CanInclude=>Source.Verified&&SelectedTest!=null&&Factor.HasValue;
            public bool Include{get=>_include;set=>SetProperty(ref _include,value&&CanInclude);}
            public string UnitStatus=>!Source.Verified?"Chưa xác minh":
                SelectedTest==null?"Chưa map":
                Factor is decimal factor?$"{SelectedTest.Unit}"+(factor!=1m?$" ×{Fmt(factor)}":""):
                "ĐVT chưa khớp";
            private static string Fmt(decimal n)=>n.ToString("0.############################",CultureInfo.CurrentCulture);
            public string M1{get=>_numbers[0];set=>SetNumber(0,value,nameof(M1));}
            public string S1{get=>_numbers[1];set=>SetNumber(1,value,nameof(S1));}
            public string M2{get=>_numbers[2];set=>SetNumber(2,value,nameof(M2));}
            public string S2{get=>_numbers[3];set=>SetNumber(3,value,nameof(S2));}
            public string M3{get=>_numbers[4];set=>SetNumber(4,value,nameof(M3));}
            public string S3{get=>_numbers[5];set=>SetNumber(5,value,nameof(S3));}
            public string SourceHint=>Source.ResearchOnly?
                "RUO: chỉ dùng nghiên cứu, không dùng chẩn đoán.":
                Source.Values.Any(v=>v.UpperOnly)?"Level có giới hạn một phía chỉ được nhập nếu xác nhận.":"";
            private void SetNumber(int index,string value,string property)
            {
                if(_numbers[index]==value)return;
                _numbers[index]=value;OnPropertyChanged(property);OnPropertyChanged(nameof(EditedValues));
            }
            public bool ReadValue(int level,out DxHImportValue value)=>DxHControlParser.TryReadImportValue(
                level,_numbers[(level-1)*2],_numbers[(level-1)*2+1],out value);
            public bool EditedValues=>Source.Values.Any(v=>ReadValue(v.Lot.Level,out var entered)&&
                (entered.Mean!=v.Mean*(Factor??1m)||entered.Sd!=v.Sd*(Factor??1m)));
            private void ResetNumbers()
            {
                foreach(var v in Source.Values)
                {
                    var index=(v.Lot.Level-1)*2;var factor=Factor??1m;
                    _numbers[index]=Fmt(v.Mean*factor);_numbers[index+1]=Fmt(v.Sd*factor);
                }
                foreach(var p in new[]{nameof(M1),nameof(S1),nameof(M2),nameof(S2),nameof(M3),nameof(S3),nameof(EditedValues)})
                    OnPropertyChanged(p);
            }
            public ParameterRow(DxHControlParameter source,IReadOnlyList<DxHTestChoice> tests)
            {
                Source=source;Tests=tests;_selectedTest=DxHControlParser.Suggest(source,tests);
                ResetNumbers();_include=AutoInclude;
            }
            private void Refresh()
            {
                foreach(var name in new[]{nameof(Factor),nameof(CanInclude),nameof(UnitStatus),nameof(UnprintedVisibility),nameof(AutoInclude)})
                    OnPropertyChanged(name);
            }
        }

        private void RawChanged(object sender,TextChangedEventArgs e)
        {
            if(!_ready)return;
            _payload=null;_lots.Clear();ClearRows();ParseStatus.Text="Bấm Đọc barcode để tải lại dữ liệu.";Recount(null,new RoutedEventArgs());
        }
        private void ClearRows()
        {
            foreach(var row in _rows)row.PropertyChanged-=RowChanged;
            _rows.Clear();
        }
        private void DeviceChanged(object sender,SelectionChangedEventArgs e)
        {
            if(!_ready)return;
            Safe(()=>{
                TypePicker.SelectedItem=null;
                if(DevicePicker.SelectedItem is Device device)
                {
                    var types=DxHControlImportService.Types(device.Id);TypePicker.ItemsSource=types;
                    TypePicker.SelectedItem=types.FirstOrDefault(t=>t.Id==_initialType)??(types.Count==1?types[0]:null);
                    // Selecting a different device intentionally regenerates all test matches.
                    BuildMappings();
                }
                else {TypePicker.ItemsSource=null;BuildMappings();}
            });
        }
        private void TypeChanged(object sender,SelectionChangedEventArgs e)
        {
            if(!_ready)return;
            Safe(()=>{
                if(TypePicker.SelectedItem is ControlType type&&_payload!=null)
                {
                    var dates=DxHControlImportService.ExistingProductionDates(type.Id,_payload.Lots.Select(l=>l.Lot));
                    foreach(var row in _lots)
                        if(dates.TryGetValue(row.Source.Lot,out var date))row.ProductionDate=date;
                }
                Recount(null,new RoutedEventArgs());
            });
        }
        private void OpenFile(object sender,RoutedEventArgs e)=>Safe(()=>{
            var file=new OpenFileDialog{Title="Chọn file barcode QC DxH",Filter="File TXT (*.txt)|*.txt|Tất cả file (*.*)|*.*"};
            if(file.ShowDialog(this)!=true)return;
            if(new FileInfo(file.FileName).Length>20000)throw new InvalidOperationException("File quá lớn. Chỉ nhập một barcode QC.");
            RawText.Text=File.ReadAllText(file.FileName);
            ParseInput(sender,e);
        });
        private void ParseInput(object sender,RoutedEventArgs e)=>Safe(()=>{
            _payload=null;_lots.Clear();ClearRows();
            _payload=DxHControlParser.Parse(RawText.Text);
            foreach(var source in _payload.Lots)_lots.Add(new LotRow(source,_levels));
            if(TypePicker.SelectedItem is ControlType type)
            {
                var dates=DxHControlImportService.ExistingProductionDates(type.Id,_payload.Lots.Select(l=>l.Lot));
                foreach(var row in _lots)
                    if(dates.TryGetValue(row.Source.Lot,out var date))row.ProductionDate=date;
            }
            BuildMappings();
            ParseStatus.Text=$"Đã đọc {_payload.Format}/{_payload.Version} · 3 LOT · {_payload.Parameters.Count(p=>p.Verified)} thông số (PCT, PDW: RUO)."+
                (_lots.Any(l=>l.SuggestedLevel==null)?" Có Level chưa khớp duy nhất, anh chọn thủ công.":"");
            Recount(null,new RoutedEventArgs());
        });
        private void BuildMappings()
        {
            ClearRows();
            if(_payload!=null)
            {
                IReadOnlyList<DxHTestChoice> tests=DevicePicker.SelectedItem is Device device?
                    DxHControlImportService.Tests(device.Id):Array.Empty<DxHTestChoice>();
                foreach(var parameter in _payload.Parameters)
                {
                    var row=new ParameterRow(parameter,tests);
                    row.PropertyChanged+=RowChanged;_rows.Add(row);
                }
            }
            Recount(null,new RoutedEventArgs());
        }
        private void CopyDate(object sender,RoutedEventArgs e)=>Safe(()=>{
            if(_lots.Count!=3||!_lots[0].ProductionDate.HasValue)throw new InvalidOperationException("Nhập ngày SX Level 1 trước.");
            foreach(var row in _lots)row.ProductionDate=_lots[0].ProductionDate;
        });
        private void RowChanged(object? sender,System.ComponentModel.PropertyChangedEventArgs e)
        {
            if(e.PropertyName==nameof(ParameterRow.Include)||e.PropertyName==nameof(ParameterRow.CanInclude)||e.PropertyName==nameof(ParameterRow.EditedValues))
                Recount(null,new RoutedEventArgs());
        }
        private void Recount(object? sender,RoutedEventArgs e)
        {
            if(!_ready)return;
            var selected=_rows.Where(r=>r.Include&&r.CanInclude).ToList();
            int values=selected.Sum(r=>r.Source.Values.Count(v=>!v.UpperOnly||AllowUpperOnly.IsChecked==true));
            int invalid=selected.Sum(r=>r.Source.Values.Count(v=>(!v.UpperOnly||AllowUpperOnly.IsChecked==true)&&!r.ReadValue(v.Lot.Level,out _)));
            CountLabel.Text=$"{selected.Count} thông số · {values} range · {_rows.Count(r=>r.Verified&&!r.CanInclude)} chưa map/khác ĐVT"+
                (invalid>0?$" · {invalid} Mean/SD không hợp lệ":"")+
                (selected.Any(r=>r.EditedValues)?" · Có chỉnh sửa Mean/SD":"")+
                (selected.Any(r=>r.Source.Values.Any(v=>v.UpperOnly))&&AllowUpperOnly.IsChecked!=true?" · Bỏ qua giới hạn một phía (*)":"");
            SaveButton.IsEnabled=_payload!=null&&DevicePicker.SelectedItem!=null&&TypePicker.SelectedItem!=null&&values>0;
        }
        private void SelectValid(object sender,RoutedEventArgs e)
        {
            foreach(var row in _rows)if(!row.Source.ResearchOnly)row.Include=row.CanInclude;
        }
        private void SaveImport(object sender,RoutedEventArgs e)=>Safe(()=>{
            if(_payload==null||DevicePicker.SelectedItem is not Device device||TypePicker.SelectedItem is not ControlType type)
                throw new InvalidOperationException("Chọn thiết bị, loại QC và đọc barcode.");
            if(_lots.Count!=3||_lots.Any(l=>l.SelectedLevel==null||!l.ProductionDate.HasValue))
                throw new InvalidOperationException("Chọn Level và ngày sản xuất cho cả 3 LOT.");
            var levels=_lots.Select(l=>new DxHLotSelection(l.Source.Level,l.SelectedLevel!.Id,l.ProductionDate!.Value)).ToList();
            bool upper=AllowUpperOnly.IsChecked==true;
            var selectedRows=_rows.Where(r=>r.Include&&r.CanInclude).ToList();
            var selected=new List<DxHParameterSelection>();
            int edited=0;
            foreach(var row in selectedRows)
            {
                var values=new List<DxHImportValue>();
                foreach(var v in row.Source.Values.Where(v=>!v.UpperOnly||upper))
                {
                    if(!row.ReadValue(v.Lot.Level,out var entered))
                        throw new InvalidOperationException($"{row.Code} / Level {v.Lot.Level}: nhập Mean không âm và SD lớn hơn 0.");
                    values.Add(entered);
                    if(entered.Mean!=v.Mean*row.Factor!.Value||entered.Sd!=v.Sd*row.Factor.Value)edited++;
                }
                selected.Add(new(row.Source.Position,row.SelectedTest!,row.ConfirmUnprinted,values));
            }
            if(selected.Count==0)throw new InvalidOperationException("Chọn ít nhất một thông số hợp lệ.");
            if(selected.Select(s=>s.Test.Id).Distinct().Count()!=selected.Count)
                throw new InvalidOperationException("Không map hai thông số vào cùng xét nghiệm.");
            bool expired=_payload.Lots.Any(l=>l.Expiration<DateTime.Today);
            bool research=selectedRows.Any(r=>r.Source.ResearchOnly);
            string warning=expired?"\nCó LOT đã hết hạn: chỉ lưu hồ sơ, không kích hoạt.":"";
            if(upper)warning+="\nĐã chọn nhập cả giới hạn một phía theo quy ước của khoa; kiểm tra kỹ NRBC.";
            if(research)warning+="\nPCT/PDW: nhà sản xuất ghi RUO, chỉ dùng nghiên cứu, không dùng chẩn đoán. Xác nhận đúng mục đích.";
            if(edited>0)warning+=$"\nCó {edited} bộ Mean/SD đã chỉnh sửa. Lưu giá trị đã kiểm tra như thông tin NSX, giữ giá trị barcode gốc trong nhật ký.";
            if(MessageBox.Show(this,$"Nhập {selected.Count} thông số của 3 LOT vào {device.Name} / {type.Name}?\nXác nhận đã kiểm tra đúng tờ hãng, hóa chất, Level, tên xét nghiệm và đơn vị.\nSD mặc định = ±/2; không ghi đè range có sẵn, không tự kích hoạt.{warning}",
                "Xác nhận nhập LOT QC",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            SaveButton.IsEnabled=false;
            var result=DxHControlImportService.Save(RawText.Text,device.Id,type.Id,levels,selected,upper,expired,research);
            ImportedLotIds=result.LotIds;ImportedTypeId=type.Id;
            MessageBox.Show(this,$"Đã nhập {result.CreatedLots} LOT mới, {result.CreatedRanges} range mới; {result.ExistingRanges} range đã tồn tại được giữ nguyên.\nBỏ qua {result.SkippedUpperLimits} giới hạn một phía chưa xác nhận. Không tự kích hoạt LOT.",
                "Hoàn tất",MessageBoxButton.OK,MessageBoxImage.Information);
            DialogResult=true;
        });
        private void Safe(Action action)
        {
            try{action();}
            catch(Exception ex){ParseStatus.Text=LotVerificationBatchService.Error(ex);MessageBox.Show(this,ParseStatus.Text,"Nhập LOT QC DxH",MessageBoxButton.OK,MessageBoxImage.Warning);Recount(null,new RoutedEventArgs());}
        }
        private void CloseImport(object sender,RoutedEventArgs e)=>Close();
    }
}
