using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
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
    // Independent schedule editor; reads persisted EQA data rather than creating duplicate rounds.
    public sealed class ExternalScheduleWindow : Window
    {
        private readonly ComboBox _year = new() { Width = 100, IsEditable = true };
        private readonly ComboBox _month = new() { Width = 85, ItemsSource = Enumerable.Range(1, 12) };
        private readonly TextBlock _status = new() { Foreground = Brushes.SlateGray, TextWrapping = TextWrapping.Wrap };
        private readonly DataGrid _annual = Grid(false), _monthly = Grid(false), _programs = Grid(true), _rounds = Grid(true);
        private readonly TabControl _tabs = new();
        private readonly Button _load, _save, _print, _editRun;
        private readonly Dictionary<int,int> _monthlyRoundIds = new();
        private List<ExternalProgram> _programData = new();
        private const string Roster = QC_Management.ViewModels.ExternalProgramViewModel.DutyRoster;
        private readonly System.Collections.ObjectModel.ObservableCollection<string> _people = new() { Roster };
        private List<ExternalRound> _roundData = new();
        private List<RunInfo> _runs = new();
        private List<ProgramEdit> _programEdits = new();
        private List<RoundEdit> _roundEdits = new();
        private DataTable _yearTable = new(), _monthTable = new();
        private int _loadedYear;
        private int _loadedMonth;
        private bool _busy;
        private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

        public ExternalScheduleWindow()
        {
            Title = "Kế hoạch theo dõi ngoại kiểm";
            Width = 1250; Height = 760; MinWidth = 850; MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(BackgroundProperty, "QC.Canvas");
            FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            _year.SetResourceReference(StyleProperty, "MaterialDesignOutlinedComboBox");
            _month.SetResourceReference(StyleProperty, "MaterialDesignOutlinedComboBox");
            _year.MinHeight = _month.MinHeight = 34;
            _tabs.Background = Brushes.White;
            _year.ItemsSource = Enumerable.Range(DateTime.Today.Year - 5, 11);
            _year.Text = DateTime.Today.Year.ToString();
            _month.SelectedItem = DateTime.Today.Month;
            var root = new DockPanel { Margin = new Thickness(12) };
            var top = new StackPanel { Margin = new Thickness(0,0,0,8) };
            top.Children.Add(new TextBlock { Text = Title, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brush("#26364A") });
            var tools = new WrapPanel { Margin = new Thickness(0,8,0,5) };
            tools.Children.Add(Label("Năm")); tools.Children.Add(_year);
            tools.Children.Add(Label("Tháng")); tools.Children.Add(_month);
            _load = Button("Tải lịch", PackIconKind.Refresh, async () => await LoadAsync());
            _save = Button("Lưu thông tin lịch", PackIconKind.ContentSave, async () => await SaveAsync());
            _print = Button("In kế hoạch", PackIconKind.Printer, () => { Print(); return Task.CompletedTask; });
            _editRun = Button("Cập nhật thực hiện", PackIconKind.Pencil, async () => await EditRunAsync());
            tools.Children.Add(_load); tools.Children.Add(_save); tools.Children.Add(_editRun); tools.Children.Add(_print);
            top.Children.Add(tools); top.Children.Add(_status);
            var header = new Border { Child = top, Padding = new Thickness(10), Margin = new Thickness(0,0,0,8) };
            header.SetResourceReference(StyleProperty, "QC.Card");
            DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);

            _tabs.Items.Add(new TabItem { Header = "Kế hoạch năm", Content = _annual });
            _tabs.Items.Add(new TabItem { Header = "Kế hoạch tháng", Content = _monthly });
            var editor = new System.Windows.Controls.Grid { Margin = new Thickness(8) };
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            editor.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            editor.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
            AddAt(editor, new TextBlock { Text = "Mã chương trình — nhập theo tài liệu đơn vị ngoại kiểm", Margin = new Thickness(0,0,0,5), FontWeight = FontWeights.SemiBold }, 0);
            AddAt(editor, _programs, 1);
            AddAt(editor, new TextBlock { Text = "Lịch từng đợt — nhập ngày dd/MM/yyyy. Năm và tháng kế hoạch phải đi cùng nhau; có thể để trống để xếp theo hạn gửi. Có thể ghi ngày/người thực hiện trước khi nhập kết quả.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,5) }, 2);
            AddAt(editor, _rounds, 3);
            _tabs.Items.Add(new TabItem { Header = "Thiết lập lịch", Content = editor });
            var contentCard = new Border { Child = _tabs, Padding = new Thickness(6) };
            contentCard.SetResourceReference(StyleProperty, "QC.Card");
            root.Children.Add(contentCard); Content = root;
            _monthly.SelectionChanged += (_, _) => UpdateButtons();
            _tabs.SelectionChanged += (_, e) => { if (e.Source == _tabs) UpdateButtons(); };
            _month.SelectionChanged += (_, _) => { if (!_busy && _loadedYear > 0 && _month.SelectedItem is int m) { _loadedMonth = m; BuildTables(); } };
            Loaded += async (_, _) => await LoadAsync();
            Closing += (_, e) => { if (_busy) e.Cancel = true; else if (HasEdits() && MessageBox.Show(this, "Có thay đổi chưa lưu. Đóng và bỏ các thay đổi này?", "Xác nhận", MessageBoxButton.YesNo) != MessageBoxResult.Yes) e.Cancel = true; };
            ConfigureEditors();
            UpdateButtons();
        }

        private static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        private static DataGrid Grid(bool edit)
        {
            var grid = new DataGrid
            {
            AutoGenerateColumns = !edit, IsReadOnly = !edit, CanUserAddRows = false,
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
        private static void AddAt(System.Windows.Controls.Grid g, UIElement e, int row) { System.Windows.Controls.Grid.SetRow(e,row); g.Children.Add(e); }
        private static void Column(DataGrid g, string header, string property, double width, bool readOnly = false)
        {
            g.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(property) { Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = new DataGridLength(width), IsReadOnly = readOnly });
        }
        private void ConfigureEditors()
        {
            Column(_programs,"Năm",nameof(ProgramEdit.Year),70,true);
            Column(_programs,"Chương trình",nameof(ProgramEdit.Name),280,true);
            Column(_programs,"Mã chương trình",nameof(ProgramEdit.Code),180);
            Column(_rounds,"Chương trình",nameof(RoundEdit.Program),200,true);
            Column(_rounds,"Đợt",nameof(RoundEdit.Code),105,true);
            Column(_rounds,"Năm KH",nameof(RoundEdit.Year),80);
            Column(_rounds,"Tháng KH",nameof(RoundEdit.Month),80);
            Column(_rounds,"Hạn gửi",nameof(RoundEdit.Deadline),120);
            Column(_rounds,"Dự kiến bản phân tích",nameof(RoundEdit.Expected),160);
            Column(_rounds,"Ghi chú lịch chạy",nameof(RoundEdit.Note),180);
            Column(_rounds,"Ngày thực hiện",nameof(RoundEdit.Performed),125);
            _rounds.Columns.Add(new DataGridComboBoxColumn
            {
                Header = "Người thực hiện", Width = new DataGridLength(220),
                ItemsSource = _people,
                SelectedItemBinding = new Binding(nameof(RoundEdit.Person)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }
            });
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
            _load.IsEnabled = !_busy; _save.IsEnabled = !_busy && _loadedYear > 0 && _tabs.SelectedIndex == 2;
            _editRun.Visibility = _tabs.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            _editRun.IsEnabled = !_busy && _tabs.SelectedIndex == 1 && SelectedRoundId() > 0;
            _print.IsEnabled = !_busy && _loadedYear > 0 && _tabs.SelectedIndex != 2;
            _year.IsEnabled = !_busy; _month.IsEnabled = !_busy;
            _programs.IsEnabled = !_busy; _rounds.IsEnabled = !_busy;
        }
        private void CommitEditors()
        {
            _programs.CommitEdit(DataGridEditingUnit.Cell,true); _programs.CommitEdit(DataGridEditingUnit.Row,true);
            _rounds.CommitEdit(DataGridEditingUnit.Cell,true); _rounds.CommitEdit(DataGridEditingUnit.Row,true);
        }
        private bool HasEdits()
        {
            CommitEditors();
            return _programEdits.Any(e => e.Changed) || _roundEdits.Any(e => e.Changed);
        }
        private async Task LoadAsync(bool discard = false)
        {
            if (_busy) return;
            if (!int.TryParse(_year.Text, out int year) || year < 2000 || year > 9998) { _status.Text = "Năm không hợp lệ."; return; }
            if (!discard && HasEdits() && MessageBox.Show(this,"Bỏ thay đổi chưa lưu để tải lại lịch?", "Xác nhận", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            _busy = true; UpdateButtons();
            try
            {
                using var db = new QcManagmentContext();
                var programs = await db.ExternalPrograms.AsNoTracking().Where(p => p.Year == year || p.Year == year-1 || p.Year == year+1 || p.Rounds.Any(r => r.PlanYear == year || (r.PlanYear == null && r.SubmissionDeadline.HasValue && r.SubmissionDeadline.Value.Year == year))).OrderBy(p=>p.Name).ToListAsync();
                var ids = programs.Select(p=>p.Id).ToList();
                var rounds = await db.ExternalRounds.AsNoTracking().Where(r=>ids.Contains(r.ExternalProgramId)).ToListAsync();
                var roundIds = rounds.Select(r=>r.Id).ToList();
                var runs = await db.ExternalResults.AsNoTracking().Where(r=>r.ExternalRoundId.HasValue && roundIds.Contains(r.ExternalRoundId.Value)).Select(r=>new RunInfo { RoundId = r.ExternalRoundId!.Value, Date = r.DateRun, SavedAt = r.ResultSavedAt, Person = r.RunByUser != null && r.RunByUser.DisplayName != null && r.RunByUser.DisplayName != "" ? r.RunByUser.DisplayName : r.RunBy }).ToListAsync();
                var staff = await db.Users.AsNoTracking().Select(u => u.DisplayName).ToListAsync();
                foreach (var name in staff.Concat(rounds.Select(r => r.SchedulePerformedBy ?? "")).Where(n => !string.IsNullOrWhiteSpace(n)).OrderBy(n => n))
                    if (!_people.Contains(name)) _people.Add(name);
                _programData = programs; _roundData = rounds; _runs = runs;
                _loadedYear = year; _loadedMonth = _month.SelectedItem is int m ? m : DateTime.Today.Month;
                _programEdits = programs.Select(p=>new ProgramEdit(p)).ToList();
                _roundEdits = rounds.OrderBy(r=>programs.First(p=>p.Id==r.ExternalProgramId).Name).ThenBy(r=>r.DisplayName).Select(r=>new RoundEdit(r,programs.First(p=>p.Id==r.ExternalProgramId))).ToList();
                _programs.ItemsSource = _programEdits; _rounds.ItemsSource = _roundEdits;
                BuildTables();
            }
            catch(Exception ex) { _status.Text = "Không tải được lịch: " + ex.Message; }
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
            foreach(var c in new[]{"STT","Chương trình","Đợt","Hạn gửi kết quả","Ngày thực hiện","Người thực hiện","Ngày dự kiến gửi bản phân tích","Ngày gửi thực tế","Ngày nhận bản phân tích","Nhập báo cáo gần nhất","Tiến độ"}) _monthTable.Columns.Add(c);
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
                if(monthlyRounds.Count==0) { _monthTable.Rows.Add(++monthly,Display(p),"—","—","—","—","—","—","—","—","Không có đợt"); continue; }
                foreach(var r in monthlyRounds)
                {
                    var runs=_runs.Where(x=>x.RoundId==r.Id).ToList();
                    _monthlyRoundIds[++monthly] = r.Id;
                    _monthTable.Rows.Add(monthly,Display(p),r.DisplayName,Deadline(r),
                        r.SchedulePerformedAt.HasValue ? Date(r.SchedulePerformedAt) : string.Join("\n",runs.Select(x=>x.Date.Date).Distinct().OrderBy(x=>x).Select(x=>Date(x))),
                        !string.IsNullOrWhiteSpace(r.SchedulePerformedBy) ? r.SchedulePerformedBy : string.Join("\n",runs.Select(x=>x.Person).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct()),
                        Date(r.ExpectedReportDate), Date(r.SubmittedAt), Date(r.ReceivedAt), Date(runs.Select(x=>x.SavedAt).Max() is DateTime saved ? DateTime.SpecifyKind(saved,DateTimeKind.Utc).ToLocalTime() : (DateTime?)null), Progress(r,runs.Count>0));
                }
            }
            _annual.ItemsSource=_yearTable.DefaultView; _monthly.ItemsSource=_monthTable.DefaultView;
            int missing=_roundData.Count(r=>_programData.Any(p=>p.Id==r.ExternalProgramId && p.Year==_loadedYear) && (!r.SubmissionDeadline.HasValue || !MonthOf(r).HasValue));
            _status.Text=$"Năm {_loadedYear} | Tháng {_loadedMonth:00} | {scheduled.Count} đợt có kỳ kế hoạch | {missing} đợt năm này thiếu hạn gửi/kỳ. Điền tại Thiết lập lịch. Ngày/người thực hiện ưu tiên thông tin xác nhận thủ công, nếu trống lấy từ kết quả đã lưu.";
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
            if(HasEdits()) { MessageBox.Show(this,"Vui lòng lưu hoặc tải lại thiết lập lịch trước khi cập nhật thực hiện."); return; }
            var r=_roundData.FirstOrDefault(x=>x.Id==id);
            if(r==null) return;
            var date=new DatePicker { SelectedDate=r.SchedulePerformedAt, Margin=new Thickness(0,4,0,12) };
            var sent=new DatePicker { SelectedDate=r.SubmittedAt, Margin=new Thickness(0,4,0,12), Language=System.Windows.Markup.XmlLanguage.GetLanguage("vi-VN") };
            var received=new DatePicker { SelectedDate=r.ReceivedAt, Margin=new Thickness(0,4,0,12), Language=System.Windows.Markup.XmlLanguage.GetLanguage("vi-VN") };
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
                _busy=false; _year.Text=_loadedYear.ToString(); await LoadAsync(true);
            }
            catch(Exception ex) { _status.Text="Không lưu được thực hiện: "+ex.Message; }
            finally { _busy=false; UpdateButtons(); }
        }
        private static string Display(ExternalProgram p) => string.IsNullOrWhiteSpace(p.ProgramCode) ? p.Name : p.Name+" ("+p.ProgramCode+")";
        private static DateTime? ParseDate(string text)
        {
            if(string.IsNullOrWhiteSpace(text)) return null;
            if(!DateTime.TryParseExact(text.Trim(),new[]{"d/M/yyyy","dd/MM/yyyy","d/MM/yyyy","dd/M/yyyy"},Vi,DateTimeStyles.None,out var d)) throw new FormatException("Ngày phải theo dd/MM/yyyy: "+text);
            return d.Date;
        }
        private static int? ParseInt(string text,int min,int max)
        {
            if(string.IsNullOrWhiteSpace(text)) return null;
            if(!int.TryParse(text,out int i)||i<min||i>max) throw new FormatException("Giá trị năm/tháng không hợp lệ: "+text);
            return i;
        }
        private async Task SaveAsync()
        {
            if(_busy) return; CommitEditors();
            _busy=true; UpdateButtons();
            try
            {
                using var db=new QcManagmentContext();
                foreach(var e in _programEdits.Where(e=>e.Changed))
                {
                    if(e.Code.Trim().Length>100) throw new FormatException("Mã chương trình không quá 100 ký tự: "+e.Name);
                    var p=await db.ExternalPrograms.FindAsync(e.Id) ?? throw new InvalidOperationException("Chương trình đã bị xóa: "+e.Name);
                    p.ProgramCode=string.IsNullOrWhiteSpace(e.Code)?null:e.Code.Trim();
                }
                foreach(var e in _roundEdits.Where(e=>e.Changed))
                {
                    var year=ParseInt(e.Year,2000,9998); var month=ParseInt(e.Month,1,12);
                    if(year.HasValue!=month.HasValue) throw new FormatException("Phải nhập cả năm và tháng kế hoạch: "+e.Program+" / "+e.Code);
                    var deadline=ParseDate(e.Deadline); var expected=ParseDate(e.Expected); var performed=ParseDate(e.Performed);
                    if(e.Person.Trim().Length>500) throw new FormatException("Người thực hiện vượt 500 ký tự: "+e.Code);
                    if(deadline.HasValue && expected.HasValue && expected<deadline) throw new FormatException("Ngày dự kiến bản phân tích trước hạn gửi: "+e.Program+" / "+e.Code);
                    if(e.Note.Trim().Length>250) throw new FormatException("Ghi chú vượt 250 ký tự: "+e.Code);
                    var r=await db.ExternalRounds.FindAsync(e.Id) ?? throw new InvalidOperationException("Đợt đã bị xóa: "+e.Code);
                    r.PlanYear=year; r.PlanMonth=month; r.SubmissionDeadline=deadline; r.ExpectedReportDate=expected; r.PlannedRunNote=string.IsNullOrWhiteSpace(e.Note)?null:e.Note.Trim(); r.SchedulePerformedAt=performed; r.SchedulePerformedBy=string.IsNullOrWhiteSpace(e.Person)?null:e.Person.Trim();
                }
                await db.SaveChangesAsync();
                _busy=false; _year.Text=_loadedYear.ToString(); await LoadAsync(true);
            }
            catch(Exception ex) { _status.Text="Không lưu được lịch: "+ex.Message; }
            finally { _busy=false; UpdateButtons(); }
        }
        private void Print()
        {
            if(_loadedYear==0 || _tabs.SelectedIndex==2) return;
            if(!int.TryParse(_year.Text,out var selectedYear) || selectedYear!=_loadedYear)
            { _status.Text="Hãy tải lịch của năm đã chọn trước khi in."; return; }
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
                    data.Rows.Add(row.ItemArray.Take(keys.Length).Select(value=>(object)(Convert.ToString(value)??"")).ToArray());
                var title=monthly?$"KẾ HOẠCH THEO DÕI THỰC HIỆN NGOẠI KIỂM THÁNG {_loadedMonth:00} NĂM {_loadedYear}":$"LỊCH GỬI KẾT QUẢ NGOẠI KIỂM NĂM {_loadedYear}";
                var viewer=new ExternalScheduleReportWindow(data,monthly,title) { Owner=this };
                viewer.ShowDialog();
            }
            catch(Exception ex) { _status.Text="Không thể mở báo cáo kế hoạch: "+ex.Message; }
        }
        private sealed class RunInfo { public int RoundId {get;set;} public DateTime Date {get;set;} public string? Person {get;set;} public DateTime? SavedAt {get;set;} }
        public sealed class ProgramEdit
        {
            private readonly string _original;
            public int Id {get;} public int Year {get;} public string Name {get;} public string Code {get;set;}
            public bool Changed => Code!=_original;
            public ProgramEdit(ExternalProgram p) { Id=p.Id; Year=p.Year; Name=p.Name; Code=_original=p.ProgramCode??""; }
        }
        public sealed class RoundEdit
        {
            private readonly string _original;
            public int Id {get;} public string Program {get;} public string Code {get;}
            public string Year {get;set;} public string Month {get;set;} public string Deadline {get;set;} public string Expected {get;set;} public string Note {get;set;} public string Performed {get;set;} public string Person {get;set;}
            private string Snapshot => string.Join("\u001f",Year,Month,Deadline,Expected,Note,Performed,Person);
            public bool Changed => Snapshot!=_original;
            public RoundEdit(ExternalRound r,ExternalProgram p) { Id=r.Id; Program=p.Year+" · "+p.Name; Code=r.DisplayName; Year=r.PlanYear?.ToString()??""; Month=r.PlanMonth?.ToString()??""; Deadline=Date(r.SubmissionDeadline); Expected=Date(r.ExpectedReportDate); Note=r.PlannedRunNote??""; Performed=Date(r.SchedulePerformedAt); Person=string.IsNullOrWhiteSpace(r.SchedulePerformedBy)?Roster:r.SchedulePerformedBy; _original=Snapshot; }
        }
    }
}
