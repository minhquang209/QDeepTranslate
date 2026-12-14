using System.Text;

namespace QDeepTranslate.Services;

public enum DiffKind
{
    Unchanged,
    Removed,
    Added
}

public sealed record DiffSegment(DiffKind Kind, string Text);

public static class TextDiffService
{
    private const int MaxDpTokens = 450;

    public static IReadOnlyList<DiffSegment> ComputeDiff(string? original, string? revised)
    {
        string orig = original ?? string.Empty;
        string rev = revised ?? string.Empty;

        if (orig.Length == 0 && rev.Length == 0)
            return Array.Empty<DiffSegment>();
        if (orig.Length == 0)
            return new[] { new DiffSegment(DiffKind.Added, rev) };
        if (rev.Length == 0)
            return new[] { new DiffSegment(DiffKind.Removed, orig) };
        if (string.Equals(orig, rev, StringComparison.Ordinal))
            return new[] { new DiffSegment(DiffKind.Unchanged, rev) };

        var a = Tokenize(orig);
        var b = Tokenize(rev);

        if (a.Count > MaxDpTokens || b.Count > MaxDpTokens)
        {
            // Fallback to line-level LCS for very long passages to keep UI < 5ms
            a = TokenizeByLines(orig);
            b = TokenizeByLines(rev);
            if (a.Count > MaxDpTokens || b.Count > MaxDpTokens)
            {
                return new[]
                {
                    new DiffSegment(DiffKind.Removed, orig + "\n"),
                    new DiffSegment(DiffKind.Added, rev)
                };
            }
        }

        return ComputeLcsDiff(a, b);
    }

    private static IReadOnlyList<DiffSegment> ComputeLcsDiff(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        int n = a.Count;
        int m = b.Count;
        var dp = new int[n + 1, m + 1];

        for (int i = n - 1; i >= 0; i--)
        {
            for (int j = m - 1; j >= 0; j--)
            {
                dp[i, j] = string.Equals(a[i], b[j], StringComparison.Ordinal)
                    ? dp[i + 1, j + 1] + 1
                    : Math.Max(dp[i + 1, j], dp[i, j + 1]);
            }
        }

        var raw = new List<DiffSegment>(n + m);
        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (string.Equals(a[x], b[y], StringComparison.Ordinal))
            {
                raw.Add(new DiffSegment(DiffKind.Unchanged, a[x]));
                x++;
                y++;
            }
            else if (dp[x + 1, y] >= dp[x, y + 1])
            {
                raw.Add(new DiffSegment(DiffKind.Removed, a[x]));
                x++;
            }
            else
            {
                raw.Add(new DiffSegment(DiffKind.Added, b[y]));
                y++;
            }
        }

        while (x < n)
            raw.Add(new DiffSegment(DiffKind.Removed, a[x++]));
        while (y < m)
            raw.Add(new DiffSegment(DiffKind.Added, b[y++]));

        return Coalesce(raw);
    }

    private static IReadOnlyList<DiffSegment> Coalesce(List<DiffSegment> segments)
    {
        if (segments.Count == 0) return segments;
        var merged = new List<DiffSegment>(segments.Count);
        var current = segments[0];

        for (int i = 1; i < segments.Count; i++)
        {
            if (segments[i].Kind == current.Kind)
            {
                current = new DiffSegment(current.Kind, current.Text + segments[i].Text);
            }
            else
            {
                merged.Add(current);
                current = segments[i];
            }
        }
        merged.Add(current);
        return merged;
    }

    private static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        var sb = new StringBuilder();
        int mode = 0; // 1 = word, 2 = whitespace

        void Flush()
        {
            if (sb.Length > 0)
            {
                tokens.Add(sb.ToString());
                sb.Clear();
            }
            mode = 0;
        }

        foreach (char ch in text)
        {
            if (IsCjkOrKana(ch))
            {
                Flush();
                tokens.Add(ch.ToString());
            }
            else if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '\'' || ch == '’')
            {
                if (mode != 1) Flush();
                mode = 1;
                sb.Append(ch);
            }
            else if (char.IsWhiteSpace(ch))
            {
                if (mode != 2) Flush();
                mode = 2;
                sb.Append(ch);
            }
            else
            {
                Flush();
                tokens.Add(ch.ToString());
            }
        }

        Flush();
        return tokens;
    }

    private static List<string> TokenizeByLines(string text)
    {
        var lines = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                lines.Add(text[start..(i + 1)]);
                start = i + 1;
            }
        }
        if (start < text.Length)
            lines.Add(text[start..]);
        return lines;
    }

    private static bool IsCjkOrKana(char c) =>
        (c >= '\u3040' && c <= '\u30FF') ||
        (c >= '\u4E00' && c <= '\u9FFF') ||
        (c >= '\u3400' && c <= '\u4DBF');
}
