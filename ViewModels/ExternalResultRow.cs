using System;
using System.Globalization;
using System.Linq;
using QC_Management.Models;

namespace QC_Management.ViewModels
{
    // Thin row VM that wraps ExternalResult and raises property notifications.
    public class ExternalResultRow : BaseViewModel
    {
        public ExternalResult Model { get; }

        // Giữ nguyên chuỗi đang gõ để không làm mất dấu thập phân ở trạng thái trung gian (ví dụ: "12,").
        private string? _sigmaPInput;
        private string? _referenceValueInput;

        public ExternalResultRow(ExternalResult model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
        }

        public int Id => Model.Id;

        public string ExternalProgramName => Model.ExternalProgram?.Name;

        public string Batch
        {
            get => Model.ExternalRound?.DisplayName ?? Model.Batch;
            set { Model.Batch = value; OnPropertyChanged(); }
        }

        public DateTime DateRun
        {
            get => Model.DateRun;
            set { Model.DateRun = value; OnPropertyChanged(); }
        }

        // Sample (Mẫu)
        public string? Sample
        {
            get => Model.Sample;
            set
            {
                if (Model.Sample == value) return;
                Model.Sample = value;
                OnPropertyChanged();
            }
        }

        // Received date (shared or seeded from VM)
        public DateTime? ReceivedAt
        {
            get => Model.ReceivedAt;
            set
            {
                if (Model.ReceivedAt == value) return;
                Model.ReceivedAt = value;
                OnPropertyChanged();
            }
        }

        // Read-only: Result saved date (set by VM on save)
        public DateTime? ResultSavedAt => Model.ResultSavedAt;

        // SigmaP dùng chuỗi nhập riêng để giữ được dấu . hoặc , trong lúc người dùng đang gõ.
        public string? SigmaP
        {
            get => _sigmaPInput ?? Model.SigmaP?.ToString(CultureInfo.CurrentCulture);
            set
            {
                if (_sigmaPInput == value) return;
                _sigmaPInput = value;

                if (string.IsNullOrWhiteSpace(value))
                    Model.SigmaP = null;
                else if (TryParseLocalizedNumber(value, out var parsed))
                    Model.SigmaP = parsed;

                Model.ApplyReferenceEvaluation();
                OnPropertyChanged();
                OnPropertyChanged(nameof(ZScore));
                OnPropertyChanged(nameof(Status));
                OnPropertyChanged(nameof(ErrorIndicator));
                OnPropertyChanged(nameof(TrendIndicator));
            }
        }


        private static bool TryParseLocalizedNumber(string? value, out double number)
        {
            number = 0;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            var text = value.Trim();
            var comma = text.LastIndexOf(',');
            var dot = text.LastIndexOf('.');

            // Khi có cả hai dấu, dấu xuất hiện sau cùng được xem là dấu thập phân.
            if (comma >= 0 && dot >= 0)
            {
                var decimalSeparator = comma > dot ? ',' : '.';
                var thousandsSeparator = decimalSeparator == ',' ? '.' : ',';
                text = text.Replace(thousandsSeparator.ToString(), string.Empty)
                           .Replace(decimalSeparator, '.');
            }
            else if (comma >= 0)
            {
                text = text.Replace(',', '.');
            }

            // Parse invariant sau khi chuẩn hóa để dấu chấm không bị hiểu nhầm là phân cách hàng nghìn.
            return double.TryParse(text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out number);
        }

        // Editable string result - user types here.
        public string? TempResult
        {
            get => Model.TempResult;
            set
            {
                if (Model.TempResult == value) return;
                Model.TempResult = value;
                // Recompute evaluation using reference and sigma
                Model.ApplyReferenceEvaluation();
                OnPropertyChanged();
                OnPropertyChanged(nameof(ZScore));
                OnPropertyChanged(nameof(Status));
                OnPropertyChanged(nameof(ErrorIndicator));
                OnPropertyChanged(nameof(TrendIndicator));
            }
        }

        private bool IsQualitative =>
            Model.IdTestNavigation?.TestType != 2;

        private bool UsesReferenceText =>
            Model.IdTestNavigation?.TestType != 2 ||
            !string.IsNullOrWhiteSpace(Model.ReferenceText);

