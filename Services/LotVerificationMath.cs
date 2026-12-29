using System;
using System.Collections.Generic;
using System.Linq;

namespace QC_Management.Services
{
    public sealed record LotObservation(DateTime Date, double Value, int? ResultId = null,
        bool Excluded = false, string ExclusionReason = "");
    public sealed record LotStatistics(int Count, int Days, double? Mean, double? Sd, double? Cv);

    public static class LotVerificationMath
    {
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

        public static bool MeetsCriteria(LotStatistics stats, int? minCount, int? minDays, double? maxCv)
            => minCount.HasValue && minCount.Value >= 2 && minDays.HasValue && minDays.Value >= 1 &&
               (!maxCv.HasValue || (double.IsFinite(maxCv.Value) && maxCv.Value > 0)) &&
               stats.Count >= minCount.Value && stats.Days >= minDays.Value &&
               stats.Mean.HasValue && stats.Sd is > 0 && (!maxCv.HasValue || (stats.Cv.HasValue && stats.Cv.Value <= maxCv.Value));
    }
}
