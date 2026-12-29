using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace QC_Management.Services
{
    public sealed record IqcInput(int Id, DateTime Date, string? Lot, double? Value, bool Excluded)
    {
        public bool Used => !Excluded && Value.HasValue;
        public string Status => Excluded ? "Đã loại" : Value.HasValue ? "Đã dùng" : "Thiếu giá trị";
    }

    public sealed record EqaInput(int Id, DateTime Date, string? Round, string? Sample,
        string? Result, double? Target, double? Bias)
    {
        public bool Excluded { get; set; }
        public string Reason { get; set; } = "";
        public bool Used => Bias.HasValue && !Excluded;
        public bool CanExclude => Bias.HasValue;
        public string Status => Excluded ? "Đã loại" : Target is null or 0 ? "Thiếu đích hoặc đích = 0" :
            Bias.HasValue ? "Đã dùng" : "Kết quả không hợp lệ";
    }

    public sealed record CvGroup(DateTime Month, string? Lot, int Count, double? Cv)
    {
        public string Status => string.IsNullOrWhiteSpace(Lot) ? "Thiếu LOT" : Count < 2 ? "Dưới 2 kết quả" : Cv == null ? "Mean bằng 0" : "Đủ dữ liệu";
    }

    public sealed record SigmaInputs(double? DefaultTea, double? OverrideTea, double MeanBias,
        IqcInput[] Iqc, EqaInput[] Eqa)
    {
        public TeaOption[] Options { get; init; } = Array.Empty<TeaOption>();
        public TeaOption? Choice { get; set; }
        public string TeaSource => Choice?.Reference ?? (OverrideTea.HasValue ? "Cấu hình riêng của thiết bị" : "Danh mục xét nghiệm");
        public string ExclusionLog => string.Join(Environment.NewLine, Eqa.Where(x => x.Excluded)
            .Select(x => $"EQA #{x.Id} · {x.Date:dd/MM/yyyy} · {x.Round} · {x.Sample} · Bias {x.Bias:0.####}% · {x.Reason}"));
        public string TeaDetails => $"Danh mục {Percent(DefaultTea)}   ·   Thiết bị {Percent(OverrideTea)}";
        private static string Percent(double? n) => n.HasValue ? $"{n:0.####}%" : "chưa đặt";
        public string BiasInfo => $"Bias trung bình có dấu {MeanBias:0.####}%   ·   Dùng {Eqa.Count(x => x.Used)}/{Eqa.Length} kết quả EQA cho mọi Level";
        public string CvInfo => $"Dùng {Iqc.Count(x => x.Used)}/{Iqc.Length} kết quả IQC của Level này   ·   CV = SD mẫu / |Mean| × 100%";
        public CvGroup[] Groups => Iqc.Where(x => x.Used)
            .GroupBy(x => new { Month = new DateTime(x.Date.Year, x.Date.Month, 1), x.Lot })
            .OrderBy(g => g.Key.Month).ThenBy(g => g.Key.Lot)
            .Select(g => new CvGroup(g.Key.Month, g.Key.Lot, g.Count(),
                SigmaCalculator.CvPercent(g.Select(x => x.Value!.Value).ToArray()))).ToArray();
        public string LongTerm
        {
            get
            {
                var groups = Groups;
                var valid = groups.Where(g => g.Cv.HasValue && !string.IsNullOrWhiteSpace(g.Lot)).ToArray();
                string coverage = $"{valid.Length}/{groups.Length} nhóm tháng × LOT có CV và xác định được LOT";
                if (valid.Select(g => g.Month).Distinct().Count() < 2)
                    return $"Chưa tính CVlt · cần ít nhất 2 tháng hợp lệ · {coverage}";
                double rms = Math.Sqrt(valid.Average(g => Math.Pow(g.Cv!.Value, 2)));
                return $"CVlt tham khảo {rms:0.####}%   ·   {coverage}";
            }
        }
    }

    public static class SigmaCalculator
    {
        public static string Grade(double s) =>
            s >= 6 ? "Xuất sắc" : s >= 5 ? "Rất tốt" : s >= 4 ? "Tốt"
            : s >= 3 ? "Trung bình" : "Không đạt";

        // Sample SD (n-1). Lưu ý HomeViewModel_V2 đang chia n (population SD)
        public static double? CvPercent(IReadOnlyList<double> v)
        {
            if (v.Count < 2) return null;
            var mean = v.Average();
            if (mean == 0) return null;
            var sd = Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / (v.Count - 1));
            return sd / Math.Abs(mean) * 100.0;
        }

        static double? ParseNum(string? s) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out var d) ||
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : null;

        // Rule Westgard đề xuất theo Sigma
        public static string[] SuggestRules(double sigma) =>
            sigma >= 6 ? new[] { "1_3S" } :
            sigma >= 5 ? new[] { "1_3S", "2_2S", "R-4s" } :
            sigma >= 4 ? new[] { "1_3S", "2_2S", "R-4s", "4_1S" } :
            sigma >= 3 ? new[] { "1_3S", "2_2S", "R-4s", "4_1S", "10X" } :
                         new[] { "1_2S", "1_3S", "2_2S", "R-4s", "4_1S", "10X" };

        public static List<SigmaMetric> Compute(QcManagmentContext db, int deviceId, int testId,
                                                DateTime from, DateTime to, Action<int?, string>? missing = null,
                                                IEnumerable<int>? configuredLevels = null,
                                                Action<SigmaMetric, SigmaInputs>? capture = null)
        {
            var list = new List<SigmaMetric>();
            var test = db.Tests.AsNoTracking().First(t => t.Id == testId);
            if (test.TestType != 2) return list;                      // chỉ định lượng

            var dt = db.DeviceTests.AsNoTracking()
                       .FirstOrDefault(d => d.IdDevice == deviceId && d.IdTest == testId);
            double? tea = dt?.TEaPercentOverride ?? test.TEaPercent;
            if (tea == null) { missing?.Invoke(null, "Chưa cấu hình TEa"); return list; }

            // --- Bias từ ngoại kiểm ---
            var eqa = db.ExternalResults.AsNoTracking()
                .Where(r => r.IdDevice == deviceId && r.IdTest == testId
                         && r.DateRun >= from && r.DateRun < to)
                .Select(r => new { r.Id, r.DateRun, r.TempResult, r.ReferenceValue, r.Sample,
                    Round = r.ExternalRound != null ? (string.IsNullOrEmpty(r.ExternalRound.RoundName) ? r.ExternalRound.RoundCode : r.ExternalRound.RoundName) : r.Batch })
                .ToList().Select(r =>
                {
                    var x = ParseNum(r.TempResult);
                    double? bias = r.ReferenceValue is null or 0 || !x.HasValue || !double.IsFinite(x.Value)
                        ? null : (x.Value - r.ReferenceValue.Value) / r.ReferenceValue.Value * 100.0;
                    return new EqaInput(r.Id, r.DateRun, r.Round, r.Sample, r.TempResult, r.ReferenceValue,
                        bias.HasValue && double.IsFinite(bias.Value) ? bias : null);
                }).ToArray();
            var biases = eqa.Where(x => x.Used).Select(x => x.Bias!.Value).ToList();
            if (biases.Count == 0)
            {
                missing?.Invoke(null, eqa.Any(x => x.Target is not null and not 0)
                    ? "Không đọc được kết quả EQA dạng số" : "Không có giá trị ấn định EQA hợp lệ trong kỳ");
                return list;
            }
            var meanBias = biases.Average();
            var absBias = Math.Abs(meanBias);

            // --- CV từ nội kiểm, tách theo level ---
            var iqc = db.Results.AsNoTracking()
                .Where(r => r.IdDevice == deviceId && r.IdTest == testId
                         && r.DateRun >= from && r.DateRun < to)
                .Select(r => new { r.Id, r.DateRun, r.IdLevel, r.Result1, r.IsExclude,
                    Lot = r.IdControlDetailNavigation!.Lot ?? r.IdControlDetailNavigation.IdControlInfoNavigation.Lot })
                .ToList();

            var byLevel = iqc.ToLookup(r => r.IdLevel);
            var levels = byLevel.Select(g => g.Key).Union(configuredLevels ?? Array.Empty<int>()).OrderBy(id => id).ToArray();
            if (levels.Length == 0) missing?.Invoke(null, "Không có kết quả IQC và không xác định được Level trong kỳ");
            foreach (int level in levels)
            {
                var source = byLevel[level];
                var inputs = source.Select(r => new IqcInput(r.Id, r.DateRun, r.Lot, r.Result1, r.IsExclude == true)).ToArray();
                var vals = inputs.Where(r => r.Used).Select(r => r.Value!.Value).ToList();
                var cv = CvPercent(vals);
                if (cv is null or <= 0 || !double.IsFinite(cv.Value))
                {
                    var reason = !source.Any() ? "Không có kết quả IQC trong kỳ"
                        : source.All(r => r.IsExclude == true) ? "Tất cả kết quả IQC đã bị loại"
                        : vals.Count == 0 ? "Không có giá trị IQC dạng số hợp lệ"
                        : vals.Count == 1 ? "Chỉ có 1 kết quả IQC hợp lệ, cần ít nhất 2 để tính SD"
                        : cv == null ? "Mean bằng 0, không tính được CV"
                        : cv == 0 ? "CV bằng 0, không thể chia để tính Sigma"
                        : "CV không hợp lệ";
                    missing?.Invoke(level, reason);
                    continue;
                }

                var sigma = (tea.Value - absBias) / cv.Value;
                var metric = new SigmaMetric
                {
                    IdDevice = deviceId,
                    IdTest = testId,
                    IdLevel = level,
                    PeriodStart = from,
                    PeriodEnd = to.Date.AddDays(-1),
                    TEaPercent = tea.Value,
                    BiasPercent = absBias,
                    BiasN = biases.Count,
                    CvPercent = cv.Value,
                    CvN = vals.Count,
                    Sigma = Math.Round(sigma, 2),
                    Qgi = Math.Round(absBias / (1.5 * cv.Value), 2),
                    Grade = Grade(sigma),
                    ComputedAt = DateTime.Now,
                    ComputedBy = UserManager.Instance?.CurrentUser?.DisplayName
                };
                list.Add(metric);
                capture?.Invoke(metric, new SigmaInputs(test.TEaPercent, dt?.TEaPercentOverride, meanBias, inputs, eqa));
            }
            return list;
        }
    }
}