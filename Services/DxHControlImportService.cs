using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using QC_Management.Models;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json;

namespace QC_Management.Services
{
    internal sealed record DxHLotSelection(int BarcodeLevel,int LevelId,DateTime ProductionDate);
    internal sealed record DxHParameterSelection(int Position,DxHTestChoice Test, bool ConfirmUnprintedUnit, IReadOnlyList<DxHImportValue> Values);
    internal sealed record DxHImportOutcome(int CreatedLots,int CreatedRanges,int ExistingRanges,int SkippedUpperLimits,int[] LotIds);

    internal static class DxHControlImportService
    {
        public static List<Device> Devices()
        {
            using var db=new QcManagmentContext();
            return db.Devices.AsNoTracking().ToList()
                .Where(d=>d.Name.Contains("DxH",StringComparison.OrdinalIgnoreCase))
                .OrderBy(d=>d.DeviceStatus==Device.Active?0:1).ThenBy(d=>d.Name).ToList();
        }
        public static List<ControlType> Types(int deviceId)
        {
            using var db=new QcManagmentContext();
            var device=db.Devices.AsNoTracking().Single(d=>d.Id==deviceId);
            return db.ControlTypes.AsNoTracking().Where(t=>t.IdCategory==device.IdCategory).OrderBy(t=>t.Name).ToList();
        }
        public static List<LevelQc> Levels()
        {
            using var db=new QcManagmentContext();
            return db.LevelQcs.AsNoTracking().OrderBy(l=>l.Name).ToList();
        }
        private static List<DxHTestChoice> ReadTests(QcManagmentContext db,int deviceId)
            =>db.DeviceTests.AsNoTracking().Where(d=>d.IdDevice==deviceId&&d.IdTestNavigation.TestType==2)
                .OrderBy(d=>d.IdTestNavigation.Name)
                .Select(d=>new DxHTestChoice(d.IdTest,d.IdTestNavigation.Name,d.MapString??"",d.IdTestNavigation.IdUnitTableNavigation.Name)).ToList();
        public static List<DxHTestChoice> Tests(int deviceId)
        {
            using var db=new QcManagmentContext();return ReadTests(db,deviceId);
        }
        public static Dictionary<string,DateTime> ExistingProductionDates(int typeId,IEnumerable<string> lots)
        {
            using var db=new QcManagmentContext();
            var ids=lots.ToArray();
            return db.ControlInfos.AsNoTracking().Where(l=>l.IdControlType==typeId&&ids.Contains(l.Lot)).ToList()
                .GroupBy(l=>l.Lot).Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.Single().ProductionDate.Date);
        }

