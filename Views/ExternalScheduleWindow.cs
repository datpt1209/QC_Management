using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using PackIcon = MaterialDesignThemes.Wpf.PackIcon;
using PackIconKind = MaterialDesignThemes.Wpf.PackIconKind;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;

namespace QC_Management.Views
{
    // Read schedules from the saved rounds. Actual execution is recorded separately.
    public sealed class ExternalScheduleWindow : Window
    {
        private readonly ComboBox _year = new() { Width = 108 };
        private readonly ComboBox _month = new() { Width = 85, ItemsSource = Enumerable.Range(1, 12) };
        private readonly TextBlock _status = new() { Foreground = Brushes.SlateGray, TextWrapping = TextWrapping.Wrap };
        private readonly DataGrid _annual = Grid(), _monthly = Grid();
        private readonly TabControl _tabs = new();
        private readonly Button _load, _print, _editRun;
        private readonly Dictionary<int,int> _monthlyRoundIds = new();
        private List<ExternalProgram> _programData = new();
        private const string Roster = QC_Management.ViewModels.ExternalProgramViewModel.DutyRoster;
        private readonly System.Collections.ObjectModel.ObservableCollection<string> _people = new() { Roster };
        private List<ExternalRound> _roundData = new();
        private List<RunInfo> _runs = new();
        private DataTable _yearTable = new(), _monthTable = new();
        private int _loadedYear;
        private int _loadedMonth;
        private bool _busy;

        private readonly int? _focusRound;
        public bool Changed { get; private set; }
        public ExternalScheduleWindow(int year, int month, int? focusRound = null)
        {
            _focusRound = focusRound;
            Title = "Kế hoạch theo dõi ngoại kiểm";
            Width = 1250; Height = 760; MinWidth = 850; MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(BackgroundProperty, "QC.Canvas");
            FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            _year.SetResourceReference(StyleProperty, "MaterialDesignOutlinedComboBox");
            _month.SetResourceReference(StyleProperty, "MaterialDesignOutlinedComboBox");
            foreach (var selector in new[] { _year, _month })
            {
                selector.MinHeight = selector.Height = 34;
                selector.FontSize = 12;
                selector.VerticalContentAlignment = VerticalAlignment.Center;
                selector.Padding = new Thickness(8,3,8,3);
            }
            _tabs.Background = Brushes.White;
            _year.ItemsSource = Enumerable.Range(2000, DateTime.Today.Year + 11 - 2000).Append(year).Distinct().OrderByDescending(y => y).ToList();
            _year.SelectedItem = year;
            _month.SelectedItem = month is >= 1 and <= 12 ? month : DateTime.Today.Month;
            var root = new DockPanel { Margin = new Thickness(12) };
            var top = new StackPanel { Margin = new Thickness(0,0,0,8) };
            top.Children.Add(new TextBlock { Text = Title, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brush("#26364A") });
            var tools = new WrapPanel { Margin = new Thickness(0,8,0,5) };
            tools.Children.Add(Label("Năm")); tools.Children.Add(_year);
            tools.Children.Add(Label("Tháng")); tools.Children.Add(_month);
            _load = Button("Tải lịch", PackIconKind.Refresh, async () => await LoadAsync());
            _print = Button("In kế hoạch", PackIconKind.Printer, () => { Print(); return Task.CompletedTask; });
            _editRun = Button("Cập nhật thực hiện", PackIconKind.Pencil, async () => await EditRunAsync());
            tools.Children.Add(_load); tools.Children.Add(_editRun); tools.Children.Add(_print);
            top.Children.Add(tools); top.Children.Add(_status);
            var header = new Border { Child = top, Padding = new Thickness(10), Margin = new Thickness(0,0,0,8) };
            header.SetResourceReference(StyleProperty, "QC.Card");
            DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);

