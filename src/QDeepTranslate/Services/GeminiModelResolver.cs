using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace QDeepTranslate.Services;

public static partial class GeminiModelResolver
{
    private static readonly string[] ExcludedKeywords =
    {
        "embedding", "aqa", "imagen", "veo", "tts", "audio",
        "robotics", "computer-use", "deep-research", "learnlm", "gemma",
        "image", "transcribe", "lyria", "nano-banana", "antigravity", "omni", "customtools"
    };

    private static readonly string[] StaticModernFallbacks =
    {
        "gemini-3.5-flash-lite",
        "gemini-flash-lite-latest",
        "gemini-3.1-flash-lite",
        "gemini-2.5-flash-lite",
        "gemini-3.5-flash",
        "gemini-flash-latest"
    };

    public static async Task<IReadOnlyList<string>> GetRankedCandidatesAsync(
        HttpClient http,
        string apiKey,
        string? excludeModel = null,
        CancellationToken ct = default)
    {
        try
        {
            string url = $"https://generativelanguage.googleapis.com/v1beta/models?key={Uri.EscapeDataString(apiKey.Trim())}&pageSize=100";
            using var resp = await http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode)
                return FilterStaticFallbacks(excludeModel);

            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("models", out var modelsArr) || modelsArr.ValueKind != JsonValueKind.Array)
                return FilterStaticFallbacks(excludeModel);

            var capableNames = new List<string>();
            foreach (var item in modelsArr.EnumerateArray())
            {
                if (!item.TryGetProperty("name", out var nameProp)) continue;
                string? name = nameProp.GetString();
                if (string.IsNullOrWhiteSpace(name)) continue;

                bool supportsGen = false;
                if (item.TryGetProperty("supportedGenerationMethods", out var methods) && methods.ValueKind == JsonValueKind.Array)
                {
                    foreach (var m in methods.EnumerateArray())
                    {
                        if (string.Equals(m.GetString(), "generateContent", StringComparison.OrdinalIgnoreCase))
                        {
                            supportsGen = true;
                            break;
                        }
                    }
                }
                if (supportsGen)
                    capableNames.Add(name);
            }

            var ranked = RankFlashCandidates(capableNames, excludeModel);
            return ranked.Count > 0 ? ranked : FilterStaticFallbacks(excludeModel);
        }
        catch
        {
            return FilterStaticFallbacks(excludeModel);
        }
    }

    public static IReadOnlyList<string> RankFlashCandidates(IEnumerable<string> rawModelNames, string? excludeModel = null)
    {
        string cleanExclude = StripModelsPrefix(excludeModel);

        var filtered = rawModelNames
            .Select(StripModelsPrefix)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(n => n.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase))
            .Where(n => !ExcludedKeywords.Any(k => n.Contains(k, StringComparison.OrdinalIgnoreCase)))
            .Where(n => string.IsNullOrEmpty(cleanExclude) || !string.Equals(n, cleanExclude, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return filtered
            .OrderByDescending(ScoreModel)
            .ThenBy(n => n.Length)
            .ToList();
    }

    private static IReadOnlyList<string> FilterStaticFallbacks(string? excludeModel)
    {
        string cleanExclude = StripModelsPrefix(excludeModel);
        return StaticModernFallbacks
            .Where(m => !string.Equals(m, cleanExclude, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static string StripModelsPrefix(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        var s = name.Trim();
        return s.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? s[7..] : s;
    }

    private static long ScoreModel(string name)
    {
        string lower = name.ToLowerInvariant();

        // Prioritize ultra-fast flash-lite alias first for sub-second popup UX
        if (lower == "gemini-flash-lite-latest") return 1_000_000_000;

        var (major, minor) = ParseVersion(lower);
        long score = major * 10_000_000L + minor * 100_000L;

        // Tier preference: flash-lite >> flash > pro > others
        if (lower.Contains("flash-lite")) score += 600_000_000;
        else if (lower == "gemini-flash-latest") score += 450_000_000;
        else if (lower.Contains("flash")) score += 300_000_000;
        else if (lower.Contains("pro")) score += 100_000_000;

        // Prefer stable releases over preview/experimental/dated snapshots
        if (!lower.Contains("preview") && !lower.Contains("exp"))
            score += 5_000;
        if (!DateSuffixRegex().IsMatch(lower))
            score += 1_000;

        // Older 1.x/2.0 models get pushed down
        if (major < 2 || (major == 2 && minor == 0))
            score -= 50_000_000;

        return score;
    }

    private static (int Major, int Minor) ParseVersion(string lower)
    {
        var m = VersionRegex().Match(lower);
        if (!m.Success) return (0, 0);
        int maj = int.TryParse(m.Groups[1].Value, out int a) ? a : 0;
        int min = m.Groups[2].Success && int.TryParse(m.Groups[2].Value, out int b) ? b : 0;
        return (maj, min);
    }

    [GeneratedRegex(@"gemini-(\d+)(?:\.(\d+))?", RegexOptions.IgnoreCase)]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"-\d{3,}$")]
    private static partial Regex DateSuffixRegex();
}
