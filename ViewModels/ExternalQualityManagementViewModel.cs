using Microsoft.EntityFrameworkCore;
using QC_Management.Models;
using QC_Management.Services;
using System;
using System.Globalization;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace QC_Management.ViewModels
{
    public class ExternalQualityManagementViewModel : BaseViewModel
    {
        private readonly ExternalErrorSuggestionService _suggestionService = new();

        public ObservableCollection<ExternalResult> SuggestedResults { get; } = new();
        public ObservableCollection<ExternalError> ExternalErrors { get; } = new();
        public ObservableCollection<ExternalCorrectiveAction> CorrectiveActions { get; } = new();

        public sealed class ErrorFilterOption
        {
            public int? Id { get; set; }
            public string Name { get; set; } = "";
        }

        private List<ExternalError> _allErrors = new();
        private bool _updatingFilters;
        public ObservableCollection<ErrorFilterOption> ErrorDevices { get; } = new();
        public ObservableCollection<ErrorFilterOption> ErrorRounds { get; } = new();
        private ErrorFilterOption? _errorDevice;
        private ErrorFilterOption? _errorRound;
        public ErrorFilterOption? ErrorDevice
        {
            get => _errorDevice;
            set
            {
                if (_errorDevice == value) return;
                _errorDevice = value; OnPropertyChanged();
                if (!_updatingFilters) { RebuildRoundFilters(); ApplyErrorFilters(); }
            }
        }
        public ErrorFilterOption? ErrorRound
        {
            get => _errorRound;
            set
            {
                if (_errorRound == value) return;
                _errorRound = value; OnPropertyChanged();
                if (!_updatingFilters) ApplyErrorFilters();
            }
        }
        public ICommand ClearErrorFiltersCommand { get; }
        public ICommand PrintErrorListCommand { get; }
        private static string RoundLabel(ExternalError e)
        {
            var r = e.ExternalResult;
            return $"{r.ExternalProgram?.Year} · {r.ExternalProgram?.Name} · {r.ExternalRound?.RoundCode ?? r.Batch ?? "Không rõ đợt"}";
        }
        private IEnumerable<ExternalError> DeviceFilteredErrors() =>
            _allErrors.Where(e => ErrorDevice?.Id == null || e.ExternalResult.IdDevice == ErrorDevice.Id);

        private void RebuildRoundFilters()
        {
            var old = ErrorRound?.Id;
            _updatingFilters = true;
            try
            {
                ErrorRounds.Clear();
                ErrorRounds.Add(new ErrorFilterOption { Name = "Tất cả đợt" });
                foreach (var g in DeviceFilteredErrors().Where(e => e.ExternalResult.ExternalRoundId.HasValue).GroupBy(e => e.ExternalResult.ExternalRoundId!.Value).OrderBy(g => RoundLabel(g.First())))
                    ErrorRounds.Add(new ErrorFilterOption { Id = g.Key, Name = RoundLabel(g.First()) });
                ErrorRound = ErrorRounds.FirstOrDefault(r => r.Id == old) ?? ErrorRounds[0];
            }
            finally { _updatingFilters = false; }
        }

        private void RefreshErrorFilters(int? deviceId, int? roundId, int? selectedId)
        {
            _updatingFilters = true;
            try
            {
                ErrorDevices.Clear();
                ErrorDevices.Add(new ErrorFilterOption { Name = "Tất cả thiết bị" });
                foreach (var g in _allErrors.Where(e => e.ExternalResult.IdDevice.HasValue).GroupBy(e => e.ExternalResult.IdDevice!.Value).OrderBy(g => g.First().ExternalResult.IdDeviceNavigation?.Name))
                    ErrorDevices.Add(new ErrorFilterOption { Id = g.Key, Name = g.First().ExternalResult.IdDeviceNavigation?.Name ?? $"Thiết bị {g.Key}" });
                ErrorDevice = ErrorDevices.FirstOrDefault(d => d.Id == deviceId) ?? ErrorDevices[0];
                _errorRound = new ErrorFilterOption { Id = roundId };
            }
            finally { _updatingFilters = false; }
            RebuildRoundFilters();
            ApplyErrorFilters(selectedId);
        }

        private void ApplyErrorFilters(int? selectedId = null)
        {
            selectedId ??= SelectedError?.Id;
            var rows = DeviceFilteredErrors().Where(e => ErrorRound?.Id == null || e.ExternalResult.ExternalRoundId == ErrorRound.Id).ToList();
            SelectedError = null;
            ExternalErrors.Clear();
            foreach (var error in rows) ExternalErrors.Add(error);
            SelectedError = ExternalErrors.FirstOrDefault(e => e.Id == selectedId) ?? ExternalErrors.FirstOrDefault();
            CommandManager.InvalidateRequerySuggested();
        }

        private void PrintErrorList()
        {
            if (ExternalErrors.Count == 0) return;
            try
            {
                var table = new DataTable("ExternalErrorList");
                foreach (var key in new[] { "STT", "DetectedAt", "Program", "Round", "Device", "Test", "Result", "ZScore", "Description", "Status" })
                    table.Columns.Add(key, typeof(string));
                int n = 0;
                foreach (var error in ExternalErrors)
                {
                    var r = error.ExternalResult;
                    var description = string.Join(Environment.NewLine, new[] { error.ErrorType, error.Description }.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct());
                    table.Rows.Add((++n).ToString(), error.DetectedAt.ToString("dd/MM/yyyy HH:mm"), r.ExternalProgram == null ? "" : $"{r.ExternalProgram.Name} ({r.ExternalProgram.Year})", r.ExternalRound?.RoundCode ?? r.Batch ?? "", r.IdDeviceNavigation?.Name ?? "", r.IdTestNavigation?.Name ?? "", r.TempResult ?? "", r.ZScore?.ToString("0.###") ?? "", description, error.Status);
                }
                var scope = $"Thiết bị: {ErrorDevice?.Name ?? "Tất cả thiết bị"} | Đợt: {ErrorRound?.Name ?? "Tất cả đợt"} | Tổng số: {table.Rows.Count} hồ sơ";
                var window = new QC_Management.Views.ExternalErrorListReportWindow(table, scope);
                var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
                if (owner != null) window.Owner = owner;
                window.ShowDialog();
            }
            catch (Exception ex) { MessageBox.Show("Không thể mở báo cáo danh sách lỗi: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private ExternalResult? _selectedSuggestedResult;
        public ExternalResult? SelectedSuggestedResult
        {
            get => _selectedSuggestedResult;
            set
            {
                if (_selectedSuggestedResult == value) return;
                _selectedSuggestedResult = value;
                ReviewCloseComment = string.Empty;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SuggestedErrorText));
                if (value != null)
                {
                    ErrorType = value.Evaluation == "Không đạt" || value.IsDefect == true
                        ? "Kết quả ngoại kiểm không đạt"
                        : !string.IsNullOrWhiteSpace(value.TrendWarning) ? "Cảnh báo xu hướng ngoại kiểm" : "Kết quả ngoại kiểm cần xem xét";
                    ErrorDescription = BuildSuggestedErrorDescription(value);
                }
                else
                {
                    ErrorDescription = string.Empty;
                }
            }
        }

        private ExternalError? _selectedError;
        public ExternalError? SelectedError
        {
            get => _selectedError;
            set
            {
                if (_selectedError == value) return;
                _selectedError = value;
                OnPropertyChanged();
                _ = LoadCorrectiveActionsAsync();
            }
        }

        private ExternalCorrectiveAction? _selectedAction;
        public ExternalCorrectiveAction? SelectedAction
        {
            get => _selectedAction;
            set
            {
                if (_selectedAction == value) return;
                _selectedAction = value;
                OnPropertyChanged();
                if (value != null)
                {
                    RootCause = value.RootCause ?? string.Empty;
                    ImmediateCorrection = value.ImmediateCorrection ?? string.Empty;
                    CorrectiveActionText = value.CorrectiveActionText ?? string.Empty;
                    PreventiveAction = value.PreventiveAction ?? string.Empty;
                    EffectivenessEvidence = value.EffectivenessEvidence ?? string.Empty;
                    ActionStatus = value.Status;
                    ReviewComment = value.ReviewComment ?? string.Empty;
                }
            }
        }


        public string SuggestedErrorText =>
            SelectedSuggestedResult == null ? string.Empty :
            BuildSuggestedErrorDescription(SelectedSuggestedResult);

        private static string BuildSuggestedErrorDescription(ExternalResult result) =>
            ExternalErrorSuggestionService.BuildDescription(result);

        private string _reviewCloseComment = string.Empty;
        public string ReviewCloseComment
        {
            get => _reviewCloseComment;
            set { _reviewCloseComment = value; OnPropertyChanged(); }
        }

        private string _errorType = "Kết quả ngoại kiểm không đạt";
        public string ErrorType { get => _errorType; set { _errorType = value; OnPropertyChanged(); } }

        private string _errorDescription = string.Empty;
        public string ErrorDescription { get => _errorDescription; set { _errorDescription = value; OnPropertyChanged(); } }

        private string _rootCause = string.Empty;
        public string RootCause { get => _rootCause; set { _rootCause = value; OnPropertyChanged(); } }

        private string _immediateCorrection = string.Empty;
        public string ImmediateCorrection { get => _immediateCorrection; set { _immediateCorrection = value; OnPropertyChanged(); } }

        private string _correctiveActionText = string.Empty;
        public string CorrectiveActionText { get => _correctiveActionText; set { _correctiveActionText = value; OnPropertyChanged(); } }

        private string _preventiveAction = string.Empty;
        public string PreventiveAction { get => _preventiveAction; set { _preventiveAction = value; OnPropertyChanged(); } }

        private string _effectivenessEvidence = string.Empty;
        public string EffectivenessEvidence { get => _effectivenessEvidence; set { _effectivenessEvidence = value; OnPropertyChanged(); } }

        private string _actionStatus = "Đang xử lý";
        public string ActionStatus { get => _actionStatus; set { _actionStatus = value; OnPropertyChanged(); } }

        public ICommand LoadedCommand { get; }
        public ICommand RefreshCommand { get; }
        public ICommand ConfirmCreateErrorCommand { get; }
        public ICommand CloseReviewAsPassedCommand { get; }
        public ICommand SaveActionCommand { get; }
        public ICommand NewActionCommand { get; }
        public ICommand CloseErrorCommand { get; }
        public ICommand PrintActionCommand { get; }
        public ICommand ApproveActionCommand { get; }
        public ICommand RequestRevisionCommand { get; }

        // Tài khoản có vai trò Quản lý hoặc Admin được xem xét/phê duyệt.
        public bool IsManagementUser
        {
            get
            {
                var roleName = UserManager.Instance?.CurrentUser?.RoleNavigation?.DisplayName?.Trim();
                return string.Equals(roleName, "Quản lý", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(roleName, "Admin", StringComparison.OrdinalIgnoreCase);
            }
        }

        private string _reviewComment = string.Empty;
        public string ReviewComment { get => _reviewComment; set { _reviewComment = value; OnPropertyChanged(); } }

        public ExternalQualityManagementViewModel()
        {
            ClearErrorFiltersCommand = new RelayCommand<object>(_ => true, _ => { ErrorDevice = ErrorDevices.FirstOrDefault(); ErrorRound = ErrorRounds.FirstOrDefault(); });
            PrintErrorListCommand = new RelayCommand<object>(_ => ExternalErrors.Count > 0, _ => PrintErrorList());
            LoadedCommand = new RelayCommand<object>(_ => true, async _ => await LoadAllAsync());
            RefreshCommand = new RelayCommand<object>(_ => true, async _ => await LoadAllAsync());
            ConfirmCreateErrorCommand = new RelayCommand<object>(
                _ => SelectedSuggestedResult != null,
                async _ => await ConfirmCreateErrorAsync());
            CloseReviewAsPassedCommand = new RelayCommand<object>(
                _ => SelectedSuggestedResult != null &&
                     string.Equals(SelectedSuggestedResult.Evaluation, "Xem xét", StringComparison.OrdinalIgnoreCase),
                async _ => await CloseReviewAsPassedAsync());
            SaveActionCommand = new RelayCommand<object>(
                _ => SelectedError != null,
                async _ => await SaveActionAsync());
            NewActionCommand = new RelayCommand<object>(
                _ => SelectedError != null && SelectedError.Status != "Đã đóng" && SelectedError.Status != "Đã khắc phục",
                _ => ClearActionEditor());
            CloseErrorCommand = new RelayCommand<object>(
                _ => SelectedError != null,
                async _ => await CloseErrorAsync());
            ApproveActionCommand = new RelayCommand<object>(
                _ => IsManagementUser && SelectedAction != null &&
                     SelectedAction.Status == "Chờ đánh giá" &&
                     SelectedAction.ApprovalStatus != "Đã phê duyệt",
                async _ => await ReviewActionAsync(true));
            RequestRevisionCommand = new RelayCommand<object>(
                _ => IsManagementUser && SelectedAction != null &&
                     SelectedAction.Status == "Chờ đánh giá",
                async _ => await ReviewActionAsync(false));
            PrintActionCommand = new RelayCommand<object>(
                _ => SelectedError != null && SelectedAction != null,
                _ => PrintSelectedAction());
        }

        private async Task LoadAllAsync()
        {
            try
            {
                var suggestions = await _suggestionService.GetSuggestedResultsAsync();
                SuggestedResults.Clear();
                foreach (var item in suggestions) SuggestedResults.Add(item);

                using var db = new QcManagmentContext();
                var errors = await db.ExternalErrors
                    .AsNoTracking()
                    .Include(e => e.ExternalResult).ThenInclude(r => r.IdTestNavigation)
                    .Include(e => e.ExternalResult).ThenInclude(r => r.IdDeviceNavigation)
                    .Include(e => e.ExternalResult).ThenInclude(r => r.ExternalProgram)
                    .Include(e => e.ExternalResult).ThenInclude(r => r.ExternalRound)
                    .OrderByDescending(e => e.DetectedAt)
                    .ToListAsync();

                var selectedErrorId = SelectedError?.Id;
                var deviceId = ErrorDevice?.Id;
                var roundId = ErrorRound?.Id;
                _allErrors = errors;
                RefreshErrorFilters(deviceId, roundId, selectedErrorId);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể tải dữ liệu lỗi ngoại kiểm: {ex.Message}",
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task CloseReviewAsPassedAsync()
        {
            var result = SelectedSuggestedResult;
            if (result == null) return;
            if (!string.Equals(result.Evaluation, "Xem xét", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("Chỉ sử dụng thao tác này cho kết quả đang ở mức Xem xét.",
                    "Không phù hợp", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(ReviewCloseComment))
            {
                MessageBox.Show("Bắt buộc nhập lý do/nhận xét trước khi xác nhận đạt và đóng đánh giá.",
                    "Thiếu nhận xét", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var reviewer = UserManager.Instance?.CurrentUser?.DisplayName;
            if (string.IsNullOrWhiteSpace(reviewer))
            {
                MessageBox.Show("Không xác định được tài khoản đang đăng nhập.",
                    "Không thể đóng đánh giá", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (MessageBox.Show("Xác nhận kết quả này đạt sau khi xem xét và đóng đánh giá?\n\n" +
                                ReviewCloseComment.Trim(), "Xác nhận đóng đánh giá",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                using var db = new QcManagmentContext();
                var alreadyClosed = await db.ExternalResultReviews.AnyAsync(review =>
                    review.ExternalResultId == result.Id && review.Decision == "Đã đóng - Đạt");
                if (alreadyClosed)
                {
                    await LoadAllAsync();
                    return;
                }

                db.ExternalResultReviews.Add(new ExternalResultReview
                {
                    ExternalResultId = result.Id,
                    Decision = "Đã đóng - Đạt",
                    Comment = ReviewCloseComment.Trim(),
                    ReviewedBy = reviewer,
                    ReviewedAt = DateTime.Now
                });
                await db.SaveChangesAsync();
                ReviewCloseComment = string.Empty;
                SelectedSuggestedResult = null;
                MessageBox.Show("Đã lưu nhận xét và đóng đánh giá. Không tạo hồ sơ lỗi ngoại kiểm.",
                    "Đã đóng đánh giá", MessageBoxButton.OK, MessageBoxImage.Information);
                await LoadAllAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể đóng đánh giá: {ex.Message}",
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task ConfirmCreateErrorAsync()
        {
            if (SelectedSuggestedResult == null) return;

            var result = SelectedSuggestedResult;
            var testName = result.IdTestNavigation?.Name ?? "Xét nghiệm";
            var isReviewResult = string.Equals(
                result.Evaluation, "Xem xét", StringComparison.OrdinalIgnoreCase);

            var message = isReviewResult
                ? $"Kết quả {testName} đang ở mức Xem xét. Bạn xác nhận đây là sự không phù hợp và chuyển thành hồ sơ lỗi?\n" +
                  $"Kết quả: {result.TempResult ?? "(trống)"}\nZ-score: {result.ZScore?.ToString("+0.###;-0.###;0", CultureInfo.InvariantCulture) ?? "Không có"}"
                : $"Xác nhận tạo lỗi ngoại kiểm cho {testName}?\n" +
                  $"Kết quả: {result.TempResult ?? "(trống)"}\n" +
                  $"Đánh giá: {result.Evaluation ?? "Không đạt"}";

            if (MessageBox.Show(message, "Xác nhận tạo lỗi",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                var user = UserManager.Instance?.CurrentUser?.DisplayName;
                var description = string.IsNullOrWhiteSpace(ErrorDescription)
                    ? BuildSuggestedErrorDescription(result)
                    : ErrorDescription.Trim();
                var created = await _suggestionService.ConfirmCreateErrorAsync(
                    result.Id, user, ErrorType, description);

                MessageBox.Show(created
                    ? "Đã tạo hồ sơ lỗi ngoại kiểm."
                    : "Kết quả này đã được tạo hồ sơ lỗi trước đó.",
                    "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);

                ErrorDescription = string.Empty;
                await LoadAllAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể tạo hồ sơ lỗi: {ex.Message}",
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task LoadCorrectiveActionsAsync()
        {
            CorrectiveActions.Clear();
            SelectedAction = null;
            ClearActionEditor();

            var errorId = SelectedError?.Id;
            if (!errorId.HasValue) return;

            try
            {
                using var db = new QcManagmentContext();
                var actions = await db.ExternalCorrectiveActions
                    .AsNoTracking()
                    .Where(a => a.ExternalErrorId == errorId.Value)
                    .OrderByDescending(a => a.CreatedAt)
                    .ToListAsync();

                if (SelectedError?.Id != errorId) return;
                CorrectiveActions.Clear();
                foreach (var action in actions) CorrectiveActions.Add(action);
                if (CorrectiveActions.Count > 0)
                    LoadActionEditor(CorrectiveActions[0]);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể tải phiếu hành động khắc phục: {ex.Message}",
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadActionEditor(ExternalCorrectiveAction action)
        {
            SelectedAction = action;
            RootCause = action.RootCause ?? string.Empty;
            ImmediateCorrection = action.ImmediateCorrection ?? string.Empty;
            CorrectiveActionText = action.CorrectiveActionText ?? string.Empty;
            PreventiveAction = action.PreventiveAction ?? string.Empty;
            EffectivenessEvidence = action.EffectivenessEvidence ?? string.Empty;
            ActionStatus = action.Status;
            ReviewComment = action.ReviewComment ?? string.Empty;
        }

        private void ClearActionEditor()
        {
            SelectedAction = null;
            RootCause = string.Empty;
            ImmediateCorrection = string.Empty;
            CorrectiveActionText = string.Empty;
            PreventiveAction = string.Empty;
            EffectivenessEvidence = string.Empty;
            ActionStatus = "Đang xử lý";
            ReviewComment = string.Empty;
        }

        private async Task SaveActionAsync()
        {
            if (SelectedError == null) return;
            if (SelectedError.Status == "Đã đóng" || SelectedAction?.ApprovalStatus == "Đã phê duyệt" || (ActionStatus != "Đang xử lý" && ActionStatus != "Chờ đánh giá"))
            {
                MessageBox.Show("Không thể sửa phiếu đã phê duyệt hoặc hồ sơ đã đóng.",
                    "Không thể lưu", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(RootCause) ||
                string.IsNullOrWhiteSpace(CorrectiveActionText))
            {
                MessageBox.Show("Vui lòng nhập nguyên nhân, hành động khắc phục.",
                    "Thiếu thông tin", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                using var db = new QcManagmentContext();
                ExternalCorrectiveAction entity;

                if (SelectedAction == null)
                {
                    entity = new ExternalCorrectiveAction
                    {
                        ExternalErrorId = SelectedError.Id,
                        CreatedAt = DateTime.Now,
                        CreatedBy = UserManager.Instance?.CurrentUser?.DisplayName
                    };
                    db.ExternalCorrectiveActions.Add(entity);
                }
                else
                {
                    entity = await db.ExternalCorrectiveActions
                        .FirstOrDefaultAsync(a => a.Id == SelectedAction.Id)
                        ?? throw new InvalidOperationException("Không tìm thấy phiếu hành động khắc phục.");
                }

                entity.RootCause = RootCause.Trim();
                entity.ImmediateCorrection = ImmediateCorrection.Trim();
                entity.CorrectiveActionText = CorrectiveActionText.Trim();
                entity.PreventiveAction = string.IsNullOrWhiteSpace(PreventiveAction) ? null : PreventiveAction.Trim();
                entity.EffectivenessEvidence = string.IsNullOrWhiteSpace(EffectivenessEvidence) ? null : EffectivenessEvidence.Trim();
                entity.Status = ActionStatus;

                if (entity.Status == "Chờ đánh giá")
                {
                    entity.ApprovalStatus = "Chờ phê duyệt";
                    entity.ApprovedAt = null;
                    entity.ApprovedBy = null;
                    entity.ReviewComment = null;
                }
                else if (entity.Status != "Đã hoàn tất")
                {
                    entity.ApprovalStatus = "Chưa gửi duyệt";
                    entity.ApprovedAt = null;
                    entity.ApprovedBy = null;
                    entity.ReviewComment = null;
                }

                // Đồng bộ trạng thái hồ sơ lỗi để hiển thị tại mục 2.
                var errorEntity = await db.ExternalErrors.FirstAsync(e => e.Id == SelectedError.Id);
                errorEntity.Status = entity.Status == "Chờ đánh giá"
                    ? "Chờ phê duyệt"
                    : "Đang xử lý";

                await db.SaveChangesAsync();
                SelectedError.Status = errorEntity.Status;
                OnPropertyChanged(nameof(ExternalErrors));
                MessageBox.Show("Đã lưu phiếu hành động khắc phục.", "Thông báo",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                await LoadCorrectiveActionsAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể lưu phiếu: {ex.Message}",
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        private async Task ReviewActionAsync(bool approve)
        {
            if (!IsManagementUser)
            {
                MessageBox.Show("Chỉ tài khoản có vai trò Quản lý hoặc Admin mới được xem xét/phê duyệt phiếu.",
                    "Không đủ quyền", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (SelectedAction == null) return;
            var currentUser = UserManager.Instance?.CurrentUser?.DisplayName;
            if (string.IsNullOrWhiteSpace(currentUser))
            {
                MessageBox.Show("Không xác định được tài khoản đang đăng nhập.", "Không thể phê duyệt",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (string.Equals(currentUser, SelectedAction.CreatedBy, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("Người lập phiếu không được tự xem xét/phê duyệt phiếu của mình.",
                    "Không đủ điều kiện", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (approve && (string.IsNullOrWhiteSpace(SelectedAction.RootCause) ||
                            string.IsNullOrWhiteSpace(SelectedAction.CorrectiveActionText)))
            {
                MessageBox.Show("Chỉ phê duyệt khi phiếu đã có nguyên nhân và hành động khắc phục.",
                    "Thiếu thông tin", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var actionText = approve ? "phê duyệt" : "yêu cầu bổ sung";
            if (MessageBox.Show($"Xác nhận {actionText} phiếu hành động khắc phục này?",
                "Xem xét phiếu", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                using var db = new QcManagmentContext();
                var entity = await db.ExternalCorrectiveActions.FirstAsync(a => a.Id == SelectedAction.Id);
                if (entity.Status != "Chờ đánh giá" || entity.ApprovalStatus == "Đã phê duyệt")
                    throw new InvalidOperationException("Phiếu không còn chờ phê duyệt.");
                if (!approve && string.IsNullOrWhiteSpace(ReviewComment))
                    throw new InvalidOperationException("Cần nhập lý do yêu cầu bổ sung.");
                entity.ReviewComment = string.IsNullOrWhiteSpace(ReviewComment) ? null : ReviewComment.Trim();
                entity.ReviewedBy = currentUser;
                entity.ReviewedAt = DateTime.Now;
                if (approve)
                {
                    entity.ApprovalStatus = "Đã phê duyệt";
                    entity.ApprovedBy = currentUser;
                    entity.ApprovedAt = DateTime.Now;
                    entity.Status = "Đã hoàn tất";
                }
                else
                {
                    entity.ApprovalStatus = "Yêu cầu bổ sung";
                    entity.ApprovedBy = null;
                    entity.ApprovedAt = null;
                    entity.Status = "Đang xử lý";
                }
                // Đồng bộ trạng thái hồ sơ lỗi sau khi quản lý/admin xem xét.
                var errorEntity = await db.ExternalErrors.FirstAsync(e => e.Id == entity.ExternalErrorId);
                errorEntity.Status = approve ? "Đã khắc phục" : "Đang xử lý";

                await db.SaveChangesAsync();
                SelectedError.Status = errorEntity.Status;
                MessageBox.Show(approve ? "Phiếu đã được phê duyệt." : "Đã chuyển phiếu về trạng thái yêu cầu bổ sung.",
                    "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                await LoadCorrectiveActionsAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể cập nhật trạng thái xem xét: {ex.Message}", "Lỗi",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void PrintSelectedAction()
        {
            if (SelectedError == null || SelectedAction == null) return;
            try
            {
                var window = new QC_Management.Views.ExternalCorrectiveActionReportWindow(
                    SelectedError, SelectedAction);
                var owner = Application.Current?.MainWindow;
                if (owner != null && owner.IsVisible) window.Owner = owner;
                window.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể mở phiếu in: {ex.Message}",
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task CloseErrorAsync()
        {
            if (SelectedError == null) return;
            if (!IsManagementUser || SelectedError.Status != "Đã khắc phục" || !CorrectiveActions.Any(a => a.Status == "Đã hoàn tất" &&
                                             a.ApprovalStatus == "Đã phê duyệt"))
            {
                MessageBox.Show("Chỉ quản lý được đóng lỗi khi phiếu đã hoàn tất và được phê duyệt.",
                    "Chưa đủ điều kiện", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (MessageBox.Show("Xác nhận đóng hồ sơ lỗi ngoại kiểm?",
                    "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                using var db = new QcManagmentContext();
                var entity = await db.ExternalErrors.FirstAsync(e => e.Id == SelectedError.Id);
                if (entity.Status != "Đã khắc phục" || !await db.ExternalCorrectiveActions.AnyAsync(a => a.ExternalErrorId == entity.Id && a.Status == "Đã hoàn tất" && a.ApprovalStatus == "Đã phê duyệt"))
                    throw new InvalidOperationException("Chưa có phiếu được phê duyệt hợp lệ.");
                entity.Status = "Đã đóng";
                await db.SaveChangesAsync();
                await LoadAllAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể đóng hồ sơ lỗi: {ex.Message}",
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