            _tabs.Items.Add(new TabItem { Header = "Kế hoạch năm", Content = _annual });
            _tabs.Items.Add(new TabItem { Header = "Kế hoạch tháng", Content = _monthly });
            var contentCard = new Border { Child = _tabs, Padding = new Thickness(6) };
            contentCard.SetResourceReference(StyleProperty, "QC.Card");
            root.Children.Add(contentCard); Content = root;
            _monthly.SelectionChanged += (_, _) => UpdateButtons();
            _tabs.SelectionChanged += (_, e) => { if (e.Source == _tabs) UpdateButtons(); };
            _tabs.SelectedIndex = focusRound.HasValue ? 1 : 0;
            _year.SelectionChanged += async (_, _) => { if (IsLoaded && !_busy && _year.SelectedItem is int y && y != _loadedYear) await LoadAsync(); };
            _month.SelectionChanged += (_, _) =>
            {
                if (_busy || _loadedYear == 0 || _month.SelectedItem is not int m) return;
                _loadedMonth = m;
                _tabs.SelectedIndex = 1;
                BuildTables();
            };
            Loaded += async (_, _) => await LoadAsync();
            Closing += (_, e) => { if (_busy) e.Cancel = true; };
            ConfigureTables();
            UpdateButtons();
        }

        private static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        private static DataGrid Grid()
        {
            var grid = new DataGrid
            {
                AutoGenerateColumns = true, IsReadOnly = true, CanUserAddRows = false,
            CanUserDeleteRows = false, HeadersVisibility = DataGridHeadersVisibility.Column,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            AlternatingRowBackground = new SolidColorBrush(Color.FromRgb(248,250,252)),
            SelectionMode = DataGridSelectionMode.Single, FontSize = 12,
            RowHeaderWidth = 0, MinRowHeight = 34, ColumnHeaderHeight = 40,
            Background = Brushes.White, HorizontalGridLinesBrush = Brush("#E2E8F0"), SelectionUnit = DataGridSelectionUnit.FullRow, AlternationCount = 2
            };
            var header = new Style(typeof(DataGridColumnHeader));
            header.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#EAF0F7")));
            header.Setters.Add(new Setter(Control.ForegroundProperty, Brush("#26364A")));
            header.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            header.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6,3,6,3)));
            var headerText = new DataTemplate();
            var headerFactory = new FrameworkElementFactory(typeof(TextBlock));
            headerFactory.SetBinding(TextBlock.TextProperty, new Binding());
            headerFactory.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            headerText.VisualTree = headerFactory;
            header.Setters.Add(new Setter(ContentControl.ContentTemplateProperty, headerText));
            grid.ColumnHeaderStyle = header;
            grid.Resources[SystemColors.HighlightBrushKey] = Brush("#CFE3FF");
            grid.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = Brush("#CFE3FF");
            grid.Resources[SystemColors.HighlightTextBrushKey] = Brush("#123B70");
            grid.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = Brush("#123B70");
            return grid;
        }
        private static TextBlock Label(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8,0,5,0) };
        private Button Button(string t, PackIconKind icon, Func<Task> run)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new PackIcon { Kind = icon, Width = 15, Height = 15, Margin = new Thickness(0,0,5,0), VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(new TextBlock { Text = t, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = content, Margin = new Thickness(8,0,0,4) };
            b.SetResourceReference(StyleProperty, "QC.ActionButton");
            b.Click += async (_, _) => await run();
            return b;
        }
        private void ConfigureTables()
        {
            _annual.AutoGeneratingColumn += (_,e) => { e.Column.Width = new DataGridLength(e.PropertyName.StartsWith("T") && int.TryParse(e.PropertyName.Substring(1), out var monthNumber) ? 73 : e.PropertyName == "Tên chương trình" ? 180 : e.PropertyName == "STT" ? 42 : 100); WrapColumn(e.Column); };
            _monthly.AutoGeneratingColumn += (_,e) => { e.Column.Width = new DataGridLength(e.PropertyName == "Chương trình" ? 210 : e.PropertyName == "STT" ? 42 : e.PropertyName == "Người thực hiện" ? 180 : e.PropertyName == "Tiến độ" ? 210 : 125); WrapColumn(e.Column); if(e.PropertyName=="Tiến độ" && e.Column is DataGridTextColumn statusColumn) statusColumn.ElementStyle = ProgressStyle(); };
        }
        private static Style ProgressStyle()
        {
            var style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            style.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(6,3,6,3)));
            style.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold));
            style.Setters.Add(new Setter(TextBlock.ForegroundProperty, Brush("#26364A")));
            style.Setters.Add(new Setter(TextBlock.BackgroundProperty, Brush("#E2E8F0")));
            var colors = new Dictionary<string,string>
            {
                ["Sắp đến hạn"]="#FFF3D8", ["Quá hạn gửi, chưa ghi nhận gửi"]="#FEE2E2",
                ["Quá hạn nhận báo cáo"]="#FEE2E2", ["Đã thực hiện, chưa ghi nhận gửi"]="#DBEAFE",
                ["Chờ bản phân tích"]="#F3E8FF", ["Đã nhận báo cáo, chưa nhập"]="#FFF3D8",
                ["Đã nhập kết quả"]="#DBEAFE", ["Hoàn tất/đã khóa"]="#D1FAE5"
            };
            foreach(var entry in colors)
            {
                var trigger = new DataTrigger { Binding = new Binding("[Tiến độ]"), Value = entry.Key };
                trigger.Setters.Add(new Setter(TextBlock.BackgroundProperty, Brush(entry.Value)));
                style.Triggers.Add(trigger);
            }
            return style;
        }
        private static void WrapColumn(DataGridColumn c)
        {
            if (c is DataGridTextColumn tc)
            {
                var style = new Style(typeof(TextBlock));
                style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                style.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(4,3,4,3)));
                tc.ElementStyle = style;
            }
        }
        private void UpdateButtons()
        {
            _load.IsEnabled = !_busy;
            _editRun.Visibility = _tabs.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            _editRun.IsEnabled = !_busy && _loadedYear > 0 && _tabs.SelectedIndex == 1 && SelectedRoundId() > 0;
            _print.IsEnabled = !_busy && _loadedYear > 0;
            _year.IsEnabled = !_busy; _month.IsEnabled = !_busy;
        }
        private async Task LoadAsync()
        {
            if (_busy) return;
            if (_year.SelectedItem is not int year) { _status.Text = "Chọn năm kế hoạch."; return; }
            _status.Text = "Đang tải kế hoạch…";
            _busy = true; UpdateButtons();
            try
            {
                using var db = new QcManagmentContext();
                var programs = await db.ExternalPrograms.AsNoTracking()
                    .Where(p => p.Year == year || p.Rounds.Any(r => r.PlanYear == year ||
                        (r.PlanYear == null && r.SubmissionDeadline.HasValue && r.SubmissionDeadline.Value.Year == year)))
                    .OrderBy(p => p.Name).ToListAsync();
                var ids = programs.Select(p=>p.Id).ToList();
                var rounds = await db.ExternalRounds.AsNoTracking()
                    .Where(r => ids.Contains(r.ExternalProgramId) && (r.PlanYear == year ||
                        (r.PlanYear == null && (r.SubmissionDeadline == null || r.SubmissionDeadline.Value.Year == year))))
                    .ToListAsync();
                var roundIds = rounds.Select(r=>r.Id).ToList();
                var runs = await db.ExternalResults.AsNoTracking().Where(r=>r.ExternalRoundId.HasValue && roundIds.Contains(r.ExternalRoundId.Value)).Select(r=>new RunInfo { RoundId = r.ExternalRoundId!.Value, Date = r.DateRun, SavedAt = r.ResultSavedAt, Person = r.RunByUser != null && r.RunByUser.DisplayName != null && r.RunByUser.DisplayName != "" ? r.RunByUser.DisplayName : r.RunBy }).ToListAsync();
                var staff = await db.Users.AsNoTracking().Select(u => u.DisplayName).ToListAsync();
                foreach (var name in staff.Concat(rounds.Select(r => r.SchedulePerformedBy ?? "")).Where(n => !string.IsNullOrWhiteSpace(n)).OrderBy(n => n))
                    if (!_people.Contains(name)) _people.Add(name);
                _programData = programs; _roundData = rounds; _runs = runs;
                _loadedYear = year; _loadedMonth = _month.SelectedItem is int m ? m : DateTime.Today.Month;
                BuildTables();
                if (_focusRound.HasValue)
                {
                    var entry = _monthlyRoundIds.FirstOrDefault(x => x.Value == _focusRound.Value);
                    if (entry.Key > 0)
                    {
                        _monthly.SelectedItem = _monthTable.DefaultView[entry.Key - 1];
                        _monthly.ScrollIntoView(_monthly.SelectedItem);
                    }
                }
            }
            catch(Exception ex)
            {
                _loadedYear = 0;
                _annual.ItemsSource = _monthly.ItemsSource = null;
                _status.Text = "Không tải được lịch. " + ex.GetBaseException().Message;
            }
            finally { _busy = false; UpdateButtons(); }
        }
        private static int? YearOf(ExternalRound r) => r.PlanYear ?? r.SubmissionDeadline?.Year;
        private static int? MonthOf(ExternalRound r) => r.PlanMonth ?? r.SubmissionDeadline?.Month;
        private static string Date(DateTime? d) => d?.ToString("dd/MM/yyyy") ?? "";
        private static string Deadline(ExternalRound r) => string.IsNullOrWhiteSpace(r.PlannedRunNote) ? Date(r.SubmissionDeadline) : (Date(r.SubmissionDeadline) + "\n(" + r.PlannedRunNote + ")").Trim();
        private static string AnnualDeadline(ExternalRound r,int year)
        {
            var d=r.SubmissionDeadline;
            var date=d.HasValue ? d.Value.ToString(d.Value.Year==year?"dd/MM":"dd/MM/yy") : "";
            return string.IsNullOrWhiteSpace(r.PlannedRunNote) ? date : (date+"\n("+r.PlannedRunNote+")").Trim();
        }
        private void BuildTables()
        {
            _yearTable = new DataTable(); _monthTable = new DataTable(); _monthlyRoundIds.Clear();
            foreach(var c in new[]{"STT","Tên chương trình","Mã chương trình"}.Concat(Enumerable.Range(1,12).Select(m=>"T"+m))) _yearTable.Columns.Add(c);
            foreach(var c in new[]{"STT","Chương trình","Đợt","Hạn gửi kết quả","Dự kiến chạy","Ngày thực hiện","Người thực hiện","Ngày dự kiến gửi bản phân tích","Ngày gửi thực tế","Ngày nhận bản phân tích","Nhập báo cáo gần nhất","Tiến độ"}) _monthTable.Columns.Add(c);
            var scheduled = _roundData.Where(r=>YearOf(r)==_loadedYear).ToList();
            var programs = _programData.Where(p=>p.Year==_loadedYear || scheduled.Any(r=>r.ExternalProgramId==p.Id)).ToList();
            int n=0, monthly=0;
            foreach(var p in programs)
            {
                var pr=scheduled.Where(r=>r.ExternalProgramId==p.Id).OrderBy(r=>r.SubmissionDeadline).ThenBy(r=>r.DisplayName).ToList();
                var values=new List<object>{++n,p.Name,p.ProgramCode ?? ""};
                for(int m=1;m<=12;m++)
                {
                    var dates=pr.Where(r=>MonthOf(r)==m).Select(r=>!r.SubmissionDeadline.HasValue ? r.DisplayName+" (chưa có hạn)" : AnnualDeadline(r,_loadedYear));
                    values.Add(string.Join("\n",dates));
                }
                _yearTable.Rows.Add(values.ToArray());
                var monthlyRounds=pr.Where(r=>MonthOf(r)==_loadedMonth).ToList();
                if(monthlyRounds.Count==0) { _monthTable.Rows.Add(++monthly,Display(p),"—","—","—","—","—","—","—","—","—","Không có đợt"); continue; }
                foreach(var r in monthlyRounds)
                {
                    var runs=_runs.Where(x=>x.RoundId==r.Id).ToList();
                    _monthlyRoundIds[++monthly] = r.Id;
                    _monthTable.Rows.Add(monthly,Display(p),r.DisplayName,Deadline(r),Date(r.PlannedRunDate),
                        r.SchedulePerformedAt.HasValue ? Date(r.SchedulePerformedAt) : string.Join("\n",runs.Select(x=>x.Date.Date).Distinct().OrderBy(x=>x).Select(x=>Date(x))),
                        Performer(r, runs),
                        Date(r.ExpectedReportDate), Date(r.SubmittedAt), Date(r.ReceivedAt), Date(runs.Select(x=>x.SavedAt).Max() is DateTime saved ? DateTime.SpecifyKind(saved,DateTimeKind.Utc).ToLocalTime() : (DateTime?)null), Progress(r,runs.Count>0));
                }
            }
            _annual.ItemsSource=_yearTable.DefaultView; _monthly.ItemsSource=_monthTable.DefaultView;
            int missing=_roundData.Count(r=>_programData.Any(p=>p.Id==r.ExternalProgramId && p.Year==_loadedYear) && (!r.SubmissionDeadline.HasValue || !MonthOf(r).HasValue));
            _status.Text=$"Năm {_loadedYear} · {scheduled.Count} đợt  |  Tháng {_loadedMonth:00} · {_monthlyRoundIds.Count} đợt  |  {missing} đợt thiếu hạn gửi hoặc kỳ. Chỉnh kế hoạch tại Thông tin đợt.";
        }
        private static string Performer(ExternalRound round, List<RunInfo> runs)
        {
            var actual = string.Join("\n", runs.Select(x => x.Person).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
            if (!string.IsNullOrWhiteSpace(round.SchedulePerformedBy) && round.SchedulePerformedBy != Roster)
                return round.SchedulePerformedBy;
            return string.IsNullOrWhiteSpace(actual) ? Roster : actual;
        }
        private static string Progress(ExternalRound r,bool hasResults)
        {
            if(r.Status==2 || r.Status==3) return "Hoàn tất/đã khóa";
            if(hasResults || r.Status==1) return "Đã nhập kết quả";
            if(r.ReceivedAt.HasValue) return "Đã nhận báo cáo, chưa nhập";
            if(r.SubmittedAt.HasValue)
                return r.ExpectedReportDate.HasValue && r.ExpectedReportDate.Value.Date < DateTime.Today ? "Quá hạn nhận báo cáo" : "Chờ bản phân tích";
            if(r.SubmissionDeadline.HasValue && r.SubmissionDeadline.Value.Date < DateTime.Today) return "Quá hạn gửi, chưa ghi nhận gửi";
            if(r.SchedulePerformedAt.HasValue) return "Đã thực hiện, chưa ghi nhận gửi";
            if(!r.SubmissionDeadline.HasValue) return "Chưa có hạn";
            if(r.SubmissionDeadline.Value.Date <= DateTime.Today.AddDays(7)) return "Sắp đến hạn";
            return "Chưa ghi nhận thực hiện";
        }

        private int SelectedRoundId()
        {
            return _monthly.SelectedItem is DataRowView row && int.TryParse(Convert.ToString(row["STT"]),out var n) && _monthlyRoundIds.TryGetValue(n,out var id) ? id : 0;
        }

        private async Task EditRunAsync()
        {
            int id=SelectedRoundId();
            if(_busy || id==0) return;
            var r=_roundData.FirstOrDefault(x=>x.Id==id);
            if(r==null) return;
            var date=new DatePicker { SelectedDate=r.SchedulePerformedAt, Margin=new Thickness(0,4,0,12) };
            var sent=new DatePicker { SelectedDate=r.SubmittedAt, Margin=new Thickness(0,4,0,12), Language=System.Windows.Markup.XmlLanguage.GetLanguage("vi-VN") };
            var received=new DatePicker { SelectedDate=r.ReceivedAt, Margin=new Thickness(0,4,0,12), Language=System.Windows.Markup.XmlLanguage.GetLanguage("vi-VN") };
            foreach (var picker in new[] { date, sent, received })
            {
                picker.SetResourceReference(StyleProperty, "MaterialDesignOutlinedDatePicker");
                picker.Height = picker.MinHeight = 34;
                picker.FontSize = 12;
                picker.Padding = new Thickness(6,2,6,2);
                picker.Language = System.Windows.Markup.XmlLanguage.GetLanguage("vi-VN");
            }
            var person = new ComboBox { ItemsSource = _people, SelectedItem = string.IsNullOrWhiteSpace(r.SchedulePerformedBy) ? Roster : r.SchedulePerformedBy,
                Height = 34, MinHeight = 34, FontSize = 12, Padding = new Thickness(8,3,8,3), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0,4,0,12) };
            person.SetResourceReference(StyleProperty, "MaterialDesignOutlinedComboBox");
            var dialog=new Window { Owner=this, Title="Cập nhật thực hiện ngoại kiểm", Width=440, SizeToContent=SizeToContent.Height, WindowStartupLocation=WindowStartupLocation.CenterOwner, ResizeMode=ResizeMode.NoResize };
            var panel=new StackPanel { Margin=new Thickness(16) };
            panel.Children.Add(new TextBlock { Text=r.DisplayName, FontWeight=FontWeights.SemiBold });
            panel.Children.Add(Label("Ngày thực hiện")); panel.Children.Add(date);
            panel.Children.Add(Label("Người thực hiện")); panel.Children.Add(person);
            panel.Children.Add(Label("Ngày gửi thực tế")); panel.Children.Add(sent);
            panel.Children.Add(Label("Ngày nhận bản phân tích")); panel.Children.Add(received);
            panel.Children.Add(new TextBlock { Text="Ngày thực hiện để trống sẽ lấy theo kết quả đã lưu, nếu có.", TextWrapping=TextWrapping.Wrap, Foreground=Brushes.SlateGray });
            var save=new Button { Content="Lưu", Margin=new Thickness(0,12,0,0), IsDefault=true };
            save.SetResourceReference(StyleProperty, "QC.ActionButton");
            save.Click += (_,_)=> { if(date.SelectedDate.HasValue && sent.SelectedDate.HasValue && sent.SelectedDate.Value.Date < date.SelectedDate.Value.Date || sent.SelectedDate.HasValue && received.SelectedDate.HasValue && received.SelectedDate.Value.Date < sent.SelectedDate.Value.Date) { MessageBox.Show(dialog,"Các ngày thực hiện, gửi, nhận phải theo thứ tự."); return; } dialog.DialogResult=true; }; panel.Children.Add(save); dialog.Content=panel;
            if(dialog.ShowDialog()!=true) return;
            _busy=true; UpdateButtons();
            try
            {
                using var db=new QcManagmentContext();
                var entity=await db.ExternalRounds.FindAsync(id) ?? throw new InvalidOperationException("Không tìm thấy đợt.");
                entity.SchedulePerformedAt=date.SelectedDate?.Date;
                entity.SubmittedAt=sent.SelectedDate?.Date;
                entity.ReceivedAt=received.SelectedDate?.Date;
                entity.SchedulePerformedBy=person.SelectedItem as string ?? Roster;
                await db.SaveChangesAsync();
                Changed = true;
                _busy=false; await LoadAsync();
            }
            catch(Exception ex) { _status.Text="Không lưu được thực hiện: "+ex.Message; }
            finally { _busy=false; UpdateButtons(); }
        }
        private static string Display(ExternalProgram p) => string.IsNullOrWhiteSpace(p.ProgramCode) ? p.Name : p.Name+" ("+p.ProgramCode+")";
        private void Print()
        {
            if(_loadedYear==0 || _busy) return;
            var monthly=_tabs.SelectedIndex==1;
            var source=monthly?_monthTable:_yearTable;
            if(source.Rows.Count==0) { _status.Text="Không có dữ liệu để in."; return; }
            try
            {
                var keys=monthly?new[]{"STT","ProgramName","RoundCode","Deadline","PerformedAt","PerformedBy","ExpectedReport"}:
                    new[]{"STT","ProgramName","ProgramCode"}.Concat(Enumerable.Range(1,12).Select(m=>"T"+m)).ToArray();
                var data=new DataTable("ScheduleData");
                foreach(var key in keys) data.Columns.Add(key,typeof(string));
                foreach(DataRow row in source.Rows)
            {
                if (!monthly) data.Rows.Add(row.ItemArray);
                else
                {
                    string dates = row["Dự kiến chạy"].ToString() == "—" ? "—" :
                        $"Dự kiến: {row["Dự kiến chạy"]}\nThực tế: {row["Ngày thực hiện"]}";
                    data.Rows.Add(row["STT"], row["Chương trình"], row["Đợt"], row["Hạn gửi kết quả"],
                        dates, row["Người thực hiện"], row["Ngày dự kiến gửi bản phân tích"]);
                }
            }
                var title=monthly?$"KẾ HOẠCH THEO DÕI THỰC HIỆN NGOẠI KIỂM THÁNG {_loadedMonth:00} NĂM {_loadedYear}":$"LỊCH GỬI KẾT QUẢ NGOẠI KIỂM NĂM {_loadedYear}";
                var viewer=new ExternalScheduleReportWindow(data,monthly,title) { Owner=this };
                viewer.ShowDialog();
            }
            catch(Exception ex) { _status.Text="Không thể mở báo cáo kế hoạch: "+ex.Message; }
        }
        private sealed class RunInfo { public int RoundId {get;set;} public DateTime Date {get;set;} public string? Person {get;set;} public DateTime? SavedAt {get;set;} }
    }
}
