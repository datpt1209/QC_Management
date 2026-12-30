using System;
using System.Configuration;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace QC_Management.Services
{
    public sealed class GeminiCorrectiveSuggestion
    {
        [JsonPropertyName("rootCause")]
        public string RootCause { get; set; } = string.Empty;

        [JsonPropertyName("correctiveAction")]
        public string CorrectiveAction { get; set; } = string.Empty;

        [JsonPropertyName("preventiveAction")]
        public string PreventiveAction { get; set; } = string.Empty;
    }

    /// <summary>
    /// Calls the Gemini API (gemini-2.5-flash) to suggest root-cause analysis,
    /// corrective actions, and preventive actions for QC Westgard violations.
    /// </summary>
    public sealed class GeminiAssistantService
    {
        private static readonly HttpClient Http = new()
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        private const string ModelId = "gemini-3.5-flash-lite";

        public static string? GetApiKey()
        {
            var envKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
            if (!string.IsNullOrWhiteSpace(envKey))
                return envKey.Trim();

            var appSettingKey = ConfigurationManager.AppSettings["GeminiApiKey"];
            if (!string.IsNullOrWhiteSpace(appSettingKey))
                return appSettingKey.Trim();

            var localKeyFile = System.IO.Path.Combine(AppContext.BaseDirectory, "gemini.key");
            if (System.IO.File.Exists(localKeyFile))
            {
                var fileKey = System.IO.File.ReadAllText(localKeyFile).Trim();
                if (!string.IsNullOrWhiteSpace(fileKey))
                    return fileKey;
            }

            var appDataKeyFile = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "QC_Management",
                "gemini.key");
            if (System.IO.File.Exists(appDataKeyFile))
            {
                var fileKey = System.IO.File.ReadAllText(appDataKeyFile).Trim();
                if (!string.IsNullOrWhiteSpace(fileKey))
                    return fileKey;
            }

            return null;
        }

        public async Task<GeminiCorrectiveSuggestion> SuggestCorrectiveActionAsync(
            string? deviceName,
            string? testName,
            string? lot,
            string? errorResult,
            string? acceptableRange,
            string? westgardRule,
            CancellationToken cancellationToken = default)
        {
            var apiKey = GetApiKey();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException(
                    "Chưa cấu hình GEMINI_API_KEY (biến môi trường) hoặc GeminiApiKey trong App.config.");
            }

            var prompt =
                "Bạn là chuyên gia quản lý chất lượng xét nghiệm y khoa (IQC / Westgard).\n" +
                "Hãy phân tích sự cố nội kiểm sau và đề xuất ngắn gọn, thực tế bằng tiếng Việt:\n" +
                $"- Thiết bị: {deviceName ?? "Không rõ"}\n" +
                $"- Xét nghiệm: {testName ?? "Không rõ"}\n" +
                $"- LOT QC: {lot ?? "Không rõ"}\n" +
                $"- Kết quả lỗi: {errorResult ?? "Không rõ"}\n" +
                $"- Khoảng chấp nhận: {acceptableRange ?? "Không rõ"}\n" +
                $"- Vi phạm Westgard: {westgardRule ?? "Không rõ"}\n\n" +
                "Trả về JSON gồm 3 trường: rootCause (nguyên nhân có thể), correctiveAction (hành động khắc phục ngay), preventiveAction (hành động phòng ngừa tái diễn).";

            var payload = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new[]
                        {
                            new { text = prompt }
                        }
                    }
                },
                generationConfig = new
                {
                    temperature = 0.3,
                    responseMimeType = "application/json",
                    responseSchema = new
                    {
                        type = "OBJECT",
                        properties = new
                        {
                            rootCause = new { type = "STRING" },
                            correctiveAction = new { type = "STRING" },
                            preventiveAction = new { type = "STRING" }
                        },
                        required = new[] { "rootCause", "correctiveAction", "preventiveAction" }
                    }
                }
            };

            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{ModelId}:generateContent?key={Uri.EscapeDataString(apiKey)}";
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };

            using var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Gemini API lỗi ({(int)response.StatusCode}): {responseBody}");
            }

            using var doc = JsonDocument.Parse(responseBody);
            var text = doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();

            if (string.IsNullOrWhiteSpace(text))
            {
                throw new InvalidOperationException("Gemini API không trả về nội dung.");
            }

            var suggestion = JsonSerializer.Deserialize<GeminiCorrectiveSuggestion>(text);
            return suggestion ?? new GeminiCorrectiveSuggestion();
        }
    }
}
