using System.Net.Http;
using QDeepTranslate.Models;
using QDeepTranslate.Services.Engines;

namespace QDeepTranslate.Services;

public sealed class TranslationOrchestrator
{
    private readonly SettingsService _settings;
    private readonly GlossaryService _glossary;
    private readonly Dictionary<string, ITranslationEngine> _engines;
    private readonly AiLlmEngine _aiEngine;
    private readonly HttpClient _http;
    private long _lastWarmUpTicks;

    private readonly Dictionary<string, TranslationResult> _cache = new();
    private readonly LinkedList<string> _cacheOrder = new();
    private readonly object _cacheLock = new();
    private const int MaxCacheEntries = 50;

    public TranslationOrchestrator(SettingsService settings, GlossaryService glossary, HttpClient? httpClient = null)
    {
        _settings = settings;
        _glossary = glossary;
        var http = httpClient ?? CreateHttpClient();
        _http = http;

        var google = new GoogleFreeEngine(http);
        var bing = new BingFreeEngine(http);
        _aiEngine = new AiLlmEngine(http, settings);

        _engines = new Dictionary<string, ITranslationEngine>(StringComparer.OrdinalIgnoreCase)
        {
            ["Google"] = google,
            ["Bing"] = bing,
            ["AI"] = _aiEngine,
            ["Gemini"] = _aiEngine,
            ["OpenAI"] = _aiEngine,
            ["Claude"] = _aiEngine
        };
    }

    public AiLlmEngine AiEngine => _aiEngine;

    public ITranslationEngine GetEngine(string name) =>
        _engines.TryGetValue(name, out var eng) ? eng : _engines["Google"];

    public async Task<TranslationResult> TranslateAsync(
        string sourceText,
        string? explicitEngine = null,
        string? explicitTargetLang = null,
        string sourceLang = "auto",
        CancellationToken ct = default,
        Action<string>? onStatus = null)
    {
        if (string.IsNullOrWhiteSpace(sourceText))
        {
            return new TranslationResult
            {
                Success = true,
                TranslatedText = string.Empty,
                EngineUsed = explicitEngine ?? _settings.Current.ActiveEngine
            };
        }

        string engineName = string.IsNullOrWhiteSpace(explicitEngine)
            ? _settings.Current.ActiveEngine
            : explicitEngine;

        string targetLang = string.IsNullOrWhiteSpace(explicitTargetLang)
            ? LanguageDetector.ResolveTargetLanguage(
                sourceText,
                _settings.Current.PrimaryTargetLanguage,
                _settings.Current.SecondaryTargetLanguage)
            : explicitTargetLang;

        var glossaryMatches = _glossary.FindMatches(sourceText);
        string cacheKey = $"{engineName}|{GetModelCacheSuffix(engineName)}|{sourceLang}|{targetLang}|v{_glossary.Version}|{sourceText}";

        if (TryGetCached(cacheKey, out var cached))
            return cached;

        var request = new TranslationRequest
        {
            Text = sourceText,
            SourceLanguage = sourceLang,
            TargetLanguage = targetLang,
            PreferredEngine = engineName,
            GlossaryMatches = glossaryMatches
        };

        if (string.Equals(engineName, "Priority", StringComparison.OrdinalIgnoreCase))
        {
            var prioritized = await TranslateWithPriorityAsync(request, onStatus, ct);
            // Don't cache a fallback result, so the preferred engine is retried next time
            if (prioritized.Success && !prioritized.UsedFallback)
                AddToCache(cacheKey, prioritized);
            return prioritized;
        }

        var engine = GetEngine(engineName);
        var result = engine is AiLlmEngine ai
            ? await ai.TranslateAsync(request, onStatus, ct)
            : await engine.TranslateAsync(request, ct);

        // Automatic fallback from Google -> Bing if Google fails (e.g. temporary rate limit)
        if (!result.Success && string.Equals(engineName, "Google", StringComparison.OrdinalIgnoreCase))
        {
            var fallback = await _engines["Bing"].TranslateAsync(request, ct);
            if (fallback.Success)
            {
                result = new TranslationResult
                {
                    Success = true,
                    TranslatedText = fallback.TranslatedText,
                    DetectedSourceLanguage = fallback.DetectedSourceLanguage,
                    TargetLanguage = fallback.TargetLanguage,
                    EngineUsed = "Bing (Fallback)",
                    UsedFallback = true,
                    MatchedGlossary = glossaryMatches
                };
            }
        }

        if (result.Success)
        {
            AddToCache(cacheKey, result);
        }

        return result;
    }

