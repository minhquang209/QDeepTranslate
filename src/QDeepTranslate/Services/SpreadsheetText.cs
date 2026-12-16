using System.Text;

namespace QDeepTranslate.Services;

/// <summary>
/// Reads and writes the tab-separated text that Excel puts on (and accepts from) the clipboard.
/// Rows are separated by CRLF, columns by TAB; a cell containing a line break, tab or quote is wrapped in
/// double quotes (inner quotes doubled). Writing cells this way lets a multi-line value paste into ONE cell.
/// </summary>
public static class SpreadsheetText
{
    public static List<List<string>> Parse(string? text)
    {
        var rows = new List<List<string>>();
        if (string.IsNullOrEmpty(text)) return rows;

        var row = new List<string>();
        var cell = new StringBuilder();
        bool inQuotes = false;
        bool cellStarted = false;
        int i = 0;

        while (i < text.Length)
        {
            char c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i += 2; continue; }
                    inQuotes = false; i++; continue;
                }
                cell.Append(c); i++; continue;
            }

            if (c == '"' && !cellStarted) { inQuotes = true; cellStarted = true; i++; continue; }
            if (c == '\t') { row.Add(cell.ToString()); cell.Clear(); cellStarted = false; i++; continue; }
            if (c == '\r' || c == '\n')
            {
                row.Add(cell.ToString()); cell.Clear(); cellStarted = false;
                rows.Add(row); row = new List<string>();
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                i++; continue;
            }
            cell.Append(c); cellStarted = true; i++;
        }

        // Last row (Excel ends the copy with a trailing CRLF, which produces no extra row here)
        if (cellStarted || cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            rows.Add(row);
        }
        return rows;
    }

    public static string Build(IEnumerable<IEnumerable<string>> grid)
    {
        var sb = new StringBuilder();
        foreach (var row in grid)
        {
            sb.Append(string.Join("\t", row.Select(Quote)));
            sb.Append("\r\n");
        }
        return sb.ToString();
    }

    /// <summary>Line breaks inside a cell use LF only, exactly like Excel (Alt+Enter).</summary>
    public static string NormalizeCellLineBreaks(string value) =>
        (value ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n');

    private static string Quote(string value)
    {
        value = NormalizeCellLineBreaks(value);
        bool needsQuotes = value.IndexOfAny(new[] { '\n', '\t', '"' }) >= 0;
        return needsQuotes ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    public static int CellCount(IReadOnlyList<IReadOnlyList<string>> grid) => grid.Sum(r => r.Count);
}
