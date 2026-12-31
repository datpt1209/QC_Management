using System;

namespace QC_Management.Services
{
    public sealed record HistoricalRange(int Id, int DeviceId, int TestId, int LevelId,
        string Device, string Test, string Level, string Lot, string DetailLot,
        DateTime Production, DateTime Expiration, double? Mean, double? Sd, DateTime? UpdatedAt)
    {
        public string LotLabel => string.IsNullOrWhiteSpace(DetailLot)||DetailLot==Lot?Lot:$"{Lot} / {DetailLot}";
        public string Label => $"{LotLabel} · HSD {Expiration:dd/MM/yyyy} · #{Id}";

        // MeanSdUpdatedAt is stored in UTC, while IQC DateRun is local laboratory time.
        // SQL datetime materializes without a Kind, so interpret that timestamp as UTC.
        public DateTime? UpdatedAtLocal => UpdatedAt is DateTime at
            ? (at.Kind==DateTimeKind.Local ? at : DateTime.SpecifyKind(at,DateTimeKind.Utc).ToLocalTime())
            : null;
    }

    public sealed record HistoricalQcPoint(int Id, int DeviceId, int TestId, int LevelId, int? DetailId,
        DateTime RunAt, int? Type, double? Value, double? Mean, double? Sd, double? Z, DateTime? AppliedAt,
        bool? Excluded, bool? OutOfRange, bool? Corrected, string? Westgard, int ErrorCount);

    public sealed record HistoricalQcPreview(HistoricalQcPoint Before, double? NewZ, string Problem, bool Expired, bool RangeUpdatedAfterRun=false)
    {
        public bool CanApply => Problem.Length==0 && NewZ.HasValue;
    }

    public static class RetrospectiveRangePolicy
    {
        public static bool SameScope(HistoricalRange source, HistoricalRange target) =>
            source.DeviceId==target.DeviceId && source.TestId==target.TestId && source.LevelId==target.LevelId;

        // A retrospective correction may refer to a now-inactive LOT; scope and run date, not today's activation, govern.
        public static HistoricalQcPreview Evaluate(HistoricalRange source, HistoricalRange target, HistoricalQcPoint p,
            DateTime start, DateTime endExclusive, DateTime now)
        {
            HistoricalQcPreview Reject(string reason)=>new(p,null,reason,false);
            if(!SameScope(source,target) || p.DeviceId!=source.DeviceId || p.TestId!=source.TestId ||
                p.LevelId!=source.LevelId || p.DetailId!=source.Id)
                return Reject("Không đúng thiết bị / xét nghiệm / level / LOT nguồn");
            if(p.RunAt<start || p.RunAt>=endExclusive || p.RunAt>now)
                return Reject("Ngoài khoảng thời gian đã chọn");
            if(p.RunAt.Date<target.Production.Date) return Reject("LOT đích chưa đến ngày sản xuất");
            if(p.Type==1 || !p.Value.HasValue || !double.IsFinite(p.Value.Value))
                return Reject("Không có kết quả QC định lượng hợp lệ");
            if(!target.Mean.HasValue || !target.Sd.HasValue || !double.IsFinite(target.Mean.Value) ||
                !double.IsFinite(target.Sd.Value) || target.Sd.Value<=0)
                return Reject("Mean/SD LOT đích không hợp lệ");
            double z=(p.Value.Value-target.Mean.Value)/target.Sd.Value;
            if(!double.IsFinite(z)) return Reject("Không thể tính Z-score hữu hạn");
            var localRun=p.RunAt.Kind==DateTimeKind.Utc ? p.RunAt.ToLocalTime() : p.RunAt;
            bool rangeUpdatedAfterRun=target.UpdatedAtLocal is DateTime updated && localRun<updated;
            return new(p,Math.Round(z,4),"",p.RunAt.Date>target.Expiration.Date,rangeUpdatedAfterRun);
        }
    }
}
