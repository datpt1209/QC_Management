using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Data.SqlClient;
using QC_Management.Services;

namespace QC_Management.Views
{
    public partial class SystemSettingsWindow : Window
    {
        private bool _busy;
        private readonly Dictionary<string, System.Windows.Controls.CheckBox> _rules = new();
        public SystemSettingsWindow()
        {
            InitializeComponent();
            foreach (var rule in SystemAdministration.BuiltInRules)
            {
                var box = new System.Windows.Controls.CheckBox { Content = rule, Margin = new Thickness(5) };
                RuleGrid.Children.Add(box);
                _rules[rule] = box;
            }
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (!SystemAdministration.IsAdmin) { Close(); return; }
            var conn = new SqlConnectionStringBuilder(AppConfig.BuildConnectionString());
            ConnectionSummary.Text = $"Máy chủ: {conn.DataSource}\nCơ sở dữ liệu: {conn.InitialCatalog}";
            await RunAsync(async () =>
            {
                var rules = await SystemAdministration.GetDefaultRulesAsync();
                foreach (var pair in _rules) pair.Value.IsChecked = rules.Contains(pair.Key);
                SigmaSop.Text = await SystemAdministration.GetSigmaSopAsync();
                await ReloadAuditAsync();
            });
        }
        private async void SaveSigmaSop_Click(object sender, RoutedEventArgs e)
        {
            await RunAsync(async () =>
            {
                await SystemAdministration.SaveSigmaSopAsync(SigmaSop.Text);
                SigmaSop.Text = SigmaSop.Text.Trim();
                await ReloadAuditAsync();
            });
        }

        private async Task RunAsync(Func<Task> action)
        {
            if (_busy || !SystemAdministration.IsAdmin) return;
            _busy = true;
            Tabs.IsEnabled = false;
            StatusText.Text = "Đang xử lý...";
            try { await action(); StatusText.Text = "Hoàn tất."; }
            catch (Exception ex) { StatusText.Text = "Không thực hiện được: " + ex.Message + " (Kiểm tra quyền SQL và script Database/QcSystemAdministration.sql)."; }
            finally { _busy = false; Tabs.IsEnabled = true; }
        }
        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_busy) e.Cancel = true;
        }
        private void Connection_Click(object sender, RoutedEventArgs e)
        {
            if (!SystemAdministration.IsAdmin || _busy) return;
            new ServerConfig { Owner = this }.ShowDialog();
        }
        private void ResetRules_Click(object sender, RoutedEventArgs e)
        {
            if (!SystemAdministration.IsAdmin || _busy) return;
            foreach (var pair in _rules) pair.Value.IsChecked = true;
        }
        private async void SaveRules_Click(object sender, RoutedEventArgs e)
        {
            if (!SystemAdministration.IsAdmin || _busy) return;
            var rules = _rules.Where(x => x.Value.IsChecked == true).Select(x => x.Key).ToList();
            if (rules.Count == 0) { StatusText.Text = "Chọn ít nhất một quy tắc."; return; }
            if (MessageBox.Show("Lưu quy tắc mặc định mới cho các xét nghiệm chưa có cấu hình riêng?", "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            await RunAsync(async () => { await SystemAdministration.SaveRulesAsync(rules); await ReloadAuditAsync(); });
        }
        private async void Backup_Click(object sender, RoutedEventArgs e)
        {
            if (!SystemAdministration.IsAdmin || _busy) return;
            var directory = BackupDirectory.Text.Trim();
            if (MessageBox.Show("Tạo bản sao lưu SQL Server vào thư mục đã nhập?", "Xác nhận sao lưu", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            BackupResult.Text = "";
            await RunAsync(async () =>
            {
                var path = await SystemAdministration.BackupAsync(directory);
                BackupResult.Text = "Đã tạo bản sao lưu: " + path;
                await ReloadAuditAsync();
            });
        }
        private async void RefreshAudit_Click(object sender, RoutedEventArgs e) => await RunAsync(ReloadAuditAsync);
        private async Task ReloadAuditAsync() => AuditGrid.ItemsSource = (await SystemAdministration.ReadAuditAsync()).DefaultView;
    }
}