    public const int MaxSpreadsheetCells = 300;

    /// <summary>
    /// Translates a block of spreadsheet cells one cell at a time (up to 4 in parallel), so every
    /// translation can be written back into exactly the same cell. Empty cells stay empty.
    /// </summary>
    public async Task<TranslationResult> TranslateCellsAsync(
        string sourceText,
        string? explicitEngine = null,
        string? explicitTargetLang = null,
        CancellationToken ct = default,
        Action<string>? onStatus = null)
    {
        var grid = SpreadsheetText.Parse(sourceText);
        int total = grid.Sum(r => r.Count(c => !string.IsNullOrWhiteSpace(c)));
        if (total == 0)
            return new TranslationResult { Success = true, EngineUsed = explicitEngine ?? _settings.Current.ActiveEngine };

        if (total > MaxSpreadsheetCells)
        {
            return new TranslationResult
            {
                Success = false,
                EngineUsed = explicitEngine ?? _settings.Current.ActiveEngine,
                ErrorMessage = $"Vùng chọn có {total} ô có chữ — tối đa {MaxSpreadsheetCells} ô mỗi lần. Hãy chọn vùng nhỏ hơn."
            };
        }

        // Same target language for the whole block (decided from all the text together)
        string targetLang = string.IsNullOrWhiteSpace(explicitTargetLang)
            ? LanguageDetector.ResolveTargetLanguage(
                sourceText,
                _settings.Current.PrimaryTargetLanguage,
                _settings.Current.SecondaryTargetLanguage)
            : explicitTargetLang;

        var translated = grid.Select(r => r.Select(_ => string.Empty).ToArray()).ToArray();
        var results = new List<TranslationResult>();
        var gate = new SemaphoreSlim(4);
        int done = 0;
        var jobs = new List<Task>();

        for (int r = 0; r < grid.Count; r++)
        {
            for (int c = 0; c < grid[r].Count; c++)
            {
                string cellText = grid[r][c];
                if (string.IsNullOrWhiteSpace(cellText)) continue;
                int row = r, col = c;
                jobs.Add(Task.Run(async () =>
                {
                    await gate.WaitAsync(ct);
                    try
                    {
                        var res = await TranslateAsync(cellText, explicitEngine, targetLang, "auto", ct);
                        lock (results) results.Add(res);
                        translated[row][col] = res.Success ? res.TranslatedText.Trim() : cellText;
                        int n = Interlocked.Increment(ref done);
                        if (total > 1) onStatus?.Invoke($"Đang dịch từng ô Excel... {n}/{total}");
                    }
                    finally
                    {
                        gate.Release();
                    }
                }, ct));
            }
        }

        await Task.WhenAll(jobs);

        var failures = results.Where(x => !x.Success).ToList();
        var firstOk = results.FirstOrDefault(x => x.Success);
        var translatedGrid = translated.Select(row => (IReadOnlyList<string>)row).ToList();
        var sourceGrid = grid.Select(row => (IReadOnlyList<string>)row).ToList();

        if (firstOk == null)
        {
            return new TranslationResult
            {
                Success = false,
                EngineUsed = failures.FirstOrDefault()?.EngineUsed ?? (explicitEngine ?? string.Empty),
                TargetLanguage = targetLang,
                ErrorMessage = failures.FirstOrDefault()?.ErrorMessage ?? "Không dịch được các ô đã chọn."
            };
        }

        // Plain view: one cell per line (rows keep their order)
        string plain = string.Join("\r\n", translatedGrid.SelectMany(r => r).Where(t => !string.IsNullOrWhiteSpace(t)));

        return new TranslationResult
        {
            Success = true,
            TranslatedText = plain,
            DetectedSourceLanguage = LanguageDetector.Detect(sourceText),
            TargetLanguage = targetLang,
            EngineUsed = firstOk.EngineUsed,
            UsedFallback = results.Any(x => x.UsedFallback),
            ErrorMessage = failures.Count > 0 ? $"{failures.Count}/{total} ô không dịch được (giữ nguyên chữ gốc)." : null,
            MatchedGlossary = _glossary.FindMatches(sourceText),
            SourceCells = sourceGrid,
            TranslatedCells = translatedGrid
        };
    }

