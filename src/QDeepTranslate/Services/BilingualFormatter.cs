namespace QDeepTranslate.Services;

/// <summary>
/// Builds bilingual (song ngữ) output: each paragraph in language A followed by the same paragraph in language B.
/// Modes: "EN/VI" English on top, "VI/EN" Vietnamese on top,
/// "SRC/TGT" source on top / translation below, "TGT/SRC" translation on top / source below, "Off" disabled.
/// </summary>
public static class BilingualFormatter
{
    public const string Off = "Off";
    public const string EnVi = "EN/VI";
    public const string ViEn = "VI/EN";
    public const string SrcTgt = "SRC/TGT";
    public const string TgtSrc = "TGT/SRC";
    public const string TgtEn = "TGT/EN"; // translation on top, English version below
    public const string TgtVi = "TGT/VI"; // translation on top, Vietnamese version below

    private const string NL = "\r\n";

    public static string Normalize(string? mode)
    {
        if (string.Equals(mode?.Trim(), EnVi, StringComparison.OrdinalIgnoreCase)) return EnVi;
        if (string.Equals(mode?.Trim(), ViEn, StringComparison.OrdinalIgnoreCase)) return ViEn;
        if (string.Equals(mode?.Trim(), SrcTgt, StringComparison.OrdinalIgnoreCase)) return SrcTgt;
        if (string.Equals(mode?.Trim(), TgtSrc, StringComparison.OrdinalIgnoreCase)) return TgtSrc;
        if (string.Equals(mode?.Trim(), TgtEn, StringComparison.OrdinalIgnoreCase)) return TgtEn;
        if (string.Equals(mode?.Trim(), TgtVi, StringComparison.OrdinalIgnoreCase)) return TgtVi;
        return Off;
    }

    /// <summary>
    /// For "Dịch/EN" and "Dịch/VN": the language shown under the translation ("en" / "vi"); null for other modes.
    /// The caller passes that version as the "source" (the original text when it already is that language,
    /// otherwise an extra translation into it).
    /// </summary>
    public static string? CompanionLanguage(string? mode) => Normalize(mode) switch
    {
        TgtEn => "en",
        TgtVi => "vi",
        _ => null
    };

    /// <summary>True when an extra translation is needed to show the companion line.</summary>
    public static bool NeedsCompanionTranslation(string? mode, string? sourceLang, string? targetLang)
    {
        string? comp = CompanionLanguage(mode);
        if (comp == null) return false;
        return !string.Equals(sourceLang, comp, StringComparison.OrdinalIgnoreCase) &&
               !string.Equals(targetLang, comp, StringComparison.OrdinalIgnoreCase);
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
        string m = Normalize(mode);
        if ((m != EnVi && m != ViEn) || string.IsNullOrWhiteSpace(detectedSourceLang)) return null;
        var src = detectedSourceLang.Trim().ToLowerInvariant();
        if (src == "en") return "vi";
        if (src == "vi") return "en";
        return null;
    }

    public static string Format(string source, string translation, string? sourceLang, string? targetLang, string? mode)
    {
        if (!IsOn(mode) || string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(translation))
            return translation;

        string m = Normalize(mode);
        bool translationFirst;
        if (m == SrcTgt) translationFirst = false;
        else if (m == TgtSrc || m == TgtEn || m == TgtVi) translationFirst = true;
        else
        {
            var (top, _) = GetLanguages(m);
            // The translation goes on top only when it is in the "top" language and the source is not.
            translationFirst = string.Equals(targetLang, top, StringComparison.OrdinalIgnoreCase) &&
                               !string.Equals(sourceLang, top, StringComparison.OrdinalIgnoreCase);
        }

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

    public const string LayoutSpaced = "Spaced";
    public const string LayoutCompact = "Compact";

    public static bool IsCompact(string? layout) =>
        string.Equals(layout?.Trim(), LayoutCompact, StringComparison.OrdinalIgnoreCase);

    /// <summary>Removes empty lines so paragraphs follow each other directly (line breaks are kept).</summary>
    public static string RemoveBlankLines(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n')
            .Where(l => l.Trim().Length > 0);
        return string.Join(NL, lines);
    }

    /// <summary>Applies the chosen copy/replace layout to a text.</summary>
    public static string ApplyLayout(string text, string? layout) =>
        IsCompact(layout) ? RemoveBlankLines(text) : text;

    private static List<string> SplitParagraphs(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToList();
}
