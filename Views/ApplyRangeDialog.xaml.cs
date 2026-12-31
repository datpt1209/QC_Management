using QC_Management.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace QC_Management.Views
{
    public partial class ApplyRangeDialog : Window
    {
        private readonly ObservableCollection<PreviewRow> _rows=new();
        private HistoricalRange? _source,_target;
        private DateTime _start,_endExclusive;
        private bool _initialized,_busy;
        public int[] UpdatedIds {get;private set;}=Array.Empty<int>();

        public ApplyRangeDialog(int selectedRangeId)
        {
            InitializeComponent();
            Width=Math.Min(1320,SystemParameters.WorkArea.Width);Height=Math.Min(770,SystemParameters.WorkArea.Height);
            MinWidth=Math.Min(880,SystemParameters.WorkArea.Width);MinHeight=Math.Min(580,SystemParameters.WorkArea.Height);
            var choices=RetrospectiveRangeService.Choices(selectedRangeId);
            var initial=choices.Single(r=>r.Id==selectedRangeId);
            ScopeLabel.Text=$"{initial.Device}  |  {initial.Test}  |  {initial.Level}";
            SourcePicker.ItemsSource=TargetPicker.ItemsSource=choices;
            SourcePicker.SelectedItem=TargetPicker.SelectedItem=initial;
            StartDatePicker.SelectedDate=EndDatePicker.SelectedDate=DateTime.Today;
            ResultsGrid.ItemsSource=_rows;
            Closing+=(_,e)=>{if(_busy)e.Cancel=true;};
            _initialized=true;Invalidate();
        }
        private static string F(double? v)=>LotBatchPresentation.Format(v,CultureInfo.CurrentCulture);
        public sealed class PreviewRow : BaseViewModel
        {
            public HistoricalQcPreview Preview {get;}
            private readonly HistoricalRange _source,_target;
            private bool _selected;
            public PreviewRow(HistoricalQcPreview preview,HistoricalRange source,HistoricalRange target)
            {Preview=preview;_source=source;_target=target;}
            public bool CanApply=>Preview.CanApply;
            public bool Selected {get=>_selected;set=>SetProperty(ref _selected,value&&CanApply);}
            public int Id=>Preview.Before.Id;
            public string RunAt=>Preview.Before.RunAt.ToString("dd/MM/yyyy HH:mm:ss");
            public string Value=>Preview.Before.Value?.ToString("G",CultureInfo.CurrentCulture)??"—";
            public string SourceLot=>_source.LotLabel;
            public string TargetLot=>_target.LotLabel;
            public string OldRange=>$"{F(Preview.Before.Mean)} / {F(Preview.Before.Sd)}";
            public string NewRange=>$"{F(_target.Mean)} / {F(_target.Sd)}";
            public string OldZ=>F(Preview.Before.Z);
            public string NewZ=>F(Preview.NewZ);
            public string Note=>string.Join(" · ",new[]{Preview.Problem,Preview.Expired?"LOT đích hết hạn tại ngày chạy":"",
                Preview.RangeUpdatedAfterRun?"Range đích được cập nhật sau ngày giờ chạy":"",
                Preview.Before.Excluded==true?"Đã loại trừ":"",Preview.Before.ErrorCount>0?$"{Preview.Before.ErrorCount} hồ sơ lỗi":"",
                Preview.Before.Westgard??"",Preview.Before.OutOfRange==true?"Đánh giá cũ: ngoài giới hạn":""}.Where(t=>!string.IsNullOrWhiteSpace(t)));
        }
        private void FilterChanged(object sender,RoutedEventArgs e){if(_initialized&&!_busy)Invalidate();}
        private void Invalidate()
        {
            foreach(var r in _rows)r.PropertyChanged-=RowChanged;
            _rows.Clear();_source=_target=null;
            if(TargetPicker.SelectedItem is HistoricalRange t)
                TargetLabel.Text=$"Range hiện tại của LOT đích: Mean {F(t.Mean)} / SD {F(t.Sd)} · "+
                    (t.UpdatedAtLocal is DateTime at?$"Cập nhật: {at:dd/MM/yyyy HH:mm:ss}":"Chưa ghi nhận thời điểm cập nhật range");
            else TargetLabel.Text="";
            Status.Text="Chọn LOT và khoảng thời gian, sau đó bấm Xem kết quả.";
            UpdateCount();
        }
        private void RowChanged(object? sender,System.ComponentModel.PropertyChangedEventArgs e)
        {if(e.PropertyName==nameof(PreviewRow.Selected))UpdateCount();}
        private void UpdateCount()
        {
            int selected=_rows.Count(r=>r.Selected);
            CountLabel.Text=$"{_rows.Count} kết quả · {selected} được chọn";
            ApplyButton.IsEnabled=!_busy&&_source!=null&&_target!=null&&selected>0;
            SelectButton.IsEnabled=!_busy&&_rows.Any(r=>r.CanApply&&!r.Preview.Expired);
        }
        private void SetBusy(bool busy)
        {
            _busy=busy;FilterPanel.IsEnabled=!busy;ResultsGrid.IsEnabled=!busy;ReasonText.IsEnabled=!busy;UpdateCount();
        }
        private (DateTime Start,DateTime EndExclusive) Dates()
        {
            if(!StartDatePicker.SelectedDate.HasValue||!EndDatePicker.SelectedDate.HasValue||
                !TimeSpan.TryParseExact(StartTimeText.Text.Trim(),new[]{"hh\\:mm","h\\:mm"},CultureInfo.InvariantCulture,out var from)||
                !TimeSpan.TryParseExact(EndTimeText.Text.Trim(),new[]{"hh\\:mm","h\\:mm"},CultureInfo.InvariantCulture,out var to))
                throw new InvalidOperationException("Nhập ngày và giờ HH:mm hợp lệ.");
            var start=StartDatePicker.SelectedDate.Value.Date.Add(from);
            // End is inclusive of the selected minute (including seconds).
            var end=EndDatePicker.SelectedDate.Value.Date.Add(to).AddMinutes(1);
            if(start>=end||start>DateTime.Now)throw new InvalidOperationException("Khoảng thời gian không hợp lệ hoặc ở tương lai.");
            return(start,end);
        }
        private async void Preview_Click(object sender,RoutedEventArgs e)
        {
            try
            {
                if(SourcePicker.SelectedItem is not HistoricalRange source||TargetPicker.SelectedItem is not HistoricalRange target)
                    throw new InvalidOperationException("Chọn LOT nguồn và LOT đích.");
                var dates=Dates();Invalidate();SetBusy(true);Status.Text="Đang tải kết quả…";
                var preview=await Task.Run(()=>RetrospectiveRangeService.Preview(source,target,dates.Start,dates.EndExclusive));
                _source=source;_target=target;_start=dates.Start;_endExclusive=dates.EndExclusive;
                foreach(var p in preview){var row=new PreviewRow(p,source,target);row.PropertyChanged+=RowChanged;_rows.Add(row);}
                int beforeUpdate=preview.Count(p=>p.CanApply&&p.RangeUpdatedAfterRun);
                Status.Text=preview.Count==0?"Không có kết quả thuộc LOT nguồn và khoảng thời gian đã chọn.":
                    $"Có {preview.Count(p=>p.CanApply)} kết quả có thể hồi cứu; {preview.Count(p=>!p.CanApply)} không hợp lệ. Kiểm tra rồi tích các điểm cần sửa."+
                    (beforeUpdate>0?$" Lưu ý: {beforeUpdate} điểm trước thời điểm cập nhật range đích.":"");
            }
            catch(Exception ex){Status.Text=ex.Message;MessageBox.Show(this,ex.Message,"Xem trước",MessageBoxButton.OK,MessageBoxImage.Warning);}
            finally{SetBusy(false);}
        }
        private void Select_Click(object sender,RoutedEventArgs e)
        {if(!_busy)foreach(var r in _rows)r.Selected=r.CanApply&&!r.Preview.Expired;}
        private void Clear_Click(object sender,RoutedEventArgs e)
        {if(!_busy)foreach(var r in _rows)r.Selected=false;}
        private async void Apply_Click(object sender,RoutedEventArgs e)
        {
            if(_busy||_source is not HistoricalRange source||_target is not HistoricalRange target)return;
            var selected=_rows.Where(r=>r.Selected&&r.CanApply).Select(r=>r.Preview).ToArray();
            string reason=ReasonText.Text.Trim();
            if(selected.Length==0||reason.Length==0){MessageBox.Show(this,"Chọn kết quả và nhập lý do hồi cứu.");return;}
            int expired=selected.Count(r=>r.Expired);int errors=selected.Count(r=>r.Before.ErrorCount>0||r.Before.OutOfRange==true||!string.IsNullOrWhiteSpace(r.Before.Westgard));
            int beforeUpdate=selected.Count(r=>r.RangeUpdatedAfterRun);
            string warning=expired>0?$"\nCẢNH BÁO: {expired} điểm chạy sau hạn LOT đích. Chỉ tiếp tục nếu đã xác minh LOT thực tế.":"";
            if(beforeUpdate>0)
                warning+=$"\nCẢNH BÁO: {beforeUpdate} điểm chạy trước thời điểm cập nhật range của LOT đích. Xác nhận dùng Mean/SD hiện tại ({F(target.Mean)} / {F(target.Sd)}), không phải range lịch sử tại ngày chạy.";
            else if(!target.UpdatedAtLocal.HasValue)
                warning+="\nChưa có thông tin thời điểm cập nhật range đích. Hãy xác minh Mean/SD hiện tại phù hợp để hồi cứu.";
            if(MessageBox.Show(this,$"Hồi cứu {selected.Length} điểm: {source.LotLabel} → {target.LotLabel}.\n{errors} điểm có đánh giá/lỗi cũ (giữ nguyên).\nChỉ thay LOT, Mean/SD và Z-score; có nhật ký trước/sau.{warning}\nXác nhận áp dụng?",
                "Xác nhận hồi cứu",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try
            {
                SetBusy(true);Status.Text="Đang lưu hồi cứu…";
                var ids=await Task.Run(()=>RetrospectiveRangeService.Apply(source,target,_start,_endExclusive,selected,reason,expired>0,beforeUpdate>0));
                UpdatedIds=ids;
                SetBusy(false);
                MessageBox.Show(this,$"Đã hồi cứu {ids.Length} kết quả và lưu nhật ký. Không thay đổi Range đang sử dụng.","Hoàn tất");
                DialogResult=true;
            }
            catch(Exception ex)
            {
                Invalidate();Status.Text=ex.Message;MessageBox.Show(this,ex.Message,"Không thể áp dụng",MessageBoxButton.OK,MessageBoxImage.Error);
            }
            finally{SetBusy(false);}
        }
        private void Close_Click(object sender,RoutedEventArgs e){if(!_busy)Close();}
    }
}