    /// <summary>
    /// Builds the effective priority chain: the user's list (duplicates/blank removed, unknown names dropped),
    /// with Google appended as a final safety net when it is not already in the list.
    /// </summary>
    public static IReadOnlyList<string> BuildPriorityChain(IEnumerable<string>? priority)
    {
        var known = new[] { "Claude", "Gemini", "OpenAI", "Google", "Bing" };
        var chain = new List<string>();
        foreach (var raw in priority ?? Enumerable.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var name = known.FirstOrDefault(k => string.Equals(k, raw.Trim(), StringComparison.OrdinalIgnoreCase));
            if (name != null && !chain.Contains(name)) chain.Add(name);
        }
        if (!chain.Contains("Google")) chain.Add("Google");
        return chain;
    }

    public IReadOnlyList<string> GetPriorityChain() => BuildPriorityChain(_settings.Current.EnginePriority);

    private async Task<TranslationResult> TranslateWithPriorityAsync(
        TranslationRequest request,
        Action<string>? onStatus,
        CancellationToken ct)
    {
        var chain = GetPriorityChain();
        TranslationResult? lastFailure = null;
        var failedNames = new List<string>();

        foreach (var name in chain)
        {
            ct.ThrowIfCancellationRequested();

            if (AiLlmEngine.IsAiProvider(name) && !_aiEngine.IsProviderConfigured(name))
                continue; // no API key for this provider -> skip silently

            if (failedNames.Count > 0)
                onStatus?.Invoke($"{failedNames[^1]} lỗi, đang chuyển sang {name}...");

            TranslationResult res;
            try
            {
                res = AiLlmEngine.IsAiProvider(name)
                    ? await _aiEngine.TranslateWithProviderAsync(request, name, onStatus, ct)
                    : await _engines[name].TranslateAsync(request, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                res = new TranslationResult
                {
                    Success = false,
                    EngineUsed = name,
                    TargetLanguage = request.TargetLanguage,
                    ErrorMessage = ex.Message
                };
            }

            if (res.Success)
            {
                return new TranslationResult
                {
                    Success = true,
                    TranslatedText = res.TranslatedText,
                    DetectedSourceLanguage = res.DetectedSourceLanguage,
                    TargetLanguage = res.TargetLanguage,
                    EngineUsed = res.EngineUsed,
                    ExtractedSourceText = res.ExtractedSourceText,
                    UsedFallback = failedNames.Count > 0,
                    MatchedGlossary = request.GlossaryMatches
                };
            }

            failedNames.Add(name);
            lastFailure = res;
        }

        return new TranslationResult
        {
            Success = false,
            EngineUsed = "Priority",
            TargetLanguage = request.TargetLanguage,
            ErrorMessage = failedNames.Count == 0
                ? "Không có nguồn dịch nào khả dụng trong danh sách ưu tiên."
                : $"Tất cả nguồn dịch đều lỗi ({string.Join(" → ", failedNames)}). Lỗi cuối: {lastFailure?.ErrorMessage}"
        };
    }

    public async Task<TranslationResult> RewriteAsync(
        string sourceText,
        string? styleKey = null,
        string? targetLangOverride = null,
        CancellationToken ct = default,
        Action<string>? onStatus = null)
    {
        if (string.IsNullOrWhiteSpace(sourceText))
            return new TranslationResult { Success = true, EngineUsed = "Write" };

        string style = string.IsNullOrWhiteSpace(styleKey)
            ? _settings.Current.DefaultRewriteStyle
            : styleKey;

        string langKey = string.IsNullOrWhiteSpace(targetLangOverride) ? "auto" : targetLangOverride.Trim().ToLowerInvariant();
        var glossaryMatches = _glossary.FindMatches(sourceText);
        string cacheKey = $"write|{string.Join(">", _aiEngine.GetProviderChain().Select(GetModelCacheSuffix))}|{style}|{langKey}|v{_glossary.Version}|{sourceText}";

        if (TryGetCached(cacheKey, out var cached))
            return cached;

        var result = await _aiEngine.RewriteAsync(sourceText, style, glossaryMatches, targetLangOverride, ct, onStatus);
        if (result.Success)
            AddToCache(cacheKey, result);

        return result;
    }

    private string GetModelCacheSuffix(string engineName)
    {
        if (string.Equals(engineName, "Priority", StringComparison.OrdinalIgnoreCase))
            return string.Join(">", GetPriorityChain()
                .Where(n => !AiLlmEngine.IsAiProvider(n) || _aiEngine.IsProviderConfigured(n))
                .Select(n => AiLlmEngine.IsAiProvider(n) ? $"{n}:{GetModelCacheSuffix(n)}" : n));

        if (!string.Equals(engineName, "AI", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(engineName, "Gemini", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(engineName, "OpenAI", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(engineName, "Claude", StringComparison.OrdinalIgnoreCase))
        {
            return "-";
        }

        string provider = string.Equals(engineName, "Gemini", StringComparison.OrdinalIgnoreCase) ? "Gemini"
            : string.Equals(engineName, "OpenAI", StringComparison.OrdinalIgnoreCase) ? "OpenAI"
            : string.Equals(engineName, "Claude", StringComparison.OrdinalIgnoreCase) ? "Claude"
            : _settings.Current.AiProvider;

        string model = provider.ToLowerInvariant() switch
        {
            "openai" => _settings.Current.OpenAIModel,
            "claude" => _settings.Current.ClaudeModel,
            _ => _settings.Current.GeminiModel
        };

        return $"{provider}:{model}";
    }

    private bool TryGetCached(string cacheKey, out TranslationResult result)
    {
        lock (_cacheLock)
        {
            if (_cache.TryGetValue(cacheKey, out result!))
            {
                _cacheOrder.Remove(cacheKey);
                _cacheOrder.AddLast(cacheKey);
                return true;
            }
        }
        return false;
    }

    private void AddToCache(string cacheKey, TranslationResult result)
    {
        lock (_cacheLock)
        {
            if (_cache.ContainsKey(cacheKey))
            {
                _cache[cacheKey] = result;
                _cacheOrder.Remove(cacheKey);
                _cacheOrder.AddLast(cacheKey);
                return;
            }

            _cache[cacheKey] = result;
            _cacheOrder.AddLast(cacheKey);
            while (_cacheOrder.Count > MaxCacheEntries && _cacheOrder.First != null)
            {
                _cache.Remove(_cacheOrder.First.Value);
                _cacheOrder.RemoveFirst();
            }
        }
    }

    public async Task<TranslationResult> TranslateImageWithAiAsync(
        byte[] pngBytes,
        string? explicitTargetLang = null,
        CancellationToken ct = default)
    {
        string targetLang = string.IsNullOrWhiteSpace(explicitTargetLang)
            ? _settings.Current.PrimaryTargetLanguage
            : explicitTargetLang;

        var hintGlossary = _glossary.GetAllEntries().Take(20).ToList();
        return await _aiEngine.TranslateImageAsync(pngBytes, targetLang, hintGlossary, ct);
    }

    private static HttpClient CreateHttpClient()
    {
        // One shared, tuned connection pool: compressed responses, connections kept open between translations.
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(4),
            ConnectTimeout = TimeSpan.FromSeconds(6),
            EnableMultipleHttp2Connections = true
        };
        var client = new HttpClient(handler);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) QDeepTranslate/1.0");
        return client;
    }

    /// <summary>
    /// Opens the network connections (DNS + TLS handshake) to the translation services in use, in the background,
    /// so the next translation doesn't pay that setup time. No text or API key is sent. At most once a minute.
    /// </summary>
    public void WarmUpConnections()
    {
        long now = Environment.TickCount64;
        long last = Interlocked.Read(ref _lastWarmUpTicks);
        if (last != 0 && now - last < 60_000) return;
        Interlocked.Exchange(ref _lastWarmUpTicks, now);

        var s = _settings.Current;
        var engines = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { s.ActiveEngine };
        foreach (var e in GetPriorityChain()) engines.Add(e);

        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "https://translate.googleapis.com/" };
        if (engines.Contains("Bing")) hosts.Add("https://api-edge.cognitive.microsofttranslator.com/");
        bool anyAi = engines.Contains("AI") || engines.Contains("Priority");
        if ((anyAi || engines.Contains("Claude")) && _aiEngine.IsProviderConfigured("Claude")) hosts.Add("https://api.anthropic.com/");
        if ((anyAi || engines.Contains("Gemini")) && _aiEngine.IsProviderConfigured("Gemini")) hosts.Add("https://generativelanguage.googleapis.com/");
        if ((anyAi || engines.Contains("OpenAI")) && _aiEngine.IsProviderConfigured("OpenAI") &&
            Uri.TryCreate(s.OpenAIBaseUrl, UriKind.Absolute, out var openAi))
            hosts.Add($"{openAi.Scheme}://{openAi.Authority}/");

        foreach (var host in hosts)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    using var req = new HttpRequestMessage(HttpMethod.Head, host);
                    using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                }
                catch
                {
                    // Warm-up is best effort only
                }
            });
        }
    }
}
