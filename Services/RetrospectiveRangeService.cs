using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json;

namespace QC_Management.Services
{
    internal static class RetrospectiveRangeService
    {
        const int MaxPreview=5000;
        private static (int Id,string Name,bool Manager) RequireManager(QcManagmentContext db)
        {
            var actor=LotVerificationService.Actor(db);
            if(!actor.Manager)throw new InvalidOperationException("Chỉ Quản lý/Admin được hồi cứu LOT và Z-score.");
            return actor;
        }
        private static HistoricalRange Map(LotVerificationScope s)=>new(s.DetailId,s.DeviceId,s.TestId,s.LevelId,s.Device,s.Test,s.Level,
            s.Lot,s.DetailLot,s.ProductionDate,s.ExpirationDate,
            s.CurrentMean??s.LabMean??s.ManufacturerMean,s.CurrentSd??s.LabSd??s.ManufacturerSd,s.RangeUpdatedAt);
        private static HistoricalRange ReadRange(QcManagmentContext db,int id)=>Map(LotVerificationService.Scope(db,id));

        public static List<HistoricalRange> Choices(int selectedId)
        {
            using var db=new QcManagmentContext();RequireManager(db);
            var selected=ReadRange(db,selectedId);
            // Include inactive/expired lots: they may be the correct historic material at the run date.
            return db.ControlInfoDetails.AsNoTracking().Include(d=>d.IdControlInfoNavigation)
                .Include(d=>d.IdDeviceNavigation).Include(d=>d.IdTestNavigation).ThenInclude(t=>t.IdUnitTableNavigation)
                .Include(d=>d.IdLevelNavigation)
                .Where(d=>d.IdDevice==selected.DeviceId && d.IdTest==selected.TestId && d.IdLevel==selected.LevelId)
                .ToList().Select(d=>Map(LotVerificationService.ScopeFromDetail(d)))
                .OrderByDescending(r=>r.Id==selectedId).ThenByDescending(r=>r.Expiration).ThenBy(r=>r.LotLabel).ThenBy(r=>r.Id).ToList();
        }

        private static void CheckRanges(QcManagmentContext db,HistoricalRange source,HistoricalRange target)
        {
            if(!RetrospectiveRangePolicy.SameScope(source,target))
                throw new InvalidOperationException("LOT nguồn và LOT đích phải cùng thiết bị, xét nghiệm, level.");
            if(ReadRange(db,source.Id)!=source || ReadRange(db,target.Id)!=target)
                throw new InvalidOperationException("LOT hoặc Mean/SD đã thay đổi. Đóng cửa sổ và mở lại để cập nhật.");
            if(!target.Mean.HasValue || !target.Sd.HasValue || !double.IsFinite(target.Mean.Value) ||
                !double.IsFinite(target.Sd.Value)||target.Sd.Value<=0)
                throw new InvalidOperationException("LOT đích chưa có Mean/SD hợp lệ (SD phải lớn hơn 0).");
        }
        private static Dictionary<int,int> ErrorCounts(QcManagmentContext db,IEnumerable<int> ids)
        {
            var result=new Dictionary<int,int>();
            foreach(var chunk in ids.Chunk(500))
                foreach(var item in db.InternalErrors.AsNoTracking()
                    .Where(x=>x.ErroneousResultId.HasValue && chunk.Contains(x.ErroneousResultId.Value))
                    .GroupBy(x=>x.ErroneousResultId!.Value).Select(g=>new {Id=g.Key,Count=g.Count()}).ToList())
                    result[item.Id]=item.Count;
            return result;
        }
        private static HistoricalQcPoint Point(Result r,Dictionary<int,int> errors)=>new(r.Id,r.IdDevice,r.IdTest,r.IdLevel,
            r.IdControlDetail,r.DateRun,r.ResultType,r.Result1,r.AppliedMean,r.AppliedSd,r.ZScore,r.AppliedAt,
            r.IsExclude,r.IsOutRange,r.IsCorrected,r.WestgardRule,errors.GetValueOrDefault(r.Id));

