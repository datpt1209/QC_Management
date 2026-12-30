using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using QC_Management.Services;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Linq;
using System.Text.Json;

namespace QC_Management
{
    public partial class QcManagmentContext
    {
        public DbSet<LotVerificationRecord> LotVerificationRecords => Set<LotVerificationRecord>();
    }

    public enum LotVerificationStage { Draft, Pending, Approved, Returned, Applied }

    public sealed record LotVerificationScope(int DetailId, int ControlId, int DeviceId, int TestId, int LevelId,
        string Lot, string DetailLot, string Device, string Test, string Level, string Unit, DateTime ProductionDate, DateTime ExpirationDate,
        double? ManufacturerMean, double? ManufacturerSd, double? LabMean, double? LabSd,
        double? CurrentMean, double? CurrentSd, DateTime? RangeUpdatedAt)
    {
        public string Label => $"{Lot} · {Device} · {Test} · {Level}";
    }

    public sealed record LotVerificationSnapshot(LotVerificationScope Scope, List<LotObservation> Observations,
        int? MinimumCount, int? MinimumDays, double? MaximumCv, string Sop, string Conclusion,
        string Method = "", double? ManufacturerLow = null, double? ManufacturerHigh = null, string ManufacturerReference = "",
        double? ProposedMean = null, double? ProposedSd = null, string RangeRationale = "",
        string Approach = "", double? HistoricalCv = null, double? HistoricalSd = null)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public LotStatistics Statistics => LotVerificationMath.Calculate(Observations);
        [System.Text.Json.Serialization.JsonIgnore]
        public bool MeetsCriteria => LotVerificationMath.MeetsCriteria(Statistics, MinimumCount, MinimumDays, MaximumCv);
    }

    [Table("LotVerificationRecord", Schema = "dbo")]
    public sealed class LotVerificationRecord
    {
        public int Id { get; set; }
        public Guid FileId { get; set; }
        public int StepNo { get; set; }
        public int DetailId { get; set; }
        public LotVerificationStage State { get; set; }
        public int AuthorId { get; set; }
        public string Author { get; set; } = "";
        public int ActorId { get; set; }
        public string Actor { get; set; } = "";
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public DateTime RecordedAt { get; set; }
        public string Reason { get; set; } = "";
        public string Payload { get; set; } = "";

        [NotMapped] public string Code => $"LOT-{FileId.ToString("N")[..8].ToUpperInvariant()} / {StepNo}";
        [NotMapped] public string Status => State switch
        {
            LotVerificationStage.Draft => "Bản nháp",
            LotVerificationStage.Pending => "Chờ duyệt",
            LotVerificationStage.Approved => "Đã duyệt",
            LotVerificationStage.Returned => "Yêu cầu sửa",
            LotVerificationStage.Applied => "Đã áp dụng",
            _ => "Không xác định"
        };
        [NotMapped] public string Time => DateTime.SpecifyKind(RecordedAt, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        [NotMapped] public bool Historical { get; set; }
        [NotMapped] public string HistoryStatus => Historical ? $"{Status} · Lịch sử" : Status;
        public LotVerificationSnapshot Snapshot() => JsonSerializer.Deserialize<LotVerificationSnapshot>(Payload)
            ?? throw new InvalidOperationException("Không đọc được hồ sơ xác nhận.");
    }

    internal static class LotVerificationService
    {
        internal static (int Id, string Name, bool Manager) Actor(QcManagmentContext db)
        {
            int id = UserManager.Instance.CurrentUser?.Id ?? 0;
            if (id <= 0) throw new InvalidOperationException("Vui lòng đăng nhập lại.");
            var user = db.Users.AsNoTracking().Where(u => u.Id == id)
                .Select(u => new { u.DisplayName, Role = u.RoleNavigation.DisplayName }).SingleOrDefault()
                ?? throw new InvalidOperationException("Vui lòng đăng nhập lại.");
            return (id, user.DisplayName, SigmaReviews.Manager(user.Role));
        }

        public static bool IsManager()
        {
            using var db = new QcManagmentContext();
            return Actor(db).Manager;
        }

        internal static LotVerificationScope Scope(QcManagmentContext db, int detailId)
        {
            var d = db.ControlInfoDetails.AsNoTracking()
                .Include(x => x.IdControlInfoNavigation).Include(x => x.IdDeviceNavigation)
                .Include(x => x.IdTestNavigation).ThenInclude(t => t.IdUnitTableNavigation).Include(x => x.IdLevelNavigation)
                .SingleOrDefault(x => x.Id == detailId)
                ?? throw new InvalidOperationException("Range không còn tồn tại.");
            return ScopeFromDetail(d);
        }

        internal static LotVerificationScope ScopeFromDetail(ControlInfoDetail d)
        {
            if (d.IdTestNavigation.TestType != 2 || d.IdDevice == null || d.IdDeviceNavigation == null)
                throw new InvalidOperationException("Chỉ áp dụng cho range định lượng đã gán thiết bị.");
            return new LotVerificationScope(d.Id, d.IdControlInfo, d.IdDevice.Value, d.IdTest, d.IdLevel,
                d.IdControlInfoNavigation.Lot, d.Lot ?? "", d.IdDeviceNavigation.Name, d.IdTestNavigation.Name,
                d.IdLevelNavigation.Name, d.IdTestNavigation.IdUnitTableNavigation?.Name ?? "", d.IdControlInfoNavigation.ProductionDate.Date,
                d.IdControlInfoNavigation.ExpirationDate.Date, d.MeanNsx, d.SdNsx,
                d.MeanApp, d.SdApp, d.CurMean, d.CurSd, d.MeanSdUpdatedAt);
        }

        public static LotVerificationScope ReadScope(int detailId)
        {
            using var db = new QcManagmentContext();
            return Scope(db, detailId);
        }

        public static List<LotObservation> ImportResults(LotVerificationScope s, DateTime start, DateTime end)
        {
            if (start.Date > end.Date || end.Date > DateTime.Today ||
                start.Date < s.ProductionDate || end.Date > s.ExpirationDate)
                throw new InvalidOperationException("Ngày lấy dữ liệu phải trong thời hạn LOT, không ở tương lai.");
            using var db = new QcManagmentContext();
            // Exact control range AND exact device/test/level: never mix results from another LOT.
            DateTime last = end.Date.AddDays(1);
            var result = db.Results.AsNoTracking().Where(r => r.IdControlDetail == s.DetailId &&
                r.IdDevice == s.DeviceId && r.IdTest == s.TestId && r.IdLevel == s.LevelId &&
                r.Result1.HasValue && r.DateRun >= start.Date && r.DateRun < last)
                .OrderBy(r => r.DateRun).ThenBy(r => r.Id)
                .Select(r => new { r.Id, r.DateRun, r.Result1, r.IsExclude }).ToList();
            return result.Select(r => new LotObservation(r.DateRun.Date, r.Result1!.Value,
                r.Id, r.IsExclude == true, r.IsExclude == true ? "Đã loại trừ trong nội kiểm" : "")).ToList();
        }

        public static List<LotVerificationRecord> List(int detailId)
        {
            using var db = new QcManagmentContext();
            var records = db.LotVerificationRecords.AsNoTracking().Where(x => x.DetailId == detailId)
                .OrderByDescending(x => x.Id).ToList();
            foreach (var group in records.GroupBy(x => x.FileId))
            {
                int latest = group.Max(x => x.StepNo);
                foreach (var r in group) r.Historical = r.StepNo != latest;
            }
            return records;
        }

        // Latest approved/applied snapshot per range for the selected device and parent LOT.
        // Draft/pending/returned steps and obsolete versions are not included in summary printing.
        public static List<LotVerificationRecord> Summary(LotVerificationScope scope)
        {
            using var db = new QcManagmentContext();
            var rows = db.LotVerificationRecords.AsNoTracking()
                .Where(r => db.ControlInfoDetails.Any(d => d.Id == r.DetailId &&
                    d.IdControlInfo == scope.ControlId && d.IdDevice == scope.DeviceId) &&
                    (r.State == LotVerificationStage.Approved || r.State == LotVerificationStage.Applied) &&
                    !db.LotVerificationRecords.Any(x => x.FileId == r.FileId && x.StepNo > r.StepNo))
                .OrderByDescending(r => r.Id).ToList();
            return rows.Where(r => r.Snapshot().Scope.ControlId == scope.ControlId &&
                    r.Snapshot().Scope.DeviceId == scope.DeviceId && r.Snapshot().Scope.Lot == scope.Lot)
                .GroupBy(r => r.DetailId).Select(g => g.First())
                .OrderBy(r => r.Snapshot().Scope.Level).ThenBy(r => r.Snapshot().Scope.Test).ToList();
        }

        internal static void Validate(QcManagmentContext db, LotVerificationSnapshot s, bool submit)
        {
            if (s.Observations.Count > 5000) throw new InvalidOperationException("Tối đa 5.000 điểm mỗi hồ sơ.");
            foreach (var p in s.Observations)
            {
                if (!double.IsFinite(p.Value) || p.Date.Date < s.Scope.ProductionDate || p.Date.Date > s.Scope.ExpirationDate ||
                    p.Date.Date > DateTime.Today)
                    throw new InvalidOperationException("Mỗi điểm cần có giá trị hữu hạn và ngày chạy hợp lệ trong thời hạn LOT.");
                if (p.Excluded && string.IsNullOrWhiteSpace(p.ExclusionReason))
                    throw new InvalidOperationException("Nhập lý do cho tất cả điểm bị loại trừ.");
            }
            if (s.MinimumCount.HasValue && s.MinimumCount.Value < 2 ||
                s.MinimumDays.HasValue && s.MinimumDays.Value < 1 ||
                s.MaximumCv.HasValue && (!double.IsFinite(s.MaximumCv.Value) || s.MaximumCv.Value <= 0))
                throw new InvalidOperationException("Tiêu chí SOP không hợp lệ (n ≥ 2, số ngày ≥ 1, CV tối đa > 0).");
            _ = s.Statistics;
            if ((s.ManufacturerLow.HasValue != s.ManufacturerHigh.HasValue) ||
                (s.ManufacturerLow.HasValue && (!double.IsFinite(s.ManufacturerLow.Value) ||
                 !double.IsFinite(s.ManufacturerHigh!.Value) || s.ManufacturerLow.Value >= s.ManufacturerHigh.Value ||
                 !double.IsFinite(s.ManufacturerHigh.Value - s.ManufacturerLow.Value))))
                throw new InvalidOperationException("Nhập đủ hai giới hạn NSX hợp lệ (thấp < cao).");
            if (s.ProposedMean.HasValue && !double.IsFinite(s.ProposedMean.Value) ||
                s.ProposedSd.HasValue && (!double.IsFinite(s.ProposedSd.Value) || s.ProposedSd.Value <= 0) ||
                (s.ProposedMean.HasValue && s.ProposedSd.HasValue &&
                 (!double.IsFinite(s.ProposedMean.Value - 2 * s.ProposedSd.Value) ||
                  !double.IsFinite(s.ProposedMean.Value + 2 * s.ProposedSd.Value) ||
                  !double.IsFinite(4 * s.ProposedSd.Value))))
                throw new InvalidOperationException("Mean/SD đề xuất hoặc giới hạn ±2SD không hợp lệ.");
            if (s.HistoricalCv.HasValue && (!double.IsFinite(s.HistoricalCv.Value) || s.HistoricalCv.Value <= 0) ||
                s.HistoricalSd.HasValue && (!double.IsFinite(s.HistoricalSd.Value) || s.HistoricalSd.Value <= 0))
                throw new InvalidOperationException("CV/SD lịch sử phải là số dương hữu hạn.");
            if (submit)
            {
                if (string.IsNullOrWhiteSpace(s.Sop) || !s.MinimumCount.HasValue || !s.MinimumDays.HasValue)
                    throw new InvalidOperationException("Nhập SOP, số điểm và số ngày tối thiểu.");
                if (string.IsNullOrWhiteSpace(s.Method))
                    throw new InvalidOperationException("Nhập phương pháp xét nghiệm.");
                if (s.Observations.Count == 0)
                    throw new InvalidOperationException("Chưa có dữ liệu QC thực tế.");
                if (!s.ProposedMean.HasValue || !s.ProposedSd.HasValue || string.IsNullOrWhiteSpace(s.Approach))
                    throw new InvalidOperationException("Chọn phương pháp áp dụng và tính hoặc nhập Mean/SD đề xuất.");
                if (string.IsNullOrWhiteSpace(s.Conclusion) || string.IsNullOrWhiteSpace(s.RangeRationale) ||
                    string.IsNullOrWhiteSpace(s.ManufacturerReference))
                    throw new InvalidOperationException("Bổ sung nhận xét, căn cứ chọn giới hạn hoặc nguồn NSX nếu chưa có.");
            }
            if (submit && s.Approach == "CV dài hạn" && !s.HistoricalCv.HasValue)
                throw new InvalidOperationException("Nhập CV dài hạn và căn cứ lựa chọn.");
            if (submit && s.Approach == "SD lịch sử" && !s.HistoricalSd.HasValue)
                throw new InvalidOperationException("Nhập SD lịch sử và căn cứ lựa chọn.");
            if (submit && !LotVerificationMath.ProposalMatches(s.Approach, s.Statistics,
                s.ProposedMean, s.ProposedSd, s.HistoricalCv, s.HistoricalSd))
                throw new InvalidOperationException("Mean/SD đề xuất không khớp phương án đã chọn. Tính lại đề xuất; nếu sử dụng giá trị khác hoặc làm tròn có chủ đích, chọn Khác (giải trình) và ghi căn cứ.");

            var imported = s.Observations.Where(p => p.ResultId.HasValue).ToList();
            if (imported.Select(p => p.ResultId).Distinct().Count() != imported.Count)
                throw new InvalidOperationException("Có kết quả nội kiểm nhập trùng.");
            // Never permit edited or re-labelled source results in a snapshot.
            foreach (var chunk in imported.Chunk(500))
            {
                var ids = chunk.Select(p => p.ResultId!.Value).ToArray();
                var originals = db.Results.AsNoTracking().Where(r => ids.Contains(r.Id) &&
                    r.IdControlDetail == s.Scope.DetailId && r.IdDevice == s.Scope.DeviceId &&
                    r.IdTest == s.Scope.TestId && r.IdLevel == s.Scope.LevelId)
                    .Select(r => new { r.Id, r.Result1, r.DateRun, r.IsExclude }).ToDictionary(r => r.Id);
                foreach (var p in chunk)
                {
                    if (!originals.TryGetValue(p.ResultId!.Value, out var source) || source.Result1 != p.Value ||
                        source.DateRun.Date != p.Date.Date || (source.IsExclude == true && !p.Excluded))
                        throw new InvalidOperationException("Dữ liệu IQC nguồn đã thay đổi hoặc không đúng range. Hãy lấy lại dữ liệu.");
                }
            }
        }

        public static LotVerificationRecord Save(int detailId, LotVerificationRecord? previous,
            LotVerificationStage target, LotVerificationSnapshot? draft, string reason = "")
        {
            using var db = new QcManagmentContext();
            using var tx = db.Database.BeginTransaction(IsolationLevel.Serializable);
            var actor = Actor(db);
            var last = previous == null ? null : db.LotVerificationRecords.AsNoTracking()
                .Where(x => x.FileId == previous.FileId && x.DetailId == detailId)
                .OrderByDescending(x => x.StepNo).FirstOrDefault();
            if (previous != null && last?.Id != previous.Id)
                throw new InvalidOperationException("Hồ sơ đã thay đổi. Hãy làm mới và mở bản mới nhất.");

            LotVerificationSnapshot data;
            if (target is LotVerificationStage.Draft or LotVerificationStage.Pending)
            {
                if (last != null && (last.AuthorId != actor.Id ||
                    last.State is not (LotVerificationStage.Draft or LotVerificationStage.Returned)))
                    throw new InvalidOperationException("Chỉ người lập được sửa bản nháp hoặc hồ sơ yêu cầu sửa.");
                data = draft ?? throw new InvalidOperationException("Thiếu dữ liệu hồ sơ.");
                if (data.Scope.DetailId != detailId || data.Scope != Scope(db, detailId))
                    throw new InvalidOperationException("Thông tin range đã thay đổi. Hãy tạo hồ sơ mới từ range hiện tại.");
                Validate(db, data, target == LotVerificationStage.Pending);
            }
            else
            {
                if (!actor.Manager || last == null)
                    throw new InvalidOperationException("Chỉ Quản lý hoặc Admin được duyệt, trả lại và áp dụng.");
                if ((target == LotVerificationStage.Applied && last.State != LotVerificationStage.Approved) ||
                    ((target is LotVerificationStage.Approved or LotVerificationStage.Returned) && last.State != LotVerificationStage.Pending))
                    throw new InvalidOperationException("Trạng thái hồ sơ không cho phép thao tác này.");
                data = last.Snapshot(); // Freeze exactly the submitted snapshot.
                if (target == LotVerificationStage.Returned)
                {
                    if (string.IsNullOrWhiteSpace(reason))
                        throw new InvalidOperationException("Nhập lý do yêu cầu sửa.");
                }
                else
                {
                    if (data.Scope != Scope(db, detailId))
                        throw new InvalidOperationException("Thông tin range đã thay đổi kể từ lúc lập. Không thể duyệt hoặc áp dụng.");
                    Validate(db, data, true);
                    if (!data.MeetsCriteria)
                        throw new InvalidOperationException("Kết quả chưa đạt tiêu chí SOP đã nhập hoặc SD không hợp lệ.");
                    if (target == LotVerificationStage.Applied)
                    {
                        if (data.Scope.ExpirationDate < DateTime.Today)
                            throw new InvalidOperationException("Không áp dụng range cho LOT đã hết hạn.");
                        var detail = db.ControlInfoDetails.Single(x => x.Id == detailId);
                        detail.MeanApp = detail.CurMean = data.ProposedMean!.Value;
                        detail.SdApp = detail.CurSd = data.ProposedSd!.Value;
                        detail.MeanSdUpdatedAt = DateTime.UtcNow;
                        // Do not write Result, Z-score, error records or LOT activation flags.
                    }
                }
            }
            var record = new LotVerificationRecord
            {
                DetailId = detailId, FileId = last?.FileId ?? Guid.NewGuid(), StepNo = (last?.StepNo ?? 0) + 1,
                State = target, AuthorId = last?.AuthorId ?? actor.Id, Author = last?.Author ?? actor.Name,
                ActorId = actor.Id, Actor = actor.Name, Reason = reason.Trim(), Payload = JsonSerializer.Serialize(data)
            };
            db.LotVerificationRecords.Add(record);
            db.SaveChanges();
            tx.Commit();
            return record;
        }

        public static string Error(Exception error) => error.GetBaseException() is Microsoft.Data.SqlClient.SqlException sql
            ? sql.Number switch
            {
                208 => "Chưa có bảng hồ sơ. Chạy Database/LotVerification.sql trên cơ sở dữ liệu QC.",
                2601 or 2627 or 1205 => "Hồ sơ có thay đổi đồng thời. Hãy làm mới rồi thử lại.",
                _ => $"Không thể truy cập hồ sơ (SQL {sql.Number}). Kiểm tra kết nối và quyền truy cập."
            } : error.Message;
    }
}