        public static DxHImportOutcome Save(string raw,int deviceId,int typeId,IReadOnlyList<DxHLotSelection> levels,
            IReadOnlyList<DxHParameterSelection> selected,bool allowUpperOnly,bool confirmExpired,bool confirmResearchOnly)
        {
            // Reparse the source; separately validate explicit edits and preserve the source in audit.
            var payload=DxHControlParser.Parse(raw);
            if(levels.Count!=3||levels.Select(l=>l.BarcodeLevel).OrderBy(i=>i).SequenceEqual(new[]{1,2,3})==false||
                levels.Select(l=>l.LevelId).Distinct().Count()!=3)
                throw new InvalidOperationException("Chọn đủ ba Level khác nhau.");
            if(selected.Count==0||selected.Select(s=>s.Position).Distinct().Count()!=selected.Count||
                selected.Select(s=>s.Test.Id).Distinct().Count()!=selected.Count)
                throw new InvalidOperationException("Chọn ít nhất một thông số và không map hai thông số khác nhau vào cùng một xét nghiệm.");
            if(payload.Lots.Any(l=>l.Expiration<DateTime.Today)&&!confirmExpired)
                throw new InvalidOperationException("Có LOT đã hết hạn. Cần xác nhận chỉ lưu không kích hoạt.");

            using var db=new QcManagmentContext();
            using var tx=db.Database.BeginTransaction(IsolationLevel.Serializable);
            var actor=LotVerificationService.Actor(db);
            if(!actor.Manager)throw new InvalidOperationException("Chỉ Quản lý/Admin được nhập hàng loạt LOT QC.");
            var device=db.Devices.AsNoTracking().SingleOrDefault(d=>d.Id==deviceId)
                ??throw new InvalidOperationException("Thiết bị không còn tồn tại.");
            if(!device.Name.Contains("DxH",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Chọn thiết bị DxH.");
            var type=db.ControlTypes.AsNoTracking().SingleOrDefault(t=>t.Id==typeId)
                ??throw new InvalidOperationException("Loại QC không còn tồn tại.");
            if(type.IdCategory!=device.IdCategory)throw new InvalidOperationException("Loại QC không thuộc nhóm của thiết bị.");
            var levelIds=levels.Select(l=>l.LevelId).ToArray();
            if(db.LevelQcs.Count(l=>levelIds.Contains(l.Id))!=3)
                throw new InvalidOperationException("Danh mục Level đã thay đổi.");

            var tests=ReadTests(db,deviceId).ToDictionary(t=>t.Id);
            var byPosition=payload.Parameters.ToDictionary(p=>p.Position);
            var plans=new List<(DxHControlParameter Parameter,DxHParameterSelection Selection,decimal Factor)>();
            foreach(var pick in selected)
            {
                if(!tests.TryGetValue(pick.Test.Id,out var current)||current!=pick.Test)
                    throw new InvalidOperationException("Danh mục xét nghiệm/đơn vị đã thay đổi. Tải lại bản xem trước.");
                if(!byPosition.TryGetValue(pick.Position,out var parameter)||!parameter.Verified)
                    throw new InvalidOperationException("Không nhập trường barcode chưa đối chiếu với bảng hãng.");
                if(parameter.ResearchOnly&&!confirmResearchOnly)
                    throw new InvalidOperationException("PCT/PDW là RUO; chỉ nhập sau khi xác nhận mục đích nghiên cứu.");
                var expectedLevels=parameter.Values.Where(v=>!v.UpperOnly||allowUpperOnly).Select(v=>v.Lot.Level).OrderBy(l=>l);
                if(!pick.Values.Select(v=>v.Level).OrderBy(l=>l).SequenceEqual(expectedLevels))
                    throw new InvalidOperationException($"Giá trị Level thiếu hoặc trùng: {parameter.Code}.");
                var factor=DxHControlParser.UnitFactor(parameter.Unit,current.Unit,pick.ConfirmUnprintedUnit);
                if(!factor.HasValue)throw new InvalidOperationException($"Đơn vị chưa khớp: {parameter.Code} → {current.Name}.");
                plans.Add((parameter,pick,factor.Value));
            }

            int createdLots=0,createdRanges=0,existingRanges=0,skippedUpper=0;
            var parents=new List<ControlInfo>();
            var logged=new List<object>();
            foreach(var lot in payload.Lots)
            {
                // Do not create an empty LOT if every selected value for that
                // level was expressly excluded as a one-sided limit.
                if(!allowUpperOnly&&plans.All(p=>p.Parameter.Values.Single(v=>v.Lot.Level==lot.Level).UpperOnly))
                {skippedUpper+=plans.Count;continue;}
                var cfg=levels.Single(l=>l.BarcodeLevel==lot.Level);
                var production=cfg.ProductionDate.Date;
                if(production<new DateTime(1753,1,1)||production>DateTime.Today||production>lot.Expiration)
                    throw new InvalidOperationException($"Ngày sản xuất LOT {lot.Lot} không hợp lệ.");
                var matches=db.ControlInfos.Where(l=>l.Lot==lot.Lot).ToList();
                if(matches.Count>1||matches.Any(l=>l.IdControlType!=typeId))
                    throw new InvalidOperationException($"LOT {lot.Lot} đã tồn tại với loại QC khác hoặc trùng nhiều hồ sơ; kiểm tra thủ công.");
                var parent=matches.SingleOrDefault();
                if(parent!=null&&(parent.ExpirationDate.Date!=lot.Expiration||parent.ProductionDate.Date!=production))
                    throw new InvalidOperationException($"LOT {lot.Lot} đã tồn tại nhưng NSX/HSD khác. Không tự ghi đè.");
                if(parent==null)
                {
                    parent=new ControlInfo{Lot=lot.Lot,ProductionDate=production,ExpirationDate=lot.Expiration,
                        IdControlType=typeId,Status=false};
                    db.ControlInfos.Add(parent);createdLots++;
                }
                parents.Add(parent);
                foreach(var plan in plans)
                {
                    var value=plan.Parameter.Values.Single(v=>v.Lot.Level==lot.Level);
                    if(value.UpperOnly&&!allowUpperOnly){skippedUpper++;continue;}
                    var entered=DxHControlParser.CheckedImportValue(value,plan.Factor,plan.Selection.Values.Single(v=>v.Level==lot.Level));
                    double mean=(double)entered.Mean;
                    double sd=(double)entered.Sd;
                    if(!double.IsFinite(mean)||!double.IsFinite(sd)||sd<=0)
                        throw new InvalidOperationException($"Giá trị nhập không hợp lệ: {plan.Parameter.Code} / {lot.Lot}.");

                    var existing=db.ControlInfoDetails.AsNoTracking().Where(d=>d.IdDevice==deviceId&&
                        d.IdTest==plan.Selection.Test.Id&&d.IdLevel==cfg.LevelId&&
                        (d.Lot==lot.Lot||d.IdControlInfoNavigation.Lot==lot.Lot)).ToList();
                    if(existing.Count>1)throw new InvalidOperationException($"Range trùng {lot.Lot} / {plan.Selection.Test.Name}. Kiểm tra thủ công.");
                    if(existing.Count==1)
                    {
                        var old=existing[0];
                        if(parent.Id==0||old.IdControlInfo!=parent.Id||!Same(old.MeanNsx,mean)||!Same(old.SdNsx,sd)||
                            (!string.IsNullOrWhiteSpace(old.Lot)&&old.Lot!=lot.Lot))
                            throw new InvalidOperationException($"Range đã có nhưng LOT hoặc Mean/SD NSX khác: {lot.Lot} / {plan.Selection.Test.Name}. Không ghi đè.");
                        existingRanges++;
                    }
                    else
                    {
                        db.ControlInfoDetails.Add(new ControlInfoDetail
                        {
                            IdControlInfoNavigation=parent,Lot=lot.Lot,IdDevice=deviceId,IdTest=plan.Selection.Test.Id,
                            IdLevel=cfg.LevelId,MeanNsx=mean,SdNsx=sd,CurMean=mean,CurSd=sd,
                            MeanApp=null,SdApp=null,Status=false,MeanSdUpdatedAt=DateTime.UtcNow
                        });
                        createdRanges++;
                    }
                    logged.Add(new{lot.Lot,lot.Level,cfg.LevelId,plan.Parameter.Code,plan.Parameter.Unit,
                        plan.Selection.Test.Id,plan.Selection.Test.Name,TargetUnit=plan.Selection.Test.Unit,
                        value.Mean,value.Limit,value.UpperOnly,plan.Factor,plan.Parameter.ResearchOnly,
                        SourceMeanInTargetUnit=value.Mean*plan.Factor,SourceSdInTargetUnit=value.Sd*plan.Factor,
                        Edited=entered.Mean!=value.Mean*plan.Factor||entered.Sd!=value.Sd*plan.Factor,
                        MeanNsx=mean,SdNsx=sd,
                        AlreadyExists=existing.Count==1});
                }
            }

            // Save the manufacturer data and traceability record as one transaction.
            db.SaveChanges();
            var audit=JsonSerializer.Serialize(new{Source="DxH 44944/1.0",DeviceId=deviceId,ControlTypeId=typeId,
                payload.Raw,SDConvention="Manufacturer limit / 2",AllowUpperOnly=allowUpperOnly,ConfirmResearchOnly=confirmResearchOnly,levels,
                CreatedLots=createdLots,CreatedRanges=createdRanges,ExistingRanges=existingRanges,
                SkippedUpperLimits=skippedUpper,Parameters=logged});
            try
            {
                string name=actor.Name??"";if(name.Length>200)name=name[..200];
                db.Database.ExecuteSqlInterpolated($"INSERT dbo.QcSystemAudit(UserId,UserName,ActionName,Detail) VALUES({actor.Id},{name},{"IQC.DxHControlImport"},{audit})");
            }
            catch(SqlException ex) when(ex.Number==208)
            {
                throw new InvalidOperationException("Chưa có bảng nhật ký hệ thống. Chạy Database/QcSystemAdministration.sql trên CSDL thử nghiệm; chưa nhập LOT nào.",ex);
            }
            tx.Commit();
            return new(createdLots,createdRanges,existingRanges,skippedUpper,parents.Select(l=>l.Id).ToArray());
        }

        private static bool Same(double? a,double b)=>a.HasValue&&Math.Abs(a.Value-b)<=1e-9*Math.Max(1,Math.Abs(b));
    }
}
