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
        public DbSet<LotVerificationBatch> LotVerificationBatches => Set<LotVerificationBatch>();
        public DbSet<QcAnalyticalMethod> QcAnalyticalMethods => Set<QcAnalyticalMethod>();
    }

    [Table("QcAnalyticalMethod", Schema = "dbo")]
    public sealed class QcAnalyticalMethod
    {
        public int Id { get; set; }
        public int DeviceId { get; set; }
        public int TestId { get; set; }
        public string Method { get; set; } = "";
        public int UpdatedById { get; set; }
        public string UpdatedBy { get; set; } = "";
        public DateTime UpdatedAt { get; set; }
    }

    public sealed record LotRangeCandidate(LotVerificationScope Scope, LotDataCoverage Coverage);

    public sealed record LotBatchLine(LotVerificationSnapshot Verification, bool Accept, string NotAppliedReason);
    public sealed record LotBatchSnapshot(int DeviceId, string DeviceName, string Title, DateTime BatchDate,
        string Sop, int? MinimumCount, int? MinimumDays, double? MaximumCv, string CommonApproach,
        string CommonRationale, string ManufacturerReference, string Conclusion, List<LotBatchLine> Lines);

    [Table("LotVerificationBatch", Schema = "dbo")]
    public sealed class LotVerificationBatch
    {
        public int Id { get; set; }
        public Guid FileId { get; set; }
        public int StepNo { get; set; }
        public int DeviceId { get; set; }
        public string Title { get; set; } = "";
        public DateTime BatchDate { get; set; }
        public LotVerificationStage State { get; set; }
        public int AuthorId { get; set; }
        public string Author { get; set; } = "";
        public int ActorId { get; set; }
        public string Actor { get; set; } = "";
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public DateTime RecordedAt { get; set; }
        public string Reason { get; set; } = "";
        public string Payload { get; set; } = "";
        [NotMapped] public bool Historical { get; set; }
        [NotMapped] public string Code => $"QC-{FileId.ToString("N")[..8].ToUpperInvariant()} / {StepNo}";
        [NotMapped] public string Status => State switch
        {
            LotVerificationStage.Draft => "Bản nháp",
            LotVerificationStage.Pending => "Chờ duyệt",
            LotVerificationStage.Approved => "Đã duyệt",
            LotVerificationStage.Returned => "Yêu cầu bổ sung",
            LotVerificationStage.Applied => "Đã áp dụng",
            _ => "Không xác định"
        };
        [NotMapped] public string Time => DateTime.SpecifyKind(RecordedAt, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        [NotMapped] public string Label => $"{BatchDate:dd/MM/yyyy} · {Title} · {Status}" + (Historical ? " · Lịch sử" : "");
        public LotBatchSnapshot Snapshot() => JsonSerializer.Deserialize<LotBatchSnapshot>(Payload) ??
            throw new InvalidOperationException("Không đọc được hồ sơ.");
    }

    public sealed class AnalyticalMethodRow
    {
        public int TestId { get; set; }
        public string Test { get; set; } = "";
        public string Unit { get; set; } = "";
        public string Method { get; set; } = "";
        public string PreviousMethod { get; set; } = "";
        public string UpdatedBy { get; set; } = "";
    }

    internal static class LotVerificationBatchService
    {
        public static readonly string[] Approaches = { "Thực nghiệm LOT mới", "CV dài hạn", "SD lịch sử",
            "NSX / peer group", "Khác (giải trình)" };

        public static List<Device> Devices()
        {
            using var db = new QcManagmentContext();
            return db.Devices.AsNoTracking().OrderBy(d => d.DeviceStatus == Device.Active ? 0 : 1)
                .ThenBy(d => d.Name).ToList();
        }

        public static List<LotRangeCandidate> AvailableRanges(int deviceId, DateTime start, DateTime end,
            int minimumCount, int minimumDays, IReadOnlyCollection<int>? excludedIds=null)
        {
            if(minimumCount<2||minimumDays<1)
                throw new InvalidOperationException("Số điểm tối thiểu từ 2 và số ngày tối thiểu từ 1.");
            if(start.Date>end.Date||end.Date>DateTime.Today)
                throw new InvalidOperationException("Khoảng ngày không hợp lệ hoặc ở tương lai.");
            using var db = new QcManagmentContext();
            DateTime today=DateTime.Today;
            var details = db.ControlInfoDetails.AsNoTracking()
                .Include(d=>d.IdControlInfoNavigation).Include(d=>d.IdDeviceNavigation)
                .Include(d=>d.IdTestNavigation).ThenInclude(t=>t.IdUnitTableNavigation).Include(d=>d.IdLevelNavigation)
                .Where(d => d.IdDevice == deviceId && d.IdTestNavigation.TestType == 2 &&
                    d.Status == true && d.IdControlInfoNavigation.Status &&
                    d.IdControlInfoNavigation.ExpirationDate >= today && d.IdControlInfoNavigation.ProductionDate.Date <= today)
                .ToList();
            var scopes=details.Where(d=>excludedIds==null||!excludedIds.Contains(d.Id))
                .Select(LotVerificationService.ScopeFromDetail).ToList();
            // Use the very same import path/period as the dossier to count unique
            // days and valid, non-excluded points of each exact range ID.
            var data=Import(scopes,start,end);
            return scopes.Select(s=>new LotRangeCandidate(s,LotVerificationMath.Coverage(data[s.DetailId])))
                .Where(c=>c.Coverage.Meets(minimumCount,minimumDays))
                .OrderBy(c=>c.Scope.Test,StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(c=>c.Scope.Lot,StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(c=>c.Scope.Level,StringComparer.CurrentCultureIgnoreCase).ThenBy(c=>c.Scope.DetailId).ToList();
        }

        public static Dictionary<int,string> Methods(int deviceId)
        {
            using var db = new QcManagmentContext();
            return db.QcAnalyticalMethods.AsNoTracking().Where(m => m.DeviceId == deviceId)
                .ToDictionary(m => m.TestId, m => m.Method);
        }

        public static List<AnalyticalMethodRow> MethodRows(int deviceId)
        {
            using var db = new QcManagmentContext();
            var testIds = db.DeviceTests.AsNoTracking().Where(d => d.IdDevice == deviceId).Select(d => d.IdTest)
                .Union(db.ControlInfoDetails.AsNoTracking().Where(d => d.IdDevice == deviceId).Select(d => d.IdTest));
            var tests = db.Tests.AsNoTracking().Where(t => testIds.Contains(t.Id))
                .OrderBy(t => t.Name).Select(t => new { t.Id, t.Name, Unit = t.IdUnitTableNavigation.Name }).ToList();
            var methods = db.QcAnalyticalMethods.AsNoTracking().Where(m => m.DeviceId == deviceId).ToDictionary(m => m.TestId);
            return tests.Select(t => {
                methods.TryGetValue(t.Id, out var method);
                return new AnalyticalMethodRow { TestId=t.Id, Test=t.Name, Unit=t.Unit, Method=method?.Method ?? "",
                    PreviousMethod=method?.Method ?? "", UpdatedBy=method?.UpdatedBy ?? "" };
            }).ToList();
        }

        public static void SaveMethods(int deviceId, IEnumerable<AnalyticalMethodRow> rows)
        {
            using var db = new QcManagmentContext();
            using var tx = db.Database.BeginTransaction(IsolationLevel.Serializable);
            var actor = LotVerificationService.Actor(db);
            if(!actor.Manager)throw new InvalidOperationException("Chỉ Quản lý/Admin được sửa danh mục phương pháp xét nghiệm.");
            foreach (var row in rows)
            {
                string value = row.Method.Trim();
                if (value == row.PreviousMethod) continue;
                if (string.IsNullOrWhiteSpace(value) || value.Length > 500)
                    throw new InvalidOperationException($"Phương pháp xét nghiệm {row.Test} không được để trống hoặc dài quá 500 ký tự.");
                if (!db.DeviceTests.Any(x => x.IdDevice == deviceId && x.IdTest == row.TestId) &&
                    !db.ControlInfoDetails.Any(x => x.IdDevice == deviceId && x.IdTest == row.TestId))
                    throw new InvalidOperationException("Xét nghiệm không còn được gán thiết bị.");
                var current = db.QcAnalyticalMethods.SingleOrDefault(x => x.DeviceId == deviceId && x.TestId == row.TestId);
                if ((current?.Method ?? "") != row.PreviousMethod)
                    throw new InvalidOperationException("Danh mục đã thay đổi. Mở lại để cập nhật.");
                if (current == null)
                {
                    current = new QcAnalyticalMethod { DeviceId = deviceId, TestId = row.TestId };
                    db.QcAnalyticalMethods.Add(current);
                }
                current.Method=value; current.UpdatedById=actor.Id; current.UpdatedBy=actor.Name; current.UpdatedAt=DateTime.UtcNow;
            }
            db.SaveChanges();
            tx.Commit();
        }

        public static List<LotVerificationBatch> List(int deviceId)
        {
            using var db = new QcManagmentContext();
            var list = db.LotVerificationBatches.AsNoTracking().Where(b => b.DeviceId == deviceId)
                .OrderByDescending(b => b.Id).Select(b=>new LotVerificationBatch
                {
                    Id=b.Id,FileId=b.FileId,StepNo=b.StepNo,DeviceId=b.DeviceId,Title=b.Title,BatchDate=b.BatchDate,
                    State=b.State,AuthorId=b.AuthorId,Author=b.Author,ActorId=b.ActorId,Actor=b.Actor,RecordedAt=b.RecordedAt,Reason=b.Reason
                }).ToList();
            foreach (var g in list.GroupBy(x => x.FileId))
            {
                int latest = g.Max(x => x.StepNo);
                foreach (var b in g) b.Historical = b.StepNo != latest;
            }
            return list;
        }

        // Only the latest version of each dossier can enter the manager queue.
        // Pending and approved-but-not-applied are distinct workflow stages.
        public static List<LotVerificationBatch> ReviewQueue()
        {
            using var db = new QcManagmentContext();
            if(!LotVerificationService.Actor(db).Manager)
                throw new InvalidOperationException("Chỉ Quản lý/Admin được xem danh sách chờ duyệt / áp dụng.");
            return db.LotVerificationBatches.AsNoTracking()
                .Where(b => (b.State == LotVerificationStage.Pending || b.State == LotVerificationStage.Approved)
                    && !db.LotVerificationBatches.Any(n => n.FileId == b.FileId && n.StepNo > b.StepNo))
                .OrderBy(b => b.State).ThenBy(b => b.RecordedAt)
                .Select(b=>new LotVerificationBatch {Id=b.Id,FileId=b.FileId,StepNo=b.StepNo,DeviceId=b.DeviceId,
                    Title=b.Title,BatchDate=b.BatchDate,State=b.State,AuthorId=b.AuthorId,Author=b.Author,
                    ActorId=b.ActorId,Actor=b.Actor,RecordedAt=b.RecordedAt,Reason=b.Reason}).ToList();
        }

        public static LotVerificationBatch Read(int id)
        {
            using var db = new QcManagmentContext();
            var row=db.LotVerificationBatches.AsNoTracking().SingleOrDefault(x=>x.Id==id)
                ?? throw new InvalidOperationException("Hồ sơ không còn tồn tại.");
            row.Historical=db.LotVerificationBatches.Any(x=>x.FileId==row.FileId&&x.StepNo>row.StepNo);
            return row;
        }

        public static Dictionary<int,List<LotObservation>> Import(IEnumerable<LotVerificationScope> scopes, DateTime start, DateTime end)
        {
            if (start.Date > end.Date || end.Date > DateTime.Today)
                throw new InvalidOperationException("Khoảng ngày không hợp lệ hoặc ở tương lai.");
            using var db = new QcManagmentContext();
            var scopeById = scopes.ToDictionary(s => s.DetailId);
            var result = scopeById.Keys.ToDictionary(id => id, _ => new List<LotObservation>());
            DateTime limit = end.Date.AddDays(1);
            foreach (var ids in scopeById.Keys.Chunk(500))
            {
                var rows = db.Results.AsNoTracking().Where(r => r.IdControlDetail.HasValue &&
                    ids.Contains(r.IdControlDetail.Value) && r.Result1.HasValue && r.ResultType != 1 && r.DateRun >= start.Date && r.DateRun < limit)
                    .OrderBy(r => r.DateRun).ThenBy(r => r.Id)
                    .Select(r => new { r.Id, r.IdControlDetail, r.IdDevice, r.IdTest, r.IdLevel, r.Result1, r.DateRun, r.IsExclude }).ToList();
                foreach (var r in rows)
                {
                    var s = scopeById[r.IdControlDetail!.Value];
                    if (r.IdDevice != s.DeviceId || r.IdTest != s.TestId || r.IdLevel != s.LevelId ||
                        r.DateRun.Date < s.ProductionDate || r.DateRun.Date > s.ExpirationDate || !double.IsFinite(r.Result1!.Value)) continue;
                    result[s.DetailId].Add(new LotObservation(r.DateRun.Date, r.Result1!.Value, r.Id,
                        r.IsExclude == true, r.IsExclude == true ? "Đã loại trừ trong nội kiểm" : ""));
                }
            }
            return result;
        }

        private static int[] Selection(LotBatchSnapshot batch,bool submitted) =>
            LotBatchPolicy.SelectedRangeIds(batch.DeviceId,batch.Lines.Select(l=>new LotBatchSelection(
                l.Verification.Scope.DetailId,l.Verification.Scope.DeviceId,l.Accept,l.NotAppliedReason)),submitted);

        private static void Validate(QcManagmentContext db, LotBatchSnapshot batch, bool submit)
        {
            if (batch.DeviceId <= 0 || batch.Title.Trim().Length == 0 || batch.Title.Length > 255 ||
                batch.BatchDate.Date > DateTime.Today)
                throw new InvalidOperationException("Nhập tên đợt, ngày và thiết bị hợp lệ.");
            _ = Selection(batch, submit);
            if (batch.MinimumCount is <2 || batch.MinimumDays is <1 ||
                batch.MaximumCv.HasValue && (!double.IsFinite(batch.MaximumCv.Value)||batch.MaximumCv.Value<=0))
                throw new InvalidOperationException("Tiêu chí chung không hợp lệ.");
            if(submit)
            {
                var missing=LotBatchPolicy.SubmissionHeaderIssues(batch.Sop,batch.MinimumCount,batch.MinimumDays,batch.Conclusion);
                if(missing.Length>0)
                    throw new InvalidOperationException("Bổ sung: "+string.Join("; ",missing)+".");
            }

            foreach (var line in batch.Lines)
            {
                var s = line.Verification;
                try
                {
                    if (s.Scope.DeviceId != batch.DeviceId)
                        throw new InvalidOperationException("Không thể gộp nhiều thiết bị vào cùng hồ sơ.");
                    if (line.Accept && s.Scope != LotVerificationService.Scope(db, s.Scope.DetailId))
                        throw new InvalidOperationException("Range đã thay đổi kể từ lúc lập; bỏ dòng cũ, thêm lại range mới.");
                    LotVerificationService.Validate(db, s, submit && line.Accept);
                    if (submit && line.Accept && !Approaches.Contains(s.Approach))
                        throw new InvalidOperationException("Chọn cách hiệu chỉnh từ danh sách.");
                    if (submit && line.Accept && s.Scope.ExpirationDate < DateTime.Today)
                        throw new InvalidOperationException("LOT đã hết hạn; không đề nghị áp dụng.");
                    if (submit && line.Accept && !s.MeetsCriteria)
                        throw new InvalidOperationException("Không đạt tiêu chí đã nhập; bỏ chọn đề nghị áp dụng và ghi lý do.");
                    if (submit && !line.Accept && string.IsNullOrWhiteSpace(line.NotAppliedReason))
                        throw new InvalidOperationException("Nhập lý do không đề nghị áp dụng.");
                }
                catch (Exception ex) { throw new InvalidOperationException($"{s.Scope.Label}: {ex.Message}", ex); }
            }
        }

        public static LotVerificationBatch Save(int deviceId, LotVerificationBatch? previous,
            LotVerificationStage target, LotBatchSnapshot? draft, string reason = "")
        {
            using var db = new QcManagmentContext();
            using var tx = db.Database.BeginTransaction(IsolationLevel.Serializable);
            var actor = LotVerificationService.Actor(db);
            var last = previous == null ? null : db.LotVerificationBatches.AsNoTracking()
                .Where(b => b.DeviceId == deviceId && b.FileId == previous.FileId)
                .OrderByDescending(b => b.StepNo).FirstOrDefault();
            if (previous != null && last?.Id != previous.Id)
                throw new InvalidOperationException("Hồ sơ đã thay đổi; làm mới và mở bản mới nhất.");
            LotBatchSnapshot snapshot;
            if (target is LotVerificationStage.Draft or LotVerificationStage.Pending)
            {
                if (last != null && (last.AuthorId != actor.Id || last.State is not
                    (LotVerificationStage.Draft or LotVerificationStage.Returned)))
                    throw new InvalidOperationException("Chỉ người lập được sửa bản nháp hoặc hồ sơ yêu cầu sửa.");
                snapshot = draft ?? throw new InvalidOperationException("Thiếu dữ liệu hồ sơ.");
                if (snapshot.DeviceId != deviceId) throw new InvalidOperationException("Sai thiết bị.");
                Validate(db, snapshot, target == LotVerificationStage.Pending);
            }
            else
            {
                if (!actor.Manager || last == null) throw new InvalidOperationException("Chỉ Quản lý/Admin được duyệt và áp dụng.");
                if ((target == LotVerificationStage.Applied && last.State != LotVerificationStage.Approved) ||
                    ((target is LotVerificationStage.Approved or LotVerificationStage.Returned) && last.State != LotVerificationStage.Pending))
                    throw new InvalidOperationException("Trạng thái hồ sơ không phù hợp.");
                snapshot = last.Snapshot();
                if (target == LotVerificationStage.Returned)
                {
                    if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Nhập nội dung cần bổ sung.");
                }
                else
                {
                    // Validate all selected lines before updating any range. All updates and history commit together.
                    Validate(db, snapshot, true);
                    if (target == LotVerificationStage.Applied)
                    {
                        var accepted = snapshot.Lines.Where(l => l.Accept).ToArray();
                        if (accepted.Any(l => l.Verification.Scope.ExpirationDate < DateTime.Today))
                            throw new InvalidOperationException("Có LOT đã hết hạn; không áp dụng bất kỳ dòng nào.");
                        var ids = Selection(snapshot,true);
                        var details = db.ControlInfoDetails.Where(d => ids.Contains(d.Id)).ToDictionary(d => d.Id);
                        var now = DateTime.UtcNow;
                        foreach (var line in accepted)
                        {
                            var s = line.Verification; var detail = details[s.Scope.DetailId];
                            detail.MeanApp = detail.CurMean = s.ProposedMean!.Value;
                            detail.SdApp = detail.CurSd = s.ProposedSd!.Value;
                            detail.MeanSdUpdatedAt = now;
                        }
                    }
                }
            }
            var row = new LotVerificationBatch { DeviceId=deviceId, Title=snapshot.Title, BatchDate=snapshot.BatchDate.Date,
                FileId=last?.FileId ?? Guid.NewGuid(), StepNo=(last?.StepNo ?? 0)+1, State=target,
                AuthorId=last?.AuthorId ?? actor.Id, Author=last?.Author ?? actor.Name,
                ActorId=actor.Id, Actor=actor.Name, Reason=reason.Trim(), Payload=JsonSerializer.Serialize(snapshot) };
            db.LotVerificationBatches.Add(row);
            db.SaveChanges();
            tx.Commit();
            return row;
        }

        public static string Error(Exception ex) =>
            ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException sql ? sql.Number switch
            {
                208 => "Chưa có bảng hồ sơ nhóm hoặc danh mục phương pháp. Chạy Database/LotVerificationBatch.sql.",
                2601 or 2627 or 1205 => "Dữ liệu vừa thay đổi đồng thời; làm mới rồi thử lại.",
                _ => $"Không thể truy cập CSDL (SQL {sql.Number})."
            } : ex.Message;
    }
}
