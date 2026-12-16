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

    // Words that are typical for Dutch and (almost) never used in English or Vietnamese
    private static readonly HashSet<string> DutchCueWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "het", "een", "van", "niet", "zijn", "wordt", "worden", "moet", "moeten", "geen", "ook", "maar", "naar",
        "bij", "voor", "deze", "dit", "dat", "wij", "jullie", "heeft", "hebben", "kunnen", "zal", "zullen", "onze",
        "uw", "wel", "nog", "alle", "waar", "wanneer", "omdat", "volgens", "tussen", "tijdens", "altijd", "alleen",
        "eigen", "gebruik", "installatie", "ruimte", "systeem", "gebouw", "graag", "bedankt", "groet", "groeten",
        "zijn", "worden", "ik", "je", "jij", "u", "hij", "zij", "ze", "er", "om", "te", "uit", "naar", "tot", "één", "nodig", "zoals", "volgende", "aanwezig"
    };

    private static readonly HashSet<string> DutchStrongWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "het", "een", "van", "niet", "zijn", "wordt", "worden", "moet", "moeten", "geen", "heeft", "hebben",
        "kunnen", "zullen", "jullie", "omdat", "volgens", "tussen", "tijdens", "altijd", "graag", "bedankt",
        "één", "nodig", "zoals", "volgende", "aanwezig"
    };

    /// <summary>True when Latin text reads as Dutch rather than English.</summary>
    private static bool LooksDutch(string text)
    {
        int dutch = 0, strong = 0, english = 0;
        foreach (var token in ExtractLetterTokens(text))
        {
            if (DutchCueWords.Contains(token)) dutch++;
            if (DutchStrongWords.Contains(token)) strong++;
            if (EnglishCueWords.Contains(token)) english++;
        }
        return strong >= 1 && dutch >= 2 && dutch > english;
    }

    private static readonly HashSet<string> VietnameseUnaccentedWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "anh", "ban", "bao", "can", "cao", "cho", "chua", "con", "co", "cua", "da", "de", "do", "du",
        "em", "giao", "goi", "gui", "hai", "hay", "khi", "khong", "kiem", "la", "lam", "len", "loai", "luon",
        "ma", "may", "minh", "moi", "muon", "nam", "nay", "nen", "neu", "ngay", "nguoi", "nha", "nhan", "nhieu",
        "nhu", "noi", "nuoc", "ong", "qua", "quan", "quy", "ra", "rat", "roi", "san", "sang", "sau", "se", "so",
        "tai", "tang", "tat", "theo", "them", "thi", "thu", "thua", "tien", "tinh", "toan", "toi", "tra", "tren",
        "trong", "truoc", "tu", "va", "vao", "ve", "vi", "viec", "voi", "xem", "xin", "xong"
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
        int khmerCount = 0;

        foreach (char ch in text)
        {
            if ((ch >= '\u1780' && ch <= '\u17FF') || (ch >= '\u19E0' && ch <= '\u19FF'))
            {
                khmerCount++;
                continue;
            }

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

        if (khmerCount > 0 && khmerCount >= latinCount)
        {
            bool hasLatinMix = latinCount >= 12;
            return new LanguageProfile("km", hasLatinMix, false, hasLatinMix);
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
        {
            if (latinCount == 0) return new LanguageProfile("auto", false, false, false);
            return LooksDutch(text)
                ? new LanguageProfile("nl", false, false, true)
                : new LanguageProfile("en", false, false, true);
        }

        // Dutch with accents (één, café...) must not be mistaken for Vietnamese
        if (strictViChars == 0 && LooksDutch(text))
            return new LanguageProfile("nl", false, false, true);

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

            if (hasViChar || (strictViChars > 0 && VietnameseUnaccentedWords.Contains(token)))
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
            (englishCueCount >= 1 && nonAcronymAsciiWords >= 6 && nonAcronymAsciiWords >= viWords * 0.65);

        string dominant = (hasSubstantialEnglish && nonAcronymAsciiWords > viWords) ? "en" : "vi";
        return new LanguageProfile(dominant, hasSubstantialEnglish, true, hasSubstantialEnglish);
    }

    /// <summary>
    /// Fast deterministic language detection ("vi", "ja", "zh", "km", "nl", "en", or "auto").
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

    /// <summary>
    /// Smartly resolves the second translation layer target language from ["ja", "en", "vi", "zh"],
    /// avoiding collision with both the dominant source language and Layer 1 target language.
    /// </summary>
    public static string ResolveSecondTargetLanguage(
        string text,
        string layer1TargetLanguage,
        string configuredSecondTarget = "ja")
    {
        string layer1 = string.IsNullOrWhiteSpace(layer1TargetLanguage)
            ? "vi"
            : layer1TargetLanguage.Trim().ToLowerInvariant();
        string configured = string.IsNullOrWhiteSpace(configuredSecondTarget)
            ? "ja"
            : configuredSecondTarget.Trim().ToLowerInvariant();

        var profile = DetectDetailed(text);
        string dominant = profile.DominantLanguage;

        var candidates = new[] { configured, "ja", "en", "vi", "zh" };
        foreach (string lang in candidates)
        {
            if (string.Equals(lang, layer1, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.Equals(dominant, "auto", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(lang, dominant, StringComparison.OrdinalIgnoreCase))
                continue;
            return lang;
        }

        return string.Equals(layer1, "en", StringComparison.OrdinalIgnoreCase) ? "ja" : "en";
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