        public static List<HistoricalQcPreview> Preview(HistoricalRange source,HistoricalRange target,DateTime start,DateTime endExclusive)
        {
            if(start>=endExclusive)throw new InvalidOperationException("Khoảng thời gian không hợp lệ.");
            using var db=new QcManagmentContext();RequireManager(db);CheckRanges(db,source,target);
            var now=DateTime.Now;
            var rows=db.Results.AsNoTracking().Where(r=>r.IdDevice==source.DeviceId && r.IdTest==source.TestId &&
                r.IdLevel==source.LevelId && r.IdControlDetail==source.Id && r.DateRun>=start &&
                r.DateRun<endExclusive && r.DateRun<=now).OrderBy(r=>r.DateRun).ThenBy(r=>r.Id).Take(MaxPreview+1).ToList();
            if(rows.Count>MaxPreview)throw new InvalidOperationException("Có hơn 5.000 kết quả. Thu hẹp khoảng thời gian trước khi xem trước.");
            var errors=ErrorCounts(db,rows.Select(r=>r.Id));
            return rows.Select(r=>RetrospectiveRangePolicy.Evaluate(source,target,Point(r,errors),start,endExclusive,now)).ToList();
        }

        public static int[] Apply(HistoricalRange source,HistoricalRange target,DateTime start,DateTime endExclusive,
            IReadOnlyList<HistoricalQcPreview> selected,string reason,bool confirmExpired,bool confirmRangeUpdatedAfterRun)
        {
            if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Nhập lý do hồi cứu.");
            if(start>=endExclusive || selected.Count==0 || selected.Count>MaxPreview ||
                selected.Any(p=>!p.CanApply) || selected.Select(p=>p.Before.Id).Distinct().Count()!=selected.Count)
                throw new InvalidOperationException("Danh sách kết quả đã chọn không hợp lệ.");
            using var db=new QcManagmentContext();
            using var tx=db.Database.BeginTransaction(IsolationLevel.Serializable);
            var actor=RequireManager(db);CheckRanges(db,source,target);
            var now=DateTime.Now;
            var ids=selected.Select(p=>p.Before.Id).ToArray();
            var rows=new Dictionary<int,Result>();
            foreach(var chunk in ids.Chunk(500))
                foreach(var r in db.Results.Where(r=>chunk.Contains(r.Id)).ToList()) rows.Add(r.Id,r);
            var errors=ErrorCounts(db,ids);
            var changes=new List<HistoricalQcPreview>();
            foreach(var expected in selected)
            {
                if(!rows.TryGetValue(expected.Before.Id,out var row))
                    throw new InvalidOperationException("Kết quả đã bị xóa. Hãy tải lại xem trước.");
                var actual=RetrospectiveRangePolicy.Evaluate(source,target,Point(row,errors),start,endExclusive,now);
                if(actual!=expected || !actual.CanApply)
                    throw new InvalidOperationException($"Kết quả #{expected.Before.Id} đã thay đổi. Hãy tải lại xem trước; chưa cập nhật dòng nào.");
                if(actual.Expired && !confirmExpired)
                    throw new InvalidOperationException("Cần xác nhận riêng LOT đích đã hết hạn tại ngày chạy.");
                if(actual.RangeUpdatedAfterRun && !confirmRangeUpdatedAfterRun)
                    throw new InvalidOperationException("Cần xác nhận sử dụng range hiện tại của LOT đích cho kết quả trước thời điểm cập nhật range.");
                changes.Add(actual);
            }
            // Update only historical LOT/range snapshots and score, NO raw QC or original evaluation/CAPA changes.
            var at=DateTime.UtcNow;
            foreach(var change in changes)
            {
                var row=rows[change.Before.Id];
                row.IdControlDetail=target.Id;
                row.AppliedMean=target.Mean;
                row.AppliedSd=target.Sd;
                row.AppliedAt=at;
                row.ZScore=change.NewZ;
            }
            var payload=JsonSerializer.Serialize(new
            {
                Reason=reason.Trim(),Source=source,Target=target,Start=start,EndExclusive=endExclusive,AppliedAt=at,
                Points=changes.Select(c=>new{c.Before,After=new{DetailId=target.Id,target.Mean,target.Sd,Z=c.NewZ,AppliedAt=at},c.Expired,c.RangeUpdatedAfterRun})
            });
            // Reuse audited system log; do not write any result if the audit store is unavailable.
            try
            {
                string name=actor.Name??""; if(name.Length>200)name=name[..200];
                db.Database.ExecuteSqlInterpolated($"INSERT dbo.QcSystemAudit(UserId,UserName,ActionName,Detail) VALUES({actor.Id},{name},{"IQC.RangeRetrospective"},{payload})");
                db.SaveChanges();
                tx.Commit();
            }
            catch(SqlException e) when(e.Number==208)
            {
                throw new InvalidOperationException("Chưa có bảng nhật ký hồi cứu. Chạy Database/QcSystemAdministration.sql trên CSDL kiểm tra trước. Chưa cập nhật kết quả nào.",e);
            }
            return ids;
        }
    }
}
