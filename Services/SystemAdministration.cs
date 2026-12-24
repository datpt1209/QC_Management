using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using QC_Management.Models;

namespace QC_Management.Services
{
    public static class SystemAdministration
    {
        public static readonly string[] BuiltInRules = { "1_3S", "1_2S", "2_2S", "R-4s", "4_1S", "10X" };
        public static bool IsAdmin => UserManager.Instance.CurrentUser?.IsAdmin == true;
        public static void RequireAdmin()
        {
            if (!IsAdmin) throw new UnauthorizedAccessException("Chức năng chỉ dành cho Admin.");
        }
        private static SqlConnection Connection() => new SqlConnection(AppConfig.BuildConnectionString());

        public static async Task<List<string>> GetDefaultRulesAsync()
        {
            try
            {
                using var conn = Connection();
                await conn.OpenAsync();
                using var cmd = new SqlCommand("SELECT SettingValue FROM dbo.QcSystemSettings WHERE SettingKey=N'WestgardDefaults'", conn);
                var value = await cmd.ExecuteScalarAsync() as string;
                var rules = value == null ? null : JsonSerializer.Deserialize<List<string>>(value);
                if (rules != null && rules.Count > 0 && rules.All(r => BuiltInRules.Contains(r)))
                    return rules.Distinct().ToList();
            }
            catch { /* Preserve built-in QC checks if migration/settings are unavailable. */ }
            return BuiltInRules.ToList();
        }

        public static async Task<string> GetSigmaSopAsync()
        {
            using var conn = Connection();
            await conn.OpenAsync();
            using var cmd = new SqlCommand("SELECT SettingValue FROM dbo.QcSystemSettings WHERE SettingKey=N'SigmaSop'", conn);
            return (await cmd.ExecuteScalarAsync() as string)?.Trim() ?? "";
        }

        public static async Task SaveSigmaSopAsync(string value)
        {
            RequireAdmin();
            value = value.Trim();
            if (value.Length > 120) throw new InvalidOperationException("SOP tối đa 120 ký tự.");
            using var conn = Connection();
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);
            using var cmd = new SqlCommand(@"UPDATE dbo.QcSystemSettings SET SettingValue=@value WHERE SettingKey=N'SigmaSop';
IF @@ROWCOUNT=0 INSERT dbo.QcSystemSettings(SettingKey,SettingValue) VALUES(N'SigmaSop',@value);", conn, tx);
            cmd.Parameters.Add("@value", SqlDbType.NVarChar, 120).Value = value;
            await cmd.ExecuteNonQueryAsync();
            await AddAuditAsync(conn, tx, "SigmaSop", value.Length == 0 ? "Bỏ SOP mặc định" : "SOP Sigma mặc định: " + value);
            tx.Commit();
        }

        public static async Task SaveRulesAsync(IEnumerable<string> rules)
        {
            RequireAdmin();
            var list = rules.Distinct().ToList();
            if (list.Count == 0 || list.Any(r => !BuiltInRules.Contains(r)))
                throw new InvalidOperationException("Chọn ít nhất một quy tắc hợp lệ.");
            using var conn = Connection();
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);
            using var cmd = new SqlCommand(@"UPDATE dbo.QcSystemSettings SET SettingValue=@value WHERE SettingKey=N'WestgardDefaults';
IF @@ROWCOUNT=0 INSERT dbo.QcSystemSettings(SettingKey,SettingValue) VALUES(N'WestgardDefaults',@value);", conn, tx);
            cmd.Parameters.Add("@value", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(list);
            await cmd.ExecuteNonQueryAsync();
            await AddAuditAsync(conn, tx, "Westgard", "Cập nhật mặc định: " + string.Join(", ", list));
            tx.Commit();
        }

        private static async Task AddAuditAsync(SqlConnection conn, SqlTransaction? tx, string action, string detail)
        {
            var user = UserManager.Instance.CurrentUser;
            using var cmd = new SqlCommand("INSERT dbo.QcSystemAudit(UserId,UserName,ActionName,Detail) VALUES(@id,@user,@action,@detail)", conn, tx);
            cmd.Parameters.Add("@id", SqlDbType.Int).Value = user.Id;
            cmd.Parameters.Add("@user", SqlDbType.NVarChar, 200).Value = (user.DisplayName ?? user.UserName ?? "").Substring(0, Math.Min(200, (user.DisplayName ?? user.UserName ?? "").Length));
            cmd.Parameters.Add("@action", SqlDbType.NVarChar, 100).Value = action;
            cmd.Parameters.Add("@detail", SqlDbType.NVarChar, -1).Value = detail;
            await cmd.ExecuteNonQueryAsync();
        }
        public static async Task AuditAsync(string action, string detail)
        {
            RequireAdmin();
            using var conn = Connection();
            await conn.OpenAsync();
            await AddAuditAsync(conn, null, action, detail);
        }

        public static async Task<DataTable> ReadAuditAsync()
        {
            RequireAdmin();
            using var conn = Connection();
            await conn.OpenAsync();
            using var cmd = new SqlCommand("SELECT TOP (500) CreatedAt, UserName, ActionName, Detail FROM dbo.QcSystemAudit ORDER BY Id DESC", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            var result = new DataTable();
            result.Load(reader);
            return result;
        }

        public static async Task<string> BackupAsync(string serverDirectory)
        {
            RequireAdmin();
            var dir = (serverDirectory ?? "").Trim();
            if (dir.StartsWith("//") || dir.StartsWith(@"\\") || dir.Contains("..")) throw new ArgumentException("Chỉ sử dụng thư mục cục bộ trên máy SQL Server.");
            if (dir.Length == 0 || !(dir.StartsWith("/") || (dir.Length >= 3 && char.IsLetter(dir[0]) && dir[1] == ':' && (dir[2] == '\\' || dir[2] == '/'))))
                throw new ArgumentException("Nhập đường dẫn thư mục tuyệt đối trên máy SQL Server.");
            using var conn = Connection();
            await conn.OpenAsync();
            var database = conn.Database;
            var safeName = new string(database.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
            var separator = dir.StartsWith("/") ? "/" : "\\";
            var path = dir.TrimEnd('\\', '/') + separator + safeName + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0,8) + ".bak";
            // Require an available audit store before running a backup.
            await AddAuditAsync(conn, null, "Backup", "Bắt đầu sao lưu: " + path);
            try
            {
                using var cmd = new SqlCommand("BACKUP DATABASE [" + database.Replace("]", "]]") + "] TO DISK=@path WITH COPY_ONLY, CHECKSUM, NOINIT", conn);
                cmd.Parameters.Add("@path", SqlDbType.NVarChar, 4000).Value = path;
                cmd.CommandTimeout = 0;
                await cmd.ExecuteNonQueryAsync();
            }
            catch
            {
                try { await AddAuditAsync(conn, null, "Backup", "Sao lưu thất bại: " + path); } catch { }
                throw;
            }
            try
            {
                await AddAuditAsync(conn, null, "Backup", "Sao lưu thành công: " + path);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Đã tạo bản sao lưu tại " + path + " nhưng không ghi được nhật ký: " + ex.Message);
            }
            return path;
        }
    }
}
