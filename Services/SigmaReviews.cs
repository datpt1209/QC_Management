using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using QC_Management.Views;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text.Json;

namespace QC_Management
{
    public partial class QcManagmentContext
    {
        public DbSet<SigmaReview> SigmaReviews => Set<SigmaReview>();
    }

    public enum ReviewStage { Draft, Pending, Approved, Returned }

    public sealed record SigmaSnapshot(List<SigmaReportItem> Rows, List<SigmaReportWindow.Plan> Plans,
        string Notes, string Strategy, string Conclusion)
    {
        public string TeaReference { get; init; } = "";
        public string SopReference { get; init; } = "";
    }

    [Table("SigmaReview", Schema = "dbo")]
    public sealed class SigmaReview
    {
        public int Id { get; set; }
        public Guid FileId { get; set; }
        public int StepNo { get; set; }
        public int Revision { get; set; }
        public ReviewStage State { get; set; }
        public int AuthorId { get; set; }
        public string Author { get; set; } = "";
        public int ActorId { get; set; }
        public string Actor { get; set; } = "";
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public DateTime RecordedAt { get; set; }
        public string Device { get; set; } = "";
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public string Scope { get; set; } = "";
        public string Reason { get; set; } = "";
        public string Payload { get; set; } = "";

        [NotMapped] public string Code => $"SS-{FileId.ToString("N")[..12].ToUpperInvariant()} / v{Revision}";
        [NotMapped] public string Period => $"{PeriodStart:dd/MM/yyyy} – {PeriodEnd:dd/MM/yyyy}";
        [NotMapped] public string Time => DateTime.SpecifyKind(RecordedAt, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        [NotMapped] public bool Historical { get; set; }
        [NotMapped] public string ArchiveStatus => Historical ? $"{Status} · Lịch sử" : Status;
        public bool IsAuthor(int userId) => userId > 0 && AuthorId == userId;
        [NotMapped] public string Status => State switch
        {
            ReviewStage.Draft => "Bản nháp", ReviewStage.Pending => "Chờ duyệt",
            ReviewStage.Approved => "Đã duyệt", _ => "Yêu cầu sửa"
        };
        [NotMapped] public string Operation => State switch
        {
            ReviewStage.Draft => "Lưu", ReviewStage.Pending => "Gửi",
            ReviewStage.Approved => "Phê duyệt", _ => "Trả lại"
        };
        [NotMapped] public string Stamp => $"{Code} · {Status} · Người lập {Author} · {Operation} bởi {Actor} ({Time})" +
            (Reason.Length > 0 ? $" · {Reason}" : "");
    }

