namespace QDeepTranslate.Services;

public readonly record struct LanguageProfile(
    string DominantLanguage,
    bool IsMixed,
    bool HasVietnamese,
    bool HasEnglish);

public static class LanguageDetector
{
    // Unambiguous Vietnamese-only letters (excludes generic Western accented chars like é, à, ö, ü)
    private const string StrictVietnameseChars =
        "ăâđêôơưĂÂĐÊÔƠƯ" +
        "ằắẳẵặầấẩẫậềếểễệồốổỗộờớởỡợừứửữự" +
        "ẰẮẲẴẶẦẤẨẪẬỀẾỂỄỆỒỐỔỖỘỜỚỞỠỢỪỨỬỮỰ" +
        "ạảãẹẻẽịỉĩọỏõụủũỳýỷỹỵ" +
        "ẠẢÃẸẺẼỊỈĨỌỎÕỤỦŨỲÝỶỸỴ";

    private const string AllVietnameseChars =
        StrictVietnameseChars +
        "àáèéìíòóùúỳýÀÁÈÉÌÍÒÓÙÚỲÝ";

    private static readonly HashSet<char> StrictViSet = new(StrictVietnameseChars);
    private static readonly HashSet<char> AllViSet = new(AllVietnameseChars);

    private static readonly HashSet<string> EnglishCueWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "or", "of", "with", "for", "in", "on", "at", "to", "from", "by", "as",
        "is", "are", "was", "were", "be", "been", "have", "has", "had", "do", "does", "did",
        "this", "that", "these", "those", "all", "you", "your", "we", "our", "they", "their",
        "it", "its", "can", "will", "would", "should", "could", "may", "please", "thank", "thanks",
        "help", "check", "send", "like", "need", "want", "see", "open", "close", "use", "using",
        "report", "schedule", "meeting", "details", "visual", "gallery", "screens", "screen",
        "settings", "applied", "fixes", "self", "audit", "light", "dark", "mode", "popup",
        "button", "next", "step", "steps", "note", "notes", "file", "files", "system", "control",
        "match", "form", "good", "verify", "capacity", "supply", "temperature", "pressure", "cleanroom"
    };

    public static LanguageProfile DetectDetailed(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new LanguageProfile("auto", false, false, false);

        int strictViChars = 0;
        int allViChars = 0;
        int kanaCount = 0;
        int cjkCount = 0;
        int latinCount = 0;

        foreach (char ch in text)
        {
            if (StrictViSet.Contains(ch))
            {
                strictViChars++;
                allViChars++;
            }
            else if (AllViSet.Contains(ch))
            {
                allViChars++;
            }
            else if ((ch >= '\u3040' && ch <= '\u30FF') || (ch >= '\uFF66' && ch <= '\uFF9D'))
            {
                kanaCount++;
            }
            else if ((ch >= '\u4E00' && ch <= '\u9FFF') || (ch >= '\u3400' && ch <= '\u4DBF'))
            {
                cjkCount++;
            }
            else if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'))
            {
                latinCount++;
            }
        }

        if (kanaCount > 0)
        {
            bool hasLatinMix = latinCount >= 12;
            return new LanguageProfile("ja", hasLatinMix || allViChars >= 2, strictViChars >= 2, hasLatinMix);
        }

        if (cjkCount > 0 && latinCount < cjkCount)
        {
            bool hasLatinMix = latinCount >= 12;
            return new LanguageProfile("zh", hasLatinMix || allViChars >= 2, strictViChars >= 2, hasLatinMix);
        }

        if (allViChars == 0)
            return latinCount > 0
                ? new LanguageProfile("en", false, false, true)
                : new LanguageProfile("auto", false, false, false);

        // Word-level analysis to distinguish pure Vietnamese (+ acronyms) from mixed VI+EN prose
        int viWords = 0;
        int nonAcronymAsciiWords = 0;
        int englishCueCount = 0;

        foreach (var token in ExtractLetterTokens(text))
        {
            bool hasViChar = false;
            bool allUpper = true;
            foreach (char c in token)
            {
                if (AllViSet.Contains(c)) hasViChar = true;
                if (!char.IsUpper(c)) allUpper = false;
            }

            if (hasViChar)
            {
                viWords++;
            }
            else if (token.Length >= 2)
            {
                if (EnglishCueWords.Contains(token))
                    englishCueCount++;

                if (!allUpper)
                    nonAcronymAsciiWords++;
            }
        }

        bool hasVietnamese = strictViChars > 0 || viWords >= 2;
        if (!hasVietnamese)
            return new LanguageProfile("en", false, false, latinCount > 0);

        bool hasSubstantialEnglish =
            (englishCueCount >= 2 && nonAcronymAsciiWords >= 3) ||
            (nonAcronymAsciiWords >= 6 && nonAcronymAsciiWords >= viWords * 0.45);

        string dominant = (hasSubstantialEnglish && nonAcronymAsciiWords > viWords) ? "en" : "vi";
        return new LanguageProfile(dominant, hasSubstantialEnglish, true, hasSubstantialEnglish);
    }

    /// <summary>
    /// Fast deterministic language detection ("vi", "ja", "zh", "en", or "auto").
    /// </summary>
    public static string Detect(string? text) => DetectDetailed(text).DominantLanguage;

    /// <summary>
    /// Auto-flips target language: pure VI -> EN; EN/JA/ZH or mixed VI+EN -> VI.
    /// </summary>
    public static string ResolveTargetLanguage(string text, string primaryTarget = "vi", string secondaryTarget = "en")
    {
        var profile = DetectDetailed(text);
        if (profile.IsMixed && string.Equals(primaryTarget, "vi", StringComparison.OrdinalIgnoreCase))
            return primaryTarget;

        if (string.Equals(profile.DominantLanguage, primaryTarget, StringComparison.OrdinalIgnoreCase))
            return secondaryTarget;

        return primaryTarget;
    }

    private static List<string> ExtractLetterTokens(string text)
    {
        var tokens = new List<string>();
        int start = -1;
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsLetter(text[i]))
            {
                if (start < 0) start = i;
            }
            else if (start >= 0)
            {
                tokens.Add(text[start..i]);
                start = -1;
            }
        }
        if (start >= 0)
            tokens.Add(text[start..]);
        return tokens;
    }
}
