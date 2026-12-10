using QC_Management.Models;
using QC_Management.Services;
using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Markup;
using XAct.Library.Settings;

namespace QC_Management.ViewModels
{
    public class ServerConfigViewModel:BaseViewModel
    {
        private string _UserName;
        public string UserName
        {
            get => _UserName;
            set
            {
                _UserName = value;
                OnPropertyChanged();
            }
        }
        private string _PassWord;
        public string PassWord
        {
            get => _PassWord;
            set
            {
                _PassWord = value;
                OnPropertyChanged();
            }
        }
        private string _Server;
        public string Server
        {
            get => _Server;
            set
            {
                _Server = value;
                OnPropertyChanged();
            }
        }
        private string _Database;
        public string Database
        {
            get => _Database;
            set
            {
                _Database = value;
                OnPropertyChanged();
            }
        }

        public ICommand Window_Loaded { get; set; }
        public ICommand okButton_Click { get; set; }
        public ICommand TestConnect_click { get; set; }

        private bool _busy;
        private bool CanConfigure => !AppConfig.HasPinnedConnection || SystemAdministration.IsAdmin;
        private string DraftConnection()
        {
            if (string.IsNullOrWhiteSpace(Server) || string.IsNullOrWhiteSpace(Database) || string.IsNullOrWhiteSpace(UserName))
                throw new InvalidOperationException("Nhập Server, Database và tài khoản SQL.");
            return new SqlConnectionStringBuilder { DataSource = Server.Trim(), InitialCatalog = Database.Trim(),
                UserID = UserName.Trim(), Password = PassWord ?? "", TrustServerCertificate = true,
                ConnectTimeout = 10 }.ConnectionString;
        }

        public ServerConfigViewModel()
        {
            Window_Loaded = new RelayCommand<object>(_ => true, _ =>
            {
                if (!CanConfigure) return;
                AppConfig.ReloadSetting();
                UserName = AppConfig.Username;
                PassWord = AppConfig.Password;
                Database = AppConfig.Database;
                Server = AppConfig.Server;
            });
            TestConnect_click = new RelayCommand<object>(_ => CanConfigure && !_busy, async _ =>
            {
                if (!CanConfigure || _busy) return;
                _busy = true;
                CommandManager.InvalidateRequerySuggested();
                try
                {
                    using var conn = new SqlConnection(DraftConnection());
                    await conn.OpenAsync();
                    MessageBox.Show("Kết nối thành công đến thông tin vừa nhập.", "Kiểm tra kết nối");
                }
                catch (Exception ex) { MessageBox.Show("Không kết nối được: " + ex.Message, "Cảnh báo"); }
                finally { _busy = false; CommandManager.InvalidateRequerySuggested(); }
            });
            okButton_Click = new RelayCommand<Window>(_ => CanConfigure && !_busy, async window =>
            {
                if (!CanConfigure || _busy) return;
                _busy = true;
                CommandManager.InvalidateRequerySuggested();
                try
                {
                    var draft = new SqlConnectionStringBuilder(DraftConnection());
                    using (var conn = new SqlConnection(draft.ConnectionString)) await conn.OpenAsync();
                    if (MessageBox.Show(AppConfig.HasPinnedConnection
                        ? "Lưu cấu hình mới? Cấu hình chỉ có hiệu lực sau khi khởi động lại phần mềm."
                        : "Lưu cấu hình kết nối mới?", "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    if (!CanConfigure) return;
                    var config = System.Configuration.ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.None);
                    void Set(string key, string value)
                    {
                        if (config.AppSettings.Settings[key] == null) config.AppSettings.Settings.Add(key, value);
                        else config.AppSettings.Settings[key].Value = value;
                    }
                    Set("Server", draft.DataSource); Set("Database", draft.InitialCatalog);
                    Set("Username", draft.UserID); Set("Password", AesEncryption.Encrypt(draft.Password));
                    config.Save(ConfigurationSaveMode.Full);
                    System.Configuration.ConfigurationManager.RefreshSection("appSettings");
                    if (AppConfig.HasPinnedConnection)
                    {
                        try { await SystemAdministration.AuditAsync("Server", "Đã lưu cấu hình kết nối cho lần khởi động tiếp theo."); }
                        catch { MessageBox.Show("Đã lưu cấu hình nhưng chưa ghi được nhật ký.", "Cảnh báo"); }
                    }
                    else DataProvider.Ins.DB = new QcManagmentContext();
                    MessageBox.Show(AppConfig.HasPinnedConnection ? "Đã lưu. Khởi động lại phần mềm để áp dụng." : "Đã lưu cấu hình.", "Thông báo");
                    window?.Close();
                }
                catch (Exception ex) { MessageBox.Show("Không thể lưu: " + ex.Message, "Lỗi"); }
                finally { _busy = false; CommandManager.InvalidateRequerySuggested(); }
            });
        }
    }
}
