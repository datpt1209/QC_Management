using System;
using System.Globalization;

namespace QC_Management.Services
{
    // Presentation only: persisted measurements and all acceptance calculations retain full precision.
    public static class LotBatchPresentation
    {
        public const string DefaultManufacturerReference =
            "Mean/SD theo thông tin LOT QC đã khai báo; giới hạn NSX nhập theo tài liệu nguồn nếu có.";

        public static string Format(double? value, CultureInfo culture)
        {
            if (!value.HasValue || !double.IsFinite(value.Value)) return "—";
            // Avoid showing a small but nonzero SD as zero after formatting.
            if (value.Value != 0 && Math.Abs(value.Value) < 0.0005)
                return (value.Value > 0 ? "<" : ">−") + 0.001.ToString("0.###", culture);
            return value.Value.ToString("0.###", culture);
        }

        // Old dossiers stored three shared note fields. Merge them when opening, without
        // changing the saved historical snapshot or repeating the same content on resave.
        public static string MergeNotes(string? conclusion, string? rationale, string? manufacturer)
        {
            string result = conclusion?.Trim() ?? "";
            void Add(string label, string? value)
            {
                var text = value?.Trim() ?? "";
                if (text.Length == 0 || result.Contains(text, StringComparison.Ordinal)) return;
                if (result.Length != 0) result += Environment.NewLine + Environment.NewLine;
                result += label + ": " + text;
            }
            Add("Căn cứ đã lưu", rationale);
            if (!string.Equals(manufacturer?.Trim(), DefaultManufacturerReference, StringComparison.Ordinal))
                Add("Nguồn NSX đã lưu", manufacturer);
            return result;
        }
    }
}
