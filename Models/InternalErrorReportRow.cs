using System;
using System.Collections.Generic;
using System.Linq;
using QC_Management.Services;

namespace QC_Management.Models
{
    // One detail row per ticket. Only the first row carries the incident fields.
    public sealed class InternalErrorReportRow
    {
        public int InternalErrorId { get; init; }
        public string DeviceKey { get; init; } = "";
        public string Device { get; init; } = "";
        public string IncidentState { get; init; } = "";
        public string Number { get; init; } = "";
        public string Recorded { get; init; } = "";
        public string Test { get; init; } = "";
        public string Before { get; init; } = "";
        public string Cause { get; init; } = "";
        public string ActionText { get; init; } = "";
        public string After { get; init; } = "";
        public string Ticket { get; init; } = "";
        public string TicketColor { get; init; } = "";

        private static string Lines(params string?[] values) =>
            string.Join(Environment.NewLine, values.Where(v => !string.IsNullOrWhiteSpace(v)));

        private static string Lot(string? value) => string.IsNullOrWhiteSpace(value) ? "" : $"LOT {value}";

        private static string Reading(Result? result)
        {
            if (result == null) return "—";
            var value = result.ResultType == 1 || result.IdTestNavigation?.TestType == 1
                ? result.QualitativeResult ?? result.TempResult
                : result.Result1?.ToString("0.###") ?? result.TempResult;
            var range = CorrectiveQcEvaluation.RangeText(result);
            return Lines(value ?? "—", string.IsNullOrWhiteSpace(range) ? null : $"({range})");
        }

        private static bool Approved(CorrectiveAction action) =>
            action.ApprovalStatus is "Đã phê duyệt" or "Hoàn thành theo quy trình cũ";

        public static List<InternalErrorReportRow> Build(IEnumerable<InternalError> errors)
        {
            var rows = new List<InternalErrorReportRow>();
            int number = 0;
            foreach (var error in errors.DistinctBy(e => e.Id).OrderBy(e => e.Device?.Name ?? e.ErroneousResult?.IdDeviceNavigation?.Name)
                         .ThenBy(e => e.DeviceId ?? e.Device?.Id ?? e.ErroneousResult?.IdDevice)
                         .ThenByDescending(e => e.CreatedAt).ThenBy(e => e.Id))
            {
                number++;
                var result = error.ErroneousResult;
                var deviceId = error.DeviceId ?? error.Device?.Id ?? result?.IdDevice;
                var device = error.Device?.Name ?? result?.IdDeviceNavigation?.Name ?? (deviceId.HasValue ? $"Thiết bị #{deviceId}" : "Chưa rõ thiết bị");
                var actions = error.CorrectiveActions.OrderBy(a => a.CreatedAt).ThenBy(a => a.Id).ToList();
                // Match the management screen. A successful rerun alone never closes an incident.
                var state = actions.Any(Approved) ? "Hoàn thành"
                    : actions.Any(a => a.ApprovalStatus == "Chờ phê duyệt") ? "Chờ phê duyệt"
                    : actions.Count == 0 ? "Chưa lập phiếu" : "Đang xử lý";
                var lot = CorrectiveQcEvaluation.LotText(result);
                if (string.IsNullOrWhiteSpace(lot)) lot = error.Lot ?? error.ControlInfoDetail?.Lot;
                bool first = true;
                foreach (var action in actions.DefaultIfEmpty())
                {
                    var post = action?.ResolvingResult;
                    var status = action == null ? "Chưa lập phiếu" : Approved(action) ? "Hoàn thành"
                        : action.ApprovalStatus is "Chờ phê duyệt" or "Yêu cầu bổ sung" ? action.ApprovalStatus : "Đang xử lý";
                    rows.Add(new InternalErrorReportRow
                    {
                        InternalErrorId = error.Id,
                        DeviceKey = deviceId?.ToString() ?? device,
                        Device = device,
                        IncidentState = state,
                        Number = first ? number.ToString("D2") : "",
                        Recorded = first ? Lines(error.CreatedAt.ToString("dd/MM/yyyy"), error.CreatedAt.ToString("HH:mm")) : "",
                        Test = first ? Lines(error.Test?.Name ?? result?.IdTestNavigation?.Name, result?.IdLevelNavigation?.Name, Lot(lot)) : "",
                        Before = first ? Lines(Reading(result), string.IsNullOrWhiteSpace(error.WestgardDescription)
                            ? result?.WestgardRule : error.WestgardDescription) : "",
                        Cause = first ? error.Cause ?? "—" : "",
                        ActionText = action == null ? "—" : Lines(action.ActionDescription, action.ActionOwner,
                            action.ActionCompletedAt?.ToString("dd/MM/yyyy HH:mm")),
                        After = Lines(Reading(post), Lot(CorrectiveQcEvaluation.LotText(post)), action?.Outcome),
                        Ticket = Lines(status, action == null ? null : $"Phiếu {action.ActionNumber}"),
                        TicketColor = status switch
                        {
                            "Hoàn thành" => "#DCF4E8",
                            "Chờ phê duyệt" => "#FFF0CF",
                            "Yêu cầu bổ sung" => "#F1E8FF",
                            "Chưa lập phiếu" => "#FDE6E4",
                            _ => "#E4F0FC"
                        }
                    });
                    first = false;
                }
            }
            return rows;
        }
    }
}
