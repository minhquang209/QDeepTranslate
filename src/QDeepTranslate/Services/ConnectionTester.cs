using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace QDeepTranslate.Services;

public sealed record ConnectionTestResult(bool Success, string Message, string? ResolvedModel = null);

public static class ConnectionTester
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    public static async Task<ConnectionTestResult> TestGeminiAsync(
        string apiKey,
        string model,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return new ConnectionTestResult(false, "Chưa nhập Gemini API Key.");

        string cleanKey = apiKey.Trim();
        string requested = string.IsNullOrWhiteSpace(model) ? "auto" : model.Trim();
        var candidates = new List<string>();

        if (!string.Equals(requested, "auto", StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(requested);
        }
        else
        {
            var discovered = await GeminiModelResolver.GetRankedCandidatesAsync(Http, cleanKey, ct: ct);
            candidates.AddRange(discovered.Take(5));
        }

        string probePayload = JsonSerializer.Serialize(new
        {
            contents = new[] { new { parts = new[] { new { text = "Hi" } } } },
            generationConfig = new { maxOutputTokens = 4 }
        });

        var sw = Stopwatch.StartNew();
        bool expandedFallback = false;
        int lastCode = 0;

        try
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                if (ct.IsCancellationRequested) break;

                string candidate = candidates[i];
                string url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(candidate)}:generateContent?key={Uri.EscapeDataString(cleanKey)}";

                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptCts.CancelAfter(TimeSpan.FromSeconds(6));

                HttpResponseMessage resp;
                try
                {
                    using var content = new StringContent(probePayload, Encoding.UTF8, "application/json");
                    resp = await Http.PostAsync(url, content, attemptCts.Token);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    lastCode = 408;
                    if (!expandedFallback)
                    {
                        expandedFallback = true;
                        var discovered = await GeminiModelResolver.GetRankedCandidatesAsync(Http, cleanKey, excludeModel: candidate, ct: ct);
                        foreach (var alt in discovered.Take(5))
                        {
                            if (!candidates.Contains(alt, StringComparer.OrdinalIgnoreCase))
                                candidates.Add(alt);
                        }
                    }
                    continue;
                }

                using (resp)
                {
                    lastCode = (int)resp.StatusCode;

                    if (resp.IsSuccessStatusCode)
                    {
                        sw.Stop();
                        bool autoSwitched = !string.Equals(requested, candidate, StringComparison.OrdinalIgnoreCase);
                        string msg = autoSwitched
                            ? $"OK ({sw.ElapsedMilliseconds} ms) — Tự chọn model khả dụng: {candidate}"
                            : $"OK ({sw.ElapsedMilliseconds} ms) — Sẵn sàng dùng Gemini ({candidate})";
                        return new ConnectionTestResult(true, msg, candidate);
                    }

                    string rawErr = await resp.Content.ReadAsStringAsync(attemptCts.Token);
                    if (lastCode is 401 or 403 || (lastCode == 400 && rawErr.Contains("API_KEY_INVALID", StringComparison.OrdinalIgnoreCase)))
                        return new ConnectionTestResult(false, $"API Key không hợp lệ hoặc bị từ chối (HTTP {lastCode}).");

                    if (lastCode == 429)
                        return new ConnectionTestResult(false, "Vượt giới hạn tạm thời (HTTP 429). Key đúng, thử lại sau ít phút.");

                    bool modelUnavailable = lastCode is 404 or 500 or 503 ||
                        (lastCode == 400 && (rawErr.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
                                             rawErr.Contains("no longer available", StringComparison.OrdinalIgnoreCase) ||
                                             rawErr.Contains("deprecated", StringComparison.OrdinalIgnoreCase)));

                    if (modelUnavailable && !expandedFallback)
                    {
                        expandedFallback = true;
                        var discovered = await GeminiModelResolver.GetRankedCandidatesAsync(Http, cleanKey, excludeModel: candidate, ct: ct);
                        foreach (var alt in discovered.Take(5))
                        {
                            if (!candidates.Contains(alt, StringComparer.OrdinalIgnoreCase))
                                candidates.Add(alt);
                        }
                    }
                    else if (!modelUnavailable)
                    {
                        return new ConnectionTestResult(false, $"Lỗi HTTP {lastCode}.");
                    }
                }
            }

            return new ConnectionTestResult(false, $"Không tìm thấy model khả dụng (HTTP {lastCode}).");
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, $"Lỗi kết nối: {ex.Message}");
        }
    }

    public static async Task<ConnectionTestResult> TestDeepLAsync(
        string apiKey,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return new ConnectionTestResult(false, "Chưa nhập DeepL API Key.");

        string cleanKey = apiKey.Trim();
        string url = cleanKey.EndsWith(":fx", StringComparison.OrdinalIgnoreCase)
            ? "https://api-free.deepl.com/v2/usage"
            : "https://api.deepl.com/v2/usage";

        var sw = Stopwatch.StartNew();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Authorization", $"DeepL-Auth-Key {cleanKey}");

            using var resp = await Http.SendAsync(req, ct);
            sw.Stop();

            if (!resp.IsSuccessStatusCode)
            {
                int code = (int)resp.StatusCode;
                return code is 401 or 403
                    ? new ConnectionTestResult(false, $"DeepL API Key không hợp lệ (HTTP {code}).")
                    : new ConnectionTestResult(false, $"Lỗi DeepL HTTP {code}.");
            }

            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            long count = doc.RootElement.TryGetProperty("character_count", out var c) ? c.GetInt64() : 0;
            long limit = doc.RootElement.TryGetProperty("character_limit", out var l) ? l.GetInt64() : 0;

            return new ConnectionTestResult(true, $"OK ({sw.ElapsedMilliseconds} ms) — Đã dùng {count:N0} / {limit:N0} ký tự");
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, $"Lỗi kết nối: {ex.Message}");
        }
    }

    public static async Task<ConnectionTestResult> TestClaudeAsync(
        string apiKey,
        string model,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return new ConnectionTestResult(false, "Chưa nhập Claude API Key.");

        string cleanModel = string.IsNullOrWhiteSpace(model) || string.Equals(model.Trim(), "auto", StringComparison.OrdinalIgnoreCase)
            ? QDeepTranslate.Services.Engines.AiLlmEngine.ClaudeDefaultModel
            : model.Trim();

        var sw = Stopwatch.StartNew();
        try
        {
            var body = new
            {
                model = cleanModel,
                max_tokens = 16,
                messages = new object[] { new { role = "user", content = "Reply with: OK" } }
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{QDeepTranslate.Services.Engines.AiLlmEngine.ClaudeApiBaseUrl}/messages")
            {
                Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
            };
            req.Headers.Add("x-api-key", apiKey.Trim());
            req.Headers.Add("anthropic-version", QDeepTranslate.Services.Engines.AiLlmEngine.ClaudeApiVersion);

            using var resp = await Http.SendAsync(req, ct);
            string json = await resp.Content.ReadAsStringAsync(ct);
            sw.Stop();

            if (resp.IsSuccessStatusCode)
                return new ConnectionTestResult(true, $"OK ({sw.ElapsedMilliseconds} ms) — Đã xác thực Claude API, model: {cleanModel}", cleanModel);

            int code = (int)resp.StatusCode;
            string detail = QDeepTranslate.Services.Engines.AiLlmEngine.ExtractClaudeError(json);
            return code switch
            {
                401 or 403 => new ConnectionTestResult(false, $"Claude API Key không hợp lệ (HTTP {code})."),
                404 => new ConnectionTestResult(false, $"Không tìm thấy model '{cleanModel}'. Thử claude-haiku-5-5 hoặc claude-sonnet-5-5."),
                400 when detail.Contains("credit", StringComparison.OrdinalIgnoreCase) =>
                    new ConnectionTestResult(false, "Key hợp lệ nhưng tài khoản Anthropic chưa có credit. Nạp credit tại console.anthropic.com."),
                _ => new ConnectionTestResult(false, $"Lỗi Claude HTTP {code}: {detail}")
            };
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, $"Lỗi kết nối: {ex.Message}");
        }
    }

    public static async Task<ConnectionTestResult> TestOpenAiAsync(
        string apiKey,
        string baseUrl,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return new ConnectionTestResult(false, "Chưa nhập OpenAI API Key.");

        string cleanBase = string.IsNullOrWhiteSpace(baseUrl)
            ? "https://api.openai.com/v1"
            : baseUrl.Trim().TrimEnd('/');

        var sw = Stopwatch.StartNew();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{cleanBase}/models");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());

            using var resp = await Http.SendAsync(req, ct);
            sw.Stop();

            if (resp.IsSuccessStatusCode)
                return new ConnectionTestResult(true, $"OK ({sw.ElapsedMilliseconds} ms) — Đã xác thực OpenAI API");

            int code = (int)resp.StatusCode;
            return code is 401 or 403
                ? new ConnectionTestResult(false, $"OpenAI API Key không hợp lệ (HTTP {code}).")
                : new ConnectionTestResult(false, $"Lỗi OpenAI HTTP {code}.");
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, $"Lỗi kết nối: {ex.Message}");
        }
    }
}
