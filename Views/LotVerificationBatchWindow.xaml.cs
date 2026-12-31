using QC_Management.Models;
using QC_Management.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QC_Management.Views
{
    public partial class LotVerificationBatchWindow : Window
    {
        private readonly int? _initialDevice, _initialRange;
        private readonly ObservableCollection<LotBatchRow> _rows=new();
        private List<LotVerificationBatch> _records=new();
        private LotVerificationBatch? _record;
        private Device? _device;
        private LotBatchRow? _selected;
        private bool _ready,_loading,_manager,_syncSelection;
        private string _manufacturerReference=LotBatchPresentation.DefaultManufacturerReference;
        public HashSet<int> AppliedRangeIds {get;}=new();
        public IReadOnlyList<string> AvailableApproaches => LotVerificationBatchService.Approaches;

        public LotVerificationBatchWindow(int? initialDevice=null,int? initialRange=null)
        {
            _initialDevice=initialDevice;_initialRange=initialRange;
            InitializeComponent();
            ReferenceColumns(ShowReferences,new RoutedEventArgs());
            var area=SystemParameters.WorkArea;
            MinWidth=Math.Min(950,area.Width); MinHeight=Math.Min(580,area.Height);
            Width=Math.Min(1440,area.Width); Height=Math.Min(830,area.Height);
            MaxWidth=area.Width;MaxHeight=area.Height;
            StatsGrid.ItemsSource=LimitsGrid.ItemsSource=_rows;
            CommonApproach.ItemsSource=AvailableApproaches;
            CommonApproach.SelectedIndex=0;
            FromDate.SelectedDate=DateTime.Today.AddDays(-29);ToDate.SelectedDate=DateTime.Today;
            Loaded+=(_,_)=>Run(Initialize);
            SetButtons();
        }

        private void Initialize()
        {
            _manager=LotVerificationService.IsManager();
            var devices=LotVerificationBatchService.Devices();
            _loading=true;
            DevicePicker.ItemsSource=devices;
            DevicePicker.SelectedItem=devices.FirstOrDefault(d=>d.Id==_initialDevice)??devices.FirstOrDefault();
            _loading=false;
            if(DevicePicker.SelectedItem is Device d)LoadDevice(d);
        }

        private bool Editable=>_ready && (_record==null || (!_record.Historical &&
            _record.AuthorId==UserManager.Instance.CurrentUser?.Id &&
            _record.State is LotVerificationStage.Draft or LotVerificationStage.Returned));

        private void LoadDevice(Device d)
        {
            _ready=false;_device=d;_record=null;ClearRows();
            _records=LotVerificationBatchService.List(d.Id);
            _=LotVerificationBatchService.Methods(d.Id); // Verify both migration tables before opening the module.
            _ready=true;ShowRecords();
            if(_records.FirstOrDefault() is LotVerificationBatch first)
            { SelectRecord(first.Id);ShowRecord(first); }
            else
            {
                StartNew(false);
                if(_initialDevice==d.Id && _initialRange.HasValue)
                {
                    var criteria=PickerCriteria();
                    var candidate=LotVerificationBatchService.AvailableRanges(d.Id,criteria.Start,criteria.End,criteria.Count,criteria.Days)
                        .FirstOrDefault(c=>c.Scope.DetailId==_initialRange.Value);
                    if(candidate!=null)AddScopes(new[]{candidate.Scope});
                }
            }
            SetButtons();
        }

        private void DeviceChanged(object sender,SelectionChangedEventArgs e)
        {
            if(_loading||DevicePicker.SelectedItem is not Device d)return;
            if(_device!=null&&d.Id==_device.Id)return;
            if(Editable&&_rows.Count>0&&!ConfirmDiscard())
            {
                _loading=true;DevicePicker.SelectedItem=_device;_loading=false;return;
            }
            Run(()=>LoadDevice(d));
        }

        private bool ConfirmDiscard()=>MessageBox.Show(this,"Rời hồ sơ hiện tại? Thay đổi chưa lưu sẽ mất.","Xác nhận",
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;

        private void ShowRecords(int? id=null)
        {
            _loading=true;
            try
            {
                var rows=_records.Where(r=>History.IsChecked==true||!r.Historical).ToList();
                Records.ItemsSource=rows;Records.SelectedItem=id.HasValue?rows.FirstOrDefault(r=>r.Id==id):null;
            }
            finally {_loading=false;}
        }
        private void SelectRecord(int id)=>ShowRecords(id);
        private void FilterHistory(object sender,RoutedEventArgs e){if(_ready)ShowRecords(_record?.Id);}
        private void RecordChanged(object sender,SelectionChangedEventArgs e)
        {
            if(_loading||!_ready||Records.SelectedItem is not LotVerificationBatch r||_record?.Id==r.Id)return;
            if(Editable&&_rows.Count>0&&!ConfirmDiscard()){ShowRecords(_record?.Id);return;}
            Run(()=>ShowRecord(r));
        }
        private void Reload(object sender,RoutedEventArgs e)
        {
            if(_device==null)return;
            if(Editable&&_rows.Count>0&&!ConfirmDiscard())return;
            Run(()=>LoadDevice(_device));
        }

        private void OpenReviewQueue(object sender,RoutedEventArgs e)=>Run(()=>{
            if(!_ready||!_manager)return;
            var devices=LotVerificationBatchService.Devices();
            var picked=LotBatchDialogs.PickReviewQueue(this,LotVerificationBatchService.ReviewQueue(),
                devices.ToDictionary(d=>d.Id,d=>d.ChartLabel));
            if(picked==null)return;
            if(Editable&&_rows.Count>0&&!ConfirmDiscard())return;
            var device=devices.FirstOrDefault(d=>d.Id==picked.DeviceId)
                ??throw new InvalidOperationException("Thiết bị không còn tồn tại.");
            _loading=true;
            try{DevicePicker.ItemsSource=devices;DevicePicker.SelectedItem=device;}
            finally{_loading=false;}
            LoadDevice(device);
            var latest=_records.FirstOrDefault(r=>r.FileId==picked.FileId&&!r.Historical)
                ??throw new InvalidOperationException("Hồ sơ không còn tồn tại.");
            SelectRecord(latest.Id);ShowRecord(latest);Tabs.SelectedIndex=2;
            Status.Text=_record?.Historical==true?"Hồ sơ đã có phiên bản mới. Bấm Làm mới để xem.":
                _record?.State==LotVerificationStage.Pending?"Kiểm tra hồ sơ và duyệt hoặc yêu cầu bổ sung. Range chưa thay đổi.":
                _record?.State==LotVerificationStage.Approved?"Hồ sơ đã duyệt. Chọn Áp dụng range đã duyệt để cập nhật.":"Trạng thái hồ sơ đã thay đổi; đang hiển thị bản mới nhất.";
        });

        private void ClearRows()
        {
            foreach(var r in _rows)r.PropertyChanged-=RowPropertyChanged;
            _rows.Clear();_selected=null;UpdateCount();
        }
        private void AddRow(LotBatchRow row)
        { row.PropertyChanged+=RowPropertyChanged;_rows.Add(row);UpdateCount(); }
        private void RowPropertyChanged(object? sender,System.ComponentModel.PropertyChangedEventArgs e)
        {
            if(e.PropertyName==nameof(LotBatchRow.Accept))UpdateCount();
            if(e.PropertyName==nameof(LotBatchRow.Approach))RefreshHistoricalColumns();
        }
        private void UpdateCount()
        {
            int accepted=_rows.Count(r=>r.Accept);
            if(RowCount!=null)RowCount.Text=$"{_rows.Count} dòng · {accepted} chọn cập nhật";
            if(ReviewCount!=null)ReviewCount.Text=$"{_rows.Count} dòng  ·  {accepted} cập nhật  ·  {_rows.Count-accepted} giữ range cũ";
            RefreshHistoricalColumns();
        }
        private void RefreshHistoricalColumns()
        {
            if(CvHistoryColumn==null||SdHistoryColumn==null)return;
            CvHistoryColumn.Visibility=_rows.Any(r=>r.Approach=="CV dài hạn")?Visibility.Visible:Visibility.Collapsed;
            SdHistoryColumn.Visibility=_rows.Any(r=>r.Approach=="SD lịch sử")?Visibility.Visible:Visibility.Collapsed;
        }
        private void StepChanged(object sender,SelectionChangedEventArgs e)
        {
            if(IsLoaded&&e.Source==Tabs)SetButtons();
        }
        private void PreviousStep(object sender,RoutedEventArgs e)=>Run(()=>{
            Commit(); if(Tabs.SelectedIndex>0)Tabs.SelectedIndex--;
        });
        private void NextStep(object sender,RoutedEventArgs e)=>Run(()=>{
            Commit(); if(Tabs.SelectedIndex<Tabs.Items.Count-1)Tabs.SelectedIndex++;
        });
        private void StartNew(bool confirm)
        {
            if(confirm&&Editable&&_rows.Count>0&&!ConfirmDiscard())return;
            ClearRows();_record=null;ShowRecords();
            BatchDate.SelectedDate=DateTime.Today;BatchName.Text=$"Hiệu chỉnh range {DateTime.Today:dd/MM/yyyy}";
            Sop.Text=MaxCv.Text=Conclusion.Text="";
            ReturnRequestPanel.Visibility=Visibility.Collapsed;ReturnRequestText.Text="";
            MinCount.Text=MinDays.Text="20";
            _manufacturerReference=LotBatchPresentation.DefaultManufacturerReference;
            CommonApproach.SelectedIndex=0;RecordLabel.Text="Hồ sơ mới";
            ShowReferences.IsChecked=true; ReferenceColumns(ShowReferences,new RoutedEventArgs()); Tabs.SelectedIndex=0;
            Status.Text="Bước 1: chọn LOT và lấy kết quả QC, sau đó chuyển sang Giới hạn kiểm soát.";
            SetButtons();
        }
        private void NewBatch(object sender,RoutedEventArgs e){if(_ready)Run(()=>StartNew(true));}
        private void ShowRecord(LotVerificationBatch record,bool refreshMethods=true)
        {
            record=LotVerificationBatchService.Read(record.Id);
            var s=record.Snapshot();_record=record;ClearRows();
            BatchName.Text=s.Title;BatchDate.SelectedDate=s.BatchDate;Sop.Text=s.Sop;
            MinCount.Text=s.MinimumCount?.ToString()??"";MinDays.Text=s.MinimumDays?.ToString()??"";
            MaxCv.Text=LotBatchRow.Edit(s.MaximumCv);
            _manufacturerReference=string.IsNullOrWhiteSpace(s.ManufacturerReference)?LotBatchPresentation.DefaultManufacturerReference:s.ManufacturerReference;
            Conclusion.Text=LotBatchPresentation.MergeNotes(s.Conclusion,s.CommonRationale,s.ManufacturerReference);
            CommonApproach.SelectedItem=s.CommonApproach;
            ReturnRequestPanel.Visibility=record.State==LotVerificationStage.Returned&&!string.IsNullOrWhiteSpace(record.Reason)?Visibility.Visible:Visibility.Collapsed;
            ReturnRequestText.Text=record.State==LotVerificationStage.Returned?record.Reason:"";
            foreach(var line in s.Lines)
            {
                var row=new LotBatchRow(line);
                var v=line.Verification;
                row.MinimumCountOverride=v.MinimumCount!=s.MinimumCount?v.MinimumCount:null;
                row.MinimumDaysOverride=v.MinimumDays!=s.MinimumDays?v.MinimumDays:null;
                row.MaximumCvOverride=v.MaximumCv!=s.MaximumCv?v.MaximumCv:null;
                // Keep inherited values as shared defaults when editing, not repeated row entries.
                if(string.Equals(row.Rationale,s.CommonRationale,StringComparison.Ordinal))row.Rationale="";
                if(string.Equals(row.ManufacturerReference,s.ManufacturerReference,StringComparison.Ordinal))row.ManufacturerReference="";
                AddRow(row);
            }
            // Only the editable latest draft may obtain a method from the current catalog.
            // Pending, approved, applied, and historical snapshots remain exactly as saved.
            if(refreshMethods&&Editable)RefreshDraftMethods();
            RecordLabel.Text=$"{record.Code} · {record.Status} · Người lập: {record.Author} · {record.Actor}: {record.Time}" +
                (record.Historical?" · Bản lịch sử":"")+(string.IsNullOrWhiteSpace(record.Reason)?"":$" · {record.Reason}");
            SetButtons();
        }

        private void RefreshDraftMethods()
        {
            if(!Editable||_device==null||_rows.Count==0)return;
            var methods=LotVerificationBatchService.Methods(_device.Id);
            var differences=_rows.Where(r=>!string.IsNullOrWhiteSpace(r.Method)&&
                methods.TryGetValue(r.Scope.TestId,out var current)&&!string.IsNullOrWhiteSpace(current)&&
                !string.Equals(current,r.Method,StringComparison.Ordinal)).ToList();
            // A blank method can safely be completed from settings; replacing a
            // method already recorded on a draft is a deliberate user decision.
            bool replace=differences.Count>0&&MessageBox.Show(this,$"Danh mục phương pháp xét nghiệm khác với {differences.Count} dòng đã ghi trong hồ sơ nháp. Cập nhật theo danh mục hiện tại? Các dòng thay đổi sẽ bỏ tick Cập nhật để kiểm tra lại.",
                "Cập nhật phương pháp xét nghiệm",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
            foreach(var row in _rows)
            {
                methods.TryGetValue(row.Scope.TestId,out var method);
                row.Method=LotBatchPolicy.ResolveAnalyticalMethod(row.Method,method,Editable,replace);
            }
        }

        private void SetButtons()
        {
            bool edit=Editable;bool pending=_ready&&_manager&&_record is {Historical:false,State:LotVerificationStage.Pending};
            bool approved=_ready&&_manager&&_record is {Historical:false,State:LotVerificationStage.Approved};
            BatchName.IsReadOnly=Sop.IsReadOnly=MinCount.IsReadOnly=MinDays.IsReadOnly=MaxCv.IsReadOnly=
                Conclusion.IsReadOnly=!edit;
            BatchDate.IsEnabled=CommonApproach.IsEnabled=FromDate.IsEnabled=ToDate.IsEnabled=edit;
            AddButton.IsEnabled=RemoveButton.IsEnabled=ImportButton.IsEnabled=CommonButton.IsEnabled=
                ProposeAllButton.IsEnabled=MarkButton.IsEnabled=SaveButton.IsEnabled=SubmitButton.IsEnabled=edit;
            LimitsGrid.IsReadOnly=!edit;DetailButton.IsEnabled=LimitDetailButton.IsEnabled=_ready;NewButton.IsEnabled=_ready;
            ApproveButton.IsEnabled=ReturnButton.IsEnabled=pending;ApplyButton.IsEnabled=approved;
            PrintButton.IsEnabled=_ready&&_record!=null;
            ReviewQueueButton.Visibility=_manager?Visibility.Visible:Visibility.Collapsed;
            ReviewQueueButton.IsEnabled=_ready&&_manager;
            // Show only the actions relevant to the active step and current workflow state.
            SaveButton.Visibility=edit?Visibility.Visible:Visibility.Collapsed;
            SubmitButton.Visibility=edit&&Tabs.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;
            ApproveButton.Visibility=ReturnButton.Visibility=pending?Visibility.Visible:Visibility.Collapsed;
            ApplyButton.Visibility=approved?Visibility.Visible:Visibility.Collapsed;
            PreviousButton.Visibility=Tabs.SelectedIndex>0?Visibility.Visible:Visibility.Collapsed;
            NextButton.Visibility=Tabs.SelectedIndex<2?Visibility.Visible:Visibility.Collapsed;
        }

        private void Commit()
        {
            if(!LimitsGrid.CommitEdit(DataGridEditingUnit.Cell,true)||!LimitsGrid.CommitEdit(DataGridEditingUnit.Row,true))
                throw new InvalidOperationException("Hoàn thành ô đang nhập.");
        }

        private void AddScopes(IEnumerable<LotVerificationScope> scopes)
        {
            var methods=LotVerificationBatchService.Methods(_device!.Id);var existing=_rows.Select(r=>r.Scope.DetailId).ToHashSet();
            foreach(var s in scopes)
                if(existing.Add(s.DetailId))
                {var row=new LotBatchRow(s,methods.TryGetValue(s.TestId,out var m)?m:"");row.Approach=(string?)CommonApproach.SelectedItem??"";AddRow(row);}
        }
        private (DateTime Start,DateTime End,int Count,int Days) PickerCriteria()
        {
            var n=LotBatchRow.Integer(MinCount.Text,"Số điểm tối thiểu");
            var days=LotBatchRow.Integer(MinDays.Text,"Số ngày tối thiểu");
            if(!n.HasValue||n.Value<2||!days.HasValue||days.Value<1)
                throw new InvalidOperationException("Nhập số điểm tối thiểu (từ 2) và số ngày tối thiểu (từ 1) ở phần 1.");
            if(!FromDate.SelectedDate.HasValue||!ToDate.SelectedDate.HasValue)
                throw new InvalidOperationException("Chọn khoảng ngày dữ liệu trước khi chọn LOT/xét nghiệm.");
            var start=FromDate.SelectedDate.Value.Date;
            var end=ToDate.SelectedDate.Value.Date;
            if(start>end||end>DateTime.Today)
                throw new InvalidOperationException("Khoảng ngày không hợp lệ hoặc ở tương lai.");
            return (start,end,n.Value,days.Value);
        }
        private void AddRanges(object sender,RoutedEventArgs e)=>Run(()=>{
            if(!Editable||_device==null)return;Commit();
            var criteria=PickerCriteria();
            var existing=_rows.Select(r=>r.Scope.DetailId).ToHashSet();
            var available=LotVerificationBatchService.AvailableRanges(_device.Id,criteria.Start,criteria.End,criteria.Count,criteria.Days,existing);
            if(available.Count==0)
                throw new InvalidOperationException($"Không có LOT đang sử dụng, còn hạn, đủ {criteria.Count} điểm / {criteria.Days} ngày trong khoảng ngày đã chọn để thêm. Kiểm tra khoảng dữ liệu và tiêu chí ở phần 1.");
            var pick=LotBatchDialogs.PickRanges(this,available,criteria.Start,criteria.End,criteria.Count,criteria.Days);
            if(pick!=null){AddScopes(pick);Status.Text=$"Đã thêm {pick.Count} range. Bấm Lấy kết quả IQC để tính thống kê dữ liệu đã chọn.";}
        });
        private void RemoveRow(object sender,RoutedEventArgs e)=>Run(()=>{
            if(!Editable||_selected==null)return;Commit();
            _selected.PropertyChanged-=RowPropertyChanged;_rows.Remove(_selected);_selected=null;UpdateCount();
        });
        private void RowChanged(object sender,SelectionChangedEventArgs e)
        {
            if(_syncSelection||sender is not DataGrid grid||grid.SelectedItem is not LotBatchRow row)return;
            _selected=row;_syncSelection=true;
            try { if(sender==StatsGrid)LimitsGrid.SelectedItem=row;else StatsGrid.SelectedItem=row; }
            finally {_syncSelection=false;}
        }
        // The embedded dropdown/checkbox handles mouse input itself; select its exact row before detail actions.
        private void SelectLimitRow(object sender,MouseButtonEventArgs e)
        {
            if(sender is FrameworkElement element && element.DataContext is LotBatchRow row)
                LimitsGrid.SelectedItem=row;
        }
        private void RowDoubleClick(object sender,MouseButtonEventArgs e)
        { if(sender==StatsGrid&&_selected!=null)OpenDetail(sender,e); }
        private void OpenDetail(object sender,RoutedEventArgs e)=>Run(()=>{
            if(_selected==null)throw new InvalidOperationException("Chọn dòng xét nghiệm cần xem chi tiết.");
            Commit();LotBatchDialogs.Detail(this,_selected,Editable,sender==LimitDetailButton);
        });
        private void ImportAll(object sender,RoutedEventArgs e)=>Run(()=>{
            if(!Editable||!FromDate.SelectedDate.HasValue||!ToDate.SelectedDate.HasValue||_rows.Count==0)
                throw new InvalidOperationException("Chọn range và khoảng ngày.");
            Commit();
            var data=LotVerificationBatchService.Import(_rows.Select(r=>r.Scope),FromDate.SelectedDate.Value,ToDate.SelectedDate.Value);
            int total=0,none=0;
            foreach(var row in _rows)
            {
                var existing=row.Points.Where(p=>p.ResultId.HasValue).Select(p=>p.ResultId).ToHashSet();
                var newPoints=data[row.Scope.DetailId].Where(p=>!existing.Contains(p.ResultId)).ToList();
                if(data[row.Scope.DetailId].Count==0)none++;
                if(newPoints.Count>0)row.Points=row.Points.Concat(newPoints).ToList();total+=newPoints.Count;
            }
            Status.Text=$"Đã lấy {total} kết quả mới; {none} range không có IQC trong khoảng ngày. Không gộp sai LOT/level hoặc trùng ID.";
        });
        private void ReferenceColumns(object sender,RoutedEventArgs e)
        {
            if(ManufacturerColumn==null||CurrentColumn==null)return;
            ManufacturerColumn.Visibility=CurrentColumn.Visibility=(sender as CheckBox)?.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        }
        private void UseCommon(object sender,RoutedEventArgs e)=>Run(()=>{
            if(!Editable||CommonApproach.SelectedItem is not string approach)return;Commit();
            int changed=_rows.Count(r=>r.Approach!=approach);
            if(changed>0 && MessageBox.Show(this,$"Dùng \"{approach}\" cho tất cả {_rows.Count} dòng? {changed} dòng đổi cách tính sẽ cần tính lại Mean/SD.",
                "Chọn cách tính",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            foreach(var row in _rows)row.Approach=approach;
            RefreshHistoricalColumns();
            Status.Text=$"Đã chọn {approach} cho tất cả dòng. Có thể đổi riêng từng dòng, sau đó tính Mean/SD.";
        });
        private void ProposeAll(object sender,RoutedEventArgs e)=>Run(()=>{
            if(!Editable)return;Commit();
            int? n=LotBatchRow.Integer(MinCount.Text,"n tối thiểu"),days=LotBatchRow.Integer(MinDays.Text,"số ngày");
            double? cv=LotBatchRow.Number(MaxCv.Text,"CV tối đa");
            int success=0,selected=0;List<string> skipped=new();
            foreach(var row in _rows)
            {
                try
                {
                    row.Propose();success++;
                    // Auto-select newly calculated rows only; never approve or apply automatically.
                    row.Accept=row.NumericCandidate(n,days,cv);
                    if(row.Accept){row.NotApplied="";selected++;}
                }
                catch(Exception ex){skipped.Add($"{row.Test}/{row.Level}: {ex.Message}");}
            }
            Status.Text=$"Đã tính {success}/{_rows.Count} range; tự chọn {selected} dòng đủ tiêu chí. Kiểm tra lại trước khi gửi duyệt. {skipped.Count} dòng cần bổ sung hoặc nhập tay." +
                (skipped.Count>0?$" Ví dụ: {skipped[0]}":"");
        });
        private void MarkCandidates(object sender,RoutedEventArgs e)=>Run(()=>{
            if(!Editable)return;Commit();
            int? n=LotBatchRow.Integer(MinCount.Text,"n tối thiểu"),days=LotBatchRow.Integer(MinDays.Text,"số ngày");
            double? cv=LotBatchRow.Number(MaxCv.Text,"CV tối đa");
            if(!n.HasValue||!days.HasValue)throw new InvalidOperationException("Nhập n và số ngày tối thiểu theo SOP trước.");
            foreach(var row in _rows)
            {
                row.Accept=row.NumericCandidate(n,days,cv);
                if(row.Accept)row.NotApplied="";
                else if(string.IsNullOrWhiteSpace(row.NotApplied))row.NotApplied="Chưa đủ tiêu chí số học hoặc thiếu thông tin; không đề nghị áp dụng.";
            }
            Status.Text=$"Đã chọn {_rows.Count(r=>r.Accept)} dòng đủ tiêu chí số học. Kiểm tra lại, bỏ chọn nếu cần và ghi lý do giữ range cũ.";
        });

        private LotBatchSnapshot Snapshot()
        {
            Commit();
            if(_device==null||!BatchDate.SelectedDate.HasValue)throw new InvalidOperationException("Chọn thiết bị và ngày.");
            var n=LotBatchRow.Integer(MinCount.Text,"n tối thiểu");
            var days=LotBatchRow.Integer(MinDays.Text,"số ngày tối thiểu");
            var cv=LotBatchRow.Number(MaxCv.Text,"CV tối đa");
            var sop=Sop.Text.Trim();var conclusion=Conclusion.Text.Trim();
            // A single shared note satisfies the existing conclusion/rationale fields; keep source
            // information from the stored QC scope and preserve all row-specific overrides.
            var rationale=conclusion;var nsx=_manufacturerReference;
            LotBatchLine Build(LotBatchRow r)
            {try{return r.Snapshot(sop,n,days,cv,rationale,nsx,conclusion);}
                catch(Exception ex){throw new InvalidOperationException($"{r.Test}/{r.Level}/{r.Lot}: {ex.Message}",ex);}}
            return new LotBatchSnapshot(_device.Id,_device.Name,BatchName.Text.Trim(),BatchDate.SelectedDate.Value.Date,
                sop,n,days,cv,(string?)CommonApproach.SelectedItem??"",rationale,nsx,conclusion,_rows.Select(Build).ToList());
        }

        private void SaveDraft(object sender,RoutedEventArgs e)=>Save(LotVerificationStage.Draft);
        private void Submit(object sender,RoutedEventArgs e)=>Run(()=>{
            if(!Editable)throw new InvalidOperationException("Hồ sơ không còn ở trạng thái có thể gửi duyệt. Làm mới và xem trạng thái.");
            Commit();

            int? ReadInteger(string value)=>int.TryParse(value.Trim(),System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,out int n)?n:null;
            var n=ReadInteger(MinCount.Text);var days=ReadInteger(MinDays.Text);
            var issues=LotBatchPolicy.SubmissionHeaderIssues(Sop.Text,n,days,Conclusion.Text);
            if(issues.Length>0)
            {
                Control first=string.IsNullOrWhiteSpace(Sop.Text)?Sop:
                    !n.HasValue||n.Value<2?MinCount:
                    !days.HasValue||days.Value<1?MinDays:Conclusion;
                Tabs.SelectedIndex=ReferenceEquals(first,Conclusion)?2:0;
                SubmissionBlocked("Bổ sung các thông tin sau trước khi gửi duyệt:\n• "+string.Join("\n• ",issues),first);
                return;
            }
            if(_rows.Count==0)
            {
                Tabs.SelectedIndex=0;SubmissionBlocked("Chọn LOT / xét nghiệm và lấy dữ liệu IQC trước.",AddButton);return;
            }
            if(!_rows.Any(r=>r.Accept))
            {
                Tabs.SelectedIndex=1;SubmissionBlocked("Chưa có dòng nào được tick Cập nhật. Kiểm tra Mean/SD và tiêu chí, sau đó chọn ít nhất một dòng đề nghị áp dụng.",LimitsGrid);return;
            }
            var missingReason=_rows.Where(r=>!r.Accept&&string.IsNullOrWhiteSpace(r.NotApplied)).ToList();
            if(missingReason.Count>0)
            {
                Tabs.SelectedIndex=1;LimitsGrid.SelectedItem=missingReason[0];LimitsGrid.ScrollIntoView(missingReason[0]);
                SubmissionBlocked($"Có {missingReason.Count} dòng không cập nhật chưa ghi lý do giữ range cũ. Bổ sung ở cột Lý do giữ range cũ.\nDòng đầu tiên: {missingReason[0].Test} / {missingReason[0].Lot} / {missingReason[0].Level}.",LimitsGrid);
                return;
            }
            Save(LotVerificationStage.Pending);
        },"Không thể gửi duyệt");

        private void SubmissionBlocked(string message,Control focus)
        {
            Status.Text="Chưa gửi duyệt: "+message;
            MessageBox.Show(this,message,"Chưa gửi duyệt",MessageBoxButton.OK,MessageBoxImage.Warning);
            focus.Focus();
        }
        private void Approve(object sender,RoutedEventArgs e)
        {
            if(MessageBox.Show(this,$"Duyệt một hồ sơ gồm {_rows.Count} range, {_rows.Count(r=>r.Accept)} dòng đề nghị áp dụng? Chưa thay đổi range.",
                "Duyệt hồ sơ",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)Save(LotVerificationStage.Approved);
        }
        private void Return(object sender,RoutedEventArgs e)
        {
            var window=new Window{Owner=this,Title="Yêu cầu bổ sung hồ sơ",Width=480,Height=220,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            window.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/QC_Management;component/ResourceXAML/LotVerificationTheme.xaml",UriKind.Relative)});
            window.Foreground=System.Windows.Media.Brushes.Black;
            var panel=new StackPanel{Margin=new Thickness(12)};window.Content=panel;
            panel.Children.Add(new TextBlock{Text="Nội dung cần bổ sung",FontWeight=FontWeights.SemiBold});
            var reason=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=75,Margin=new Thickness(0,8,0,8)};panel.Children.Add(reason);
            var button=new Button{Content="Gửi yêu cầu",Style=(Style)window.FindResource("LotPrimaryButton"),IsDefault=true,HorizontalAlignment=HorizontalAlignment.Right};
            button.Click+=(_,_)=>{if(!string.IsNullOrWhiteSpace(reason.Text))window.DialogResult=true;else {reason.Focus();MessageBox.Show(window,"Nhập nội dung cần bổ sung.","Yêu cầu bổ sung");}};
            panel.Children.Add(button);if(window.ShowDialog()==true)Save(LotVerificationStage.Returned,reason.Text.Trim());
        }
        private void Apply(object sender,RoutedEventArgs e)
        {
            if(MessageBox.Show(this,$"Cập nhật Mean/SD cho {_rows.Count(r=>r.Accept)} range đã duyệt trong đợt này? Không kích hoạt LOT, không tính lại kết quả cũ. Nếu một range không hợp lệ, tất cả sẽ được giữ nguyên.",
                "Áp dụng giới hạn",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)Save(LotVerificationStage.Applied);
        }
        private void Save(LotVerificationStage stage,string reason="")=>Run(()=>{
            if(_device==null)throw new InvalidOperationException("Chọn thiết bị trước khi lưu hồ sơ.");
            var data=stage is LotVerificationStage.Draft or LotVerificationStage.Pending?Snapshot():null;
            var row=LotVerificationBatchService.Save(_device.Id,_record,stage,data,reason);
            // The service returned only after commit; update local state immediately so a
            // refresh failure cannot leave a submitted draft eligible for duplicate sends.
            _record=row;
            string success=stage switch
            {
                LotVerificationStage.Draft=>$"Đã lưu nháp {row.Code}. Chưa gửi duyệt.",
                LotVerificationStage.Pending=>$"Đã gửi duyệt hồ sơ {row.Code}. Trạng thái: Chờ duyệt. Range chưa thay đổi.",
                _=>$"Đã lưu {row.Code}: {row.Status}."+(stage==LotVerificationStage.Applied?" Không thay đổi kết quả IQC cũ.":"")
            };
            if(stage==LotVerificationStage.Applied)
                foreach(var line in row.Snapshot().Lines.Where(l=>l.Accept))AppliedRangeIds.Add(line.Verification.Scope.DetailId);
            try
            {
                _records=LotVerificationBatchService.List(_device.Id);
                SelectRecord(row.Id);ShowRecord(row,refreshMethods:false);
            }
            catch(Exception ex)
            {
                // The write succeeded even though the subsequent read did not.
                RecordLabel.Text=$"{row.Code} · {row.Status}";
                SetButtons();Status.Text=success+" Không tải lại được danh sách. Bấm Làm mới.";
                MessageBox.Show(this,Status.Text+"\n"+LotVerificationBatchService.Error(ex),"Đã lưu, cần làm mới",MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            Status.Text=success;
            if(stage==LotVerificationStage.Pending)
                MessageBox.Show(this,success+"\nQuản lý/Admin có thể mở Hồ sơ chờ duyệt / áp dụng để xem hồ sơ.",
                    "Gửi duyệt thành công",MessageBoxButton.OK,MessageBoxImage.Information);
        },stage==LotVerificationStage.Pending?"Không thể hoàn tất gửi duyệt":"Không thể lưu hồ sơ");
        private void Print(object sender,RoutedEventArgs e)=>Run(()=>{
            if(_record==null)return;LotBatchReport.Print(_record,_records);
        });
        private void Run(Action action,string? errorTitle=null)
        {
            try{action();}
            catch(Exception ex)
            {
                SetButtons();Status.Text=(errorTitle==null?"":errorTitle+": ")+LotVerificationBatchService.Error(ex);
                MessageBox.Show(this,Status.Text,errorTitle??"Hiệu chỉnh range",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        }
        private void CloseWindow(object sender,RoutedEventArgs e)=>Close();
    }
}
