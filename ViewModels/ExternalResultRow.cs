using System;
using System.Globalization;
using QC_Management.Models;

namespace QC_Management.ViewModels
{
    // Thin row VM that wraps ExternalResult and raises property notifications.
    public class ExternalResultRow : BaseViewModel
    {
        public ExternalResult Model { get; }

        public ExternalResultRow(ExternalResult model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
        }

        public int Id => Model.Id;

        public string ExternalProgramName => Model.ExternalProgram?.Name;

        public string Batch
        {
            get => Model.Batch;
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

        // SigmaP stored as string (user input)
        // defensive getters to avoid runtime cast issues
        public string? SigmaP
        {
            get => Model.SigmaP?.ToString(CultureInfo.InvariantCulture);
            set
            {
                // parse user input back to numeric stored in model
                if (double.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var d))
                {
                    if (Model.SigmaP == d) return;
                    Model.SigmaP = d;
                }
                else
                {
                    if (Model.SigmaP == null && string.IsNullOrWhiteSpace(value)) return;
                    Model.SigmaP = null;
                }
                Model.ApplyReferenceEvaluation();
                OnPropertyChanged();
                OnPropertyChanged(nameof(ZScore));
                OnPropertyChanged(nameof(Status));
                OnPropertyChanged(nameof(ErrorIndicator));
            }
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
                : Model.ReferenceValue?.ToString(CultureInfo.InvariantCulture);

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
                    if (double.TryParse(
                            value,
                            NumberStyles.Any,
                            CultureInfo.InvariantCulture,
                            out var numericValue))
                    {
                        if (Model.ReferenceValue == numericValue)
                            return;

                        Model.ReferenceValue = numericValue;
                    }
                    else
                    {
                        Model.ReferenceValue = null;
                    }
                }

                Model.ApplyReferenceEvaluation();

                OnPropertyChanged();
                OnPropertyChanged(nameof(ZScore));
                OnPropertyChanged(nameof(Status));
                OnPropertyChanged(nameof(ErrorIndicator));
            }
        }


        /// <summary>
        /// Cảnh báo hiển thị ngay trên dòng nhập ngoại kiểm; không tự tạo hồ sơ lỗi.
        /// </summary>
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