    internal static class SigmaReviews
    {
        public static bool Manager(string? role) =>
            string.Equals(role?.Trim(), "Quản lý", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(role?.Trim(), "Admin", StringComparison.OrdinalIgnoreCase);

        public static List<SigmaReview> List(bool history)
        {
            using var db = new QcManagmentContext();
            var query = db.SigmaReviews.AsNoTracking();
            if (!history) query = query.Where(x => !db.SigmaReviews.Any(y => y.FileId == x.FileId && y.StepNo > x.StepNo));
            var rows = query.OrderByDescending(x => x.Id).Select(x => new SigmaReview
            {
                Id = x.Id, FileId = x.FileId, Revision = x.Revision, State = x.State,
                StepNo = x.StepNo, AuthorId = x.AuthorId, Author = x.Author, Actor = x.Actor, RecordedAt = x.RecordedAt, Device = x.Device,
                PeriodStart = x.PeriodStart, PeriodEnd = x.PeriodEnd, Scope = x.Scope, Reason = x.Reason
            }).ToList();
            if (history)
            {
                var latest = rows.GroupBy(r => r.FileId).ToDictionary(g => g.Key, g => g.Max(x => x.StepNo));
                foreach (var row in rows) row.Historical = row.StepNo != latest[row.FileId];
            }
            return rows;
        }

        public static (SigmaReview Row, bool Latest) Read(int id)
        {
            using var db = new QcManagmentContext();
            var row = db.SigmaReviews.AsNoTracking().Single(x => x.Id == id);
            return (row, !db.SigmaReviews.Any(x => x.FileId == row.FileId && x.StepNo > row.StepNo));
        }

        public static SigmaReview Append(SigmaReview? previous, ReviewStage target, SigmaSnapshot snapshot,
            string device, DateTime start, DateTime end, string reason)
        {
            using var db = new QcManagmentContext();
            int userId = UserManager.Instance.CurrentUser.Id;
            if (userId <= 0) throw new InvalidOperationException("Vui lòng đăng nhập lại.");
            var user = db.Users.AsNoTracking().Where(u => u.Id == userId)
                .Select(u => new { u.DisplayName, Role = u.RoleNavigation.DisplayName }).SingleOrDefault()
                ?? throw new InvalidOperationException("Vui lòng đăng nhập lại.");
            var last = previous == null ? null : db.SigmaReviews.AsNoTracking()
                .Where(x => x.FileId == previous.FileId).OrderByDescending(x => x.StepNo).FirstOrDefault();
            if (previous != null && last?.Id != previous.Id)
                throw new InvalidOperationException("Hồ sơ đã thay đổi. Mở lại bản mới nhất.");
            bool decision = target is ReviewStage.Approved or ReviewStage.Returned;
            if (decision)
            {
                if (last?.State != ReviewStage.Pending || !Manager(user.Role))
                    throw new InvalidOperationException("Chỉ Quản lý hoặc Admin được xử lý hồ sơ chờ duyệt.");
                if (target == ReviewStage.Returned && string.IsNullOrWhiteSpace(reason))
                    throw new InvalidOperationException("Nhập lý do yêu cầu sửa.");
            }
            else
            {
                if (last != null && (!last.IsAuthor(userId) || last.State == ReviewStage.Pending))
                    throw new InvalidOperationException("Chỉ người lập được sửa hồ sơ ngoài trạng thái chờ duyệt.");
                if (target == ReviewStage.Pending && string.IsNullOrWhiteSpace(snapshot.Conclusion))
                    throw new InvalidOperationException("Hãy nhập kết luận trước khi gửi duyệt.");
            }
            string payload = decision ? last!.Payload : JsonSerializer.Serialize(snapshot);
            bool same = last != null && last.Payload == payload;
            if (same && last!.State == ReviewStage.Draft && target == ReviewStage.Draft) return last;
            int revision = last == null ? 1 : last.Revision +
                (decision || (same && last.State == ReviewStage.Draft) ? 0 : 1);
            var row = new SigmaReview
            {
                FileId = last?.FileId ?? Guid.NewGuid(), StepNo = (last?.StepNo ?? 0) + 1,
                Revision = revision, State = target, ActorId = userId, Actor = user.DisplayName,
                AuthorId = last?.AuthorId ?? userId, Author = last?.Author ?? user.DisplayName,
                Device = last?.Device ?? device, PeriodStart = last?.PeriodStart ?? start.Date,
                PeriodEnd = last?.PeriodEnd ?? end.Date, Scope = last?.Scope ?? snapshot.Rows.First().Scope,
                Reason = reason.Trim(), Payload = payload
            };
            // Unique (FileId, StepNo) rejects two simultaneous changes to the same version.
            db.SigmaReviews.Add(row);
            db.SaveChanges();
            return row;
        }

        public static string Error(Exception error) => error.GetBaseException() is Microsoft.Data.SqlClient.SqlException sql
            ? sql.Number switch
            {
                208 => "Chưa có bảng hồ sơ. Chạy Database/SigmaReview.sql trên cơ sở dữ liệu QC.",
                2601 or 2627 => "Hồ sơ đã thay đổi. Mở lại bản mới nhất.",
                _ => $"Không thể truy cập hồ sơ (SQL {sql.Number}). Kiểm tra kết nối và quyền truy cập."
            } : error.Message;
    }
}
