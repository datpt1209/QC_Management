using System;
using System.Globalization;
using QC_Management.Models;

namespace QC_Management.Services
{
    // Use the historical parameters of this result, never those of another LOT.
    public static class CorrectiveQcEvaluation
    {
        public static (double? min, double? max) Range(Result? result)
        {
            if (result == null) return (null, null);
            var detail = result.IdControlDetailNavigation;
            var hasAppliedParameters = result.AppliedMean.HasValue || result.AppliedSd.HasValue;
            var mean = hasAppliedParameters ? result.AppliedMean : detail?.CurMean ?? detail?.MeanNsx ?? detail?.MeanApp;
            var sd = hasAppliedParameters ? result.AppliedSd : detail?.CurSd ?? detail?.SdNsx ?? detail?.SdApp;
            if (!mean.HasValue || !sd.HasValue || !double.IsFinite(mean.Value) || !double.IsFinite(sd.Value) || sd.Value <= 0)
                return (null, null);
            return (mean.Value - 2 * sd.Value, mean.Value + 2 * sd.Value);
        }

        public static string LotText(Result? result)
            => result?.IdControlDetailNavigation?.Lot
                ?? result?.IdControlDetailNavigation?.IdControlInfoNavigation?.Lot
                ?? string.Empty;

        public static string RangeText(Result? result)
        {
            if (result == null) return string.Empty;
            if (result.ResultType == 1 || result.IdTestNavigation?.TestType == 1)
                return result.IdControlDetailNavigation?.QualitativeMean?.Trim() ?? string.Empty;
            var (min, max) = Range(result);
            return min.HasValue && max.HasValue ? $"{min:0.###} - {max:0.###}" : string.Empty;
        }

        public static bool? Evaluate(Result? result, bool qualitative)
        {
            if (result == null) return null;
            if (result.IsOutRange == true || !string.IsNullOrWhiteSpace(result.WestgardRule)) return false;
            if (result.IsExclude == true) return false;
            if (qualitative)
            {
                var detail = result.IdControlDetailNavigation;
                if (string.IsNullOrWhiteSpace(detail?.QualitativeMean) || string.IsNullOrWhiteSpace(result.TempResult))
                    return null;
                return detail.IsQualitativeResultAcceptable(result.TempResult.Trim());
            }
            var numeric = result.Result1;
            if (!numeric.HasValue && double.TryParse(result.TempResult, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out var parsed))
                numeric = parsed;
            var (min, max) = Range(result);
            if (!numeric.HasValue || !double.IsFinite(numeric.Value) || !min.HasValue || !max.HasValue) return null;
            return numeric.Value >= min.Value && numeric.Value <= max.Value;
        }
    }
}
