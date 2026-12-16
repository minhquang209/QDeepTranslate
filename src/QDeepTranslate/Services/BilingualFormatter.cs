namespace QDeepTranslate.Services;

/// <summary>
/// Builds bilingual (song ngữ) output: each paragraph in language A followed by the same paragraph in language B.
/// Mode "EN/VI" puts English on top, "VI/EN" puts Vietnamese on top. "Off" disables it.
/// </summary>
public static class BilingualFormatter
{
    public const string Off = "Off";
    public const string EnVi = "EN/VI";
    public const string ViEn = "VI/EN";

    private const string NL = "\r\n";

    public static string Normalize(string? mode)
    {
        if (string.Equals(mode?.Trim(), EnVi, StringComparison.OrdinalIgnoreCase)) return EnVi;
        if (string.Equals(mode?.Trim(), ViEn, StringComparison.OrdinalIgnoreCase)) return ViEn;
        return Off;
    }

    public static bool IsOn(string? mode) => Normalize(mode) != Off;

    /// <summary>Returns (top language, bottom language) codes for the mode.</summary>
    public static (string Top, string Bottom) GetLanguages(string? mode) =>
        Normalize(mode) == ViEn ? ("vi", "en") : ("en", "vi");

    /// <summary>
    /// Target language implied by the bilingual pair: EN source → VI, VI source → EN.
    /// Returns null when the source language is outside the pair (keep normal routing).
    /// </summary>
    public static string? ResolveTarget(string? mode, string? detectedSourceLang)
    {
        if (!IsOn(mode) || string.IsNullOrWhiteSpace(detectedSourceLang)) return null;
        var src = detectedSourceLang.Trim().ToLowerInvariant();
        if (src == "en") return "vi";
        if (src == "vi") return "en";
        return null;
    }

    public static string Format(string source, string translation, string? sourceLang, string? targetLang, string? mode)
    {
        if (!IsOn(mode) || string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(translation))
            return translation;

        var (top, _) = GetLanguages(mode);
        // The translation goes on top only when it is in the "top" language and the source is not.
        bool translationFirst = string.Equals(targetLang, top, StringComparison.OrdinalIgnoreCase) &&
                                !string.Equals(sourceLang, top, StringComparison.OrdinalIgnoreCase);

        string first = translationFirst ? translation : source;
        string second = translationFirst ? source : translation;

        var firstParas = SplitParagraphs(first);
        var secondParas = SplitParagraphs(second);

        if (firstParas.Count > 0 && firstParas.Count == secondParas.Count)
        {
            var pairs = firstParas.Select((p, i) => p + NL + secondParas[i]);
            return string.Join(NL + NL, pairs);
        }

        // Paragraph counts differ (engine merged/split lines): show the two blocks one after the other.
        return string.Join(NL, firstParas) + NL + NL + string.Join(NL, secondParas);
    }

    private static List<string> SplitParagraphs(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToList();
}
