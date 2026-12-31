using System;
using System.Collections.Generic;
using System.Linq;

namespace QC_Management.Services
{
    public sealed record LotObservation(DateTime Date, double Value, int? ResultId = null,
        bool Excluded = false, string ExclusionReason = "");
    public sealed record LotStatistics(int Count, int Days, double? Mean, double? Sd, double? Cv);
    public sealed record LotDataCoverage(int Count, int Days)
    {
        public bool Meets(int minCount, int minDays) =>
            minCount>=2 && minDays>=1 && Count>=minCount && Days>=minDays;
    }

    public static class LotVerificationMath
    {
        // Picker checks data availability only. Statistical and method suitability
        // remain a separate step when proposing and approving the range.
        public static LotDataCoverage Coverage(IEnumerable<LotObservation> observations)
        {
            var points=observations.Where(p=>!p.Excluded && double.IsFinite(p.Value)).ToArray();
            return new(points.Length,points.Select(p=>p.Date.Date).Distinct().Count());
        }

        public static LotStatistics Calculate(IEnumerable<LotObservation> observations)
        {
            var points = observations.Where(p => !p.Excluded).ToArray();
            if (points.Any(p => !double.IsFinite(p.Value)))
                throw new ArgumentException("Kết quả phải là số hữu hạn.");
            if (points.Length == 0) return new LotStatistics(0, 0, null, null, null);
            double mean = 0, m2 = 0;
            int n = 0;
            foreach (var point in points)
            {
                n++;
                double delta = point.Value - mean;
                mean += delta / n;
                m2 += delta * (point.Value - mean);
            }
            double? sd = n > 1 ? Math.Sqrt(Math.Max(0, m2 / (n - 1))) : null;
            double? cv = mean != 0 && sd.HasValue ? sd.Value / Math.Abs(mean) * 100 : null;
            if (!double.IsFinite(mean) || (sd.HasValue && !double.IsFinite(sd.Value)) ||
                (cv.HasValue && !double.IsFinite(cv.Value)))
                throw new ArgumentException("Không thể tính thống kê với giá trị ngoài phạm vi.");
            return new LotStatistics(n, points.Select(p => p.Date.Date).Distinct().Count(), mean, sd, cv);
        }

        public static double SdFromCv(double mean, double cvPercent)
        {
            double sd = Math.Abs(mean) * cvPercent / 100;
            if (!double.IsFinite(mean) || !double.IsFinite(cvPercent) || cvPercent <= 0 ||
                !double.IsFinite(sd) || sd <= 0)
                throw new ArgumentException("Mean và CV dài hạn phải cho SD dương, hữu hạn.");
            return sd;
        }

        // Derived proposals must still correspond to the inputs recorded with the selected method.
        // Deliberately entered/rounded alternatives use the explicit manual method and a documented rationale.
        public static bool IsDerivedApproach(string approach) =>
            approach is "Thực nghiệm LOT mới" or "CV dài hạn" or "SD lịch sử";

        private static bool Near(double? left, double? right)
        {
            if (!left.HasValue || !right.HasValue || !double.IsFinite(left.Value) || !double.IsFinite(right.Value))
                return false;
            if (left.Value == right.Value) return true;
            // Relative floating-point tolerance, not a clinical rounding allowance.
            return Math.Abs(left.Value - right.Value) <= 1e-9 * Math.Max(Math.Abs(left.Value), Math.Abs(right.Value));
        }

        public static bool ProposalMatches(string approach, LotStatistics stats, double? mean, double? sd,
            double? historicalCv = null, double? historicalSd = null)
        {
            if (!mean.HasValue || !sd.HasValue || !double.IsFinite(mean.Value) ||
                !double.IsFinite(sd.Value) || sd.Value <= 0 || !double.IsFinite(mean.Value-2*sd.Value) ||
                !double.IsFinite(mean.Value+2*sd.Value) || !double.IsFinite(4*sd.Value)) return false;
            switch (approach)
            {
                case "Thực nghiệm LOT mới":
                    return Near(mean, stats.Mean) && Near(sd, stats.Sd);
                case "CV dài hạn":
                    if (!historicalCv.HasValue || !double.IsFinite(historicalCv.Value) || historicalCv.Value <= 0)
                        return false;
                    try { return Near(sd, SdFromCv(mean.Value, historicalCv.Value)); }
                    catch (ArgumentException) { return false; }
                case "SD lịch sử":
                    return historicalSd is > 0 && Near(sd, historicalSd);
                case "NSX / peer group":
                case "Khác (giải trình)":
                    // Source and rationale are separately required on submission/approval/application.
                    return true;
                default:
                    return false;
            }
        }

        public static bool MeetsCriteria(LotStatistics stats, int? minCount, int? minDays, double? maxCv)
            => minCount.HasValue && minCount.Value >= 2 && minDays.HasValue && minDays.Value >= 1 &&
               (!maxCv.HasValue || (double.IsFinite(maxCv.Value) && maxCv.Value > 0)) &&
               stats.Count >= minCount.Value && stats.Days >= minDays.Value &&
               stats.Mean.HasValue && stats.Sd is > 0 && (!maxCv.HasValue || (stats.Cv.HasValue && stats.Cv.Value <= maxCv.Value));
    }
}

namespace QC_Management.Services
{
    public sealed record LotBatchSelection(int DetailId, int DeviceId, bool Accept, string NotAppliedReason);
    public static class LotBatchPolicy
    {
        // A dossier records its own analytical method. A reusable catalog can
        // complete an editable draft, but must never revise a submitted snapshot.
        public static string ResolveAnalyticalMethod(string? recorded,string? catalog,bool editable,bool replaceExisting=false)
        {
            var previous=recorded??"";
            if(!editable||string.IsNullOrWhiteSpace(catalog))return previous;
            return string.IsNullOrWhiteSpace(previous)||replaceExisting?catalog:previous;
        }

        // Drafts can be incomplete. UI and persistence share the required header
        // checklist so a missing field cannot silently stop a submission.
        public static string[] SubmissionHeaderIssues(string? sop,int? minCount,int? minDays,string? conclusion)
        {
            var issues=new List<string>();
            if(string.IsNullOrWhiteSpace(sop))issues.Add("Mã SOP / tiêu chí");
            if(!minCount.HasValue||minCount.Value<2)issues.Add("Số điểm tối thiểu (số nguyên từ 2)");
            if(!minDays.HasValue||minDays.Value<1)issues.Add("Số ngày tối thiểu (số nguyên từ 1)");
            if(string.IsNullOrWhiteSpace(conclusion))issues.Add("Nhận xét chung");
            return issues.ToArray();
        }

        // Shared invariants for a grouped record; returns only the ranges explicitly proposed for application.
        public static int[] SelectedRangeIds(int deviceId, IEnumerable<LotBatchSelection> lines, bool submitted)
        {
            var list=lines.ToArray();
            if(deviceId<=0||list.Length==0||list.Length>500||list.Any(l=>l.DetailId<=0||l.DeviceId!=deviceId)||
               list.Select(l=>l.DetailId).Distinct().Count()!=list.Length)
                throw new ArgumentException("Chọn 1–500 range không trùng thuộc cùng một thiết bị.");
            var ids=list.Where(l=>l.Accept).Select(l=>l.DetailId).ToArray();
            if(submitted&&(ids.Length==0||list.Any(l=>!l.Accept&&string.IsNullOrWhiteSpace(l.NotAppliedReason))))
                throw new ArgumentException("Cần ít nhất một dòng đề nghị áp dụng và lý do cho mọi dòng không đề nghị.");
            return ids;
        }
    }
}