        // Reference value displayed by the existing View binding.
        // Numeric tests use ReferenceValue; qualitative tests use ReferenceText.
        public string? ReferenceValue
        {
            get => UsesReferenceText
                ? Model.ReferenceText
                : _referenceValueInput ?? Model.ReferenceValue?.ToString(CultureInfo.CurrentCulture);

            set
            {
                if (UsesReferenceText)
                {
                    if (Model.ReferenceText == value)
                        return;

                    Model.ReferenceText = value;
                }
                else
                {
                    if (_referenceValueInput == value)
                        return;

                    _referenceValueInput = value;

                    if (string.IsNullOrWhiteSpace(value))
                        Model.ReferenceValue = null;
                    else if (TryParseLocalizedNumber(value, out var numericValue))
                        Model.ReferenceValue = numericValue;
                }

                Model.ApplyReferenceEvaluation();

                OnPropertyChanged();
                OnPropertyChanged(nameof(ZScore));
                OnPropertyChanged(nameof(Status));
                OnPropertyChanged(nameof(ErrorIndicator));
                OnPropertyChanged(nameof(TrendIndicator));
            }
        }


        /// <summary>
        /// Cảnh báo hiển thị ngay trên dòng nhập ngoại kiểm; không tự tạo hồ sơ lỗi.
        /// </summary>
        public System.Collections.Generic.IReadOnlyList<double> PreviousZScores { get; set; } = Array.Empty<double>();

        public void RefreshTrendIndicator() => OnPropertyChanged(nameof(TrendIndicator));

        public string TrendIndicator
        {
            get
            {
                if (!Model.ZScore.HasValue) return "Chưa có Z-score";
                var values = PreviousZScores.Concat(new[] { Model.ZScore.Value }).ToList();
                var warnings = new System.Collections.Generic.List<string>();
                if (values.Count >= 6)
                {
                    var last6 = values.Skip(values.Count - 6).ToList();
                    if (last6.All(z => z > 0)) warnings.Add("EQA-3: 6 vòng liên tiếp z dương");
                    else if (last6.All(z => z < 0)) warnings.Add("EQA-3: 6 vòng liên tiếp z âm");
                }
                if (values.Count >= 3)
                {
                    var last3 = values.Skip(values.Count - 3).ToList();
                    // Chỉ hiển thị tín hiệu EQA-2 khi kết quả của đợt hiện tại
                    // vẫn vượt ngưỡng cùng phía với ít nhất một kết quả trong 2 đợt gần nhất.
                    // Nếu đợt hiện tại đã đảo chiều/không còn vượt ngưỡng thì đóng tín hiệu cũ.
                    if (last3.Last() > 2.0 && last3.Count(z => z > 2.0) >= 2)
                        warnings.Add("EQA-2: lệch dương 2/3 vòng");
                    else if (last3.Last() < -2.0 && last3.Count(z => z < -2.0) >= 2)
                        warnings.Add("EQA-2: lệch âm 2/3 vòng");
                }
                return warnings.Count > 0 ? string.Join("; ", warnings) : "Không có tín hiệu xu hướng";
            }
        }

        public string ErrorIndicator
        {
            get
            {
                if (string.Equals(Model.Evaluation, "Không đạt", StringComparison.OrdinalIgnoreCase) ||
                    Model.IsDefect == true)
                {
                    if (Model.ZScore.HasValue && Math.Abs(Model.ZScore.Value) >= 3.0)
                        return $"Không đạt – |z| = {Math.Abs(Model.ZScore.Value):0.###} (≥ 3)";
                    return "Không đạt – cần đề nghị tạo lỗi";
                }

                if (string.Equals(Model.Evaluation, "Xem xét", StringComparison.OrdinalIgnoreCase))
                    return Model.ZScore.HasValue
                        ? $"Xem xét – |z| = {Math.Abs(Model.ZScore.Value):0.###} (> 2)"
                        : "Xem xét – cần đánh giá";

                return "—";
            }
        }

        public double? ZScore => Model.ZScore;

        // Status alias (mirrors IsDefect)
        public bool? Status
        {
            get => Model.IsDefect;
            set
            {
                if (Model.IsDefect == value) return;
                Model.IsDefect = value;
                OnPropertyChanged();
            }
        }

        /// <summary>Trạng thái xử lý; không làm thay đổi kết quả đánh giá ngoại kiểm ban đầu.</summary>
        public string ProcessingStatus { get; set; } = "Chưa xem";

        public string DeviceName => Model.IdDeviceNavigation?.Name;
        public string TestName => Model.IdTestNavigation?.Name;

        public string? Notes
        {
            get => Model.Notes;
            set
            {
                Model.Notes = value;
                OnPropertyChanged();
            }
        }

        public string? Evaluation
        {
            get => Model.Evaluation;
            set
            {
                if (Model.Evaluation == value)
                    return;

                Model.Evaluation = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Evaluation));
            }
        }
    }
}
