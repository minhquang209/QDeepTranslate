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

    /// <summary>
    /// Builds an HTML table for the clipboard. Web spreadsheets (Google Sheets, Excel for the web) and Excel read
    /// a &lt;br&gt; inside a cell as an in-cell line break, so multi-line / bilingual values stay in ONE cell.
    /// </summary>
    public static string BuildHtmlTable(IEnumerable<IEnumerable<string>> grid)
    {
        var sb = new StringBuilder();
        sb.Append("<table>");
        foreach (var row in grid)
        {
            sb.Append("<tr>");
            foreach (var value in row)
            {
                string cell = System.Net.WebUtility.HtmlEncode(NormalizeCellLineBreaks(value))
                    .Replace("\n", "<br style=\"mso-data-placement:same-cell\">");
                sb.Append("<td style=\"white-space:pre-wrap\">").Append(cell).Append("</td>");
            }
            sb.Append("</tr>");
        }
        sb.Append("</table>");
        return sb.ToString();
    }

    /// <summary>Wraps an HTML fragment in the Windows "HTML Format" (CF_HTML) header with UTF-8 byte offsets.</summary>
    public static string ToClipboardHtml(string fragment)
    {
        const string header = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        const string pre = "<html><head><meta charset=\"utf-8\"></head><body>\r\n<!--StartFragment-->";
        const string post = "<!--EndFragment-->\r\n</body></html>";

        var utf8 = Encoding.UTF8;
        int headerLen = utf8.GetByteCount(string.Format(header, 0, 0, 0, 0));
        int startHtml = headerLen;
        int startFragment = startHtml + utf8.GetByteCount(pre);
        int endFragment = startFragment + utf8.GetByteCount(fragment);
        int endHtml = endFragment + utf8.GetByteCount(post);
        return string.Format(header, startHtml, endHtml, startFragment, endFragment) + pre + fragment + post;
    }

    /// <summary>
    /// True when copied HTML comes from a spreadsheet: Google Sheets, Excel (desktop or for the web).
    /// </summary>
    public static bool LooksLikeSpreadsheetHtml(string? html)
    {
        if (string.IsNullOrEmpty(html) || html.IndexOf("<table", StringComparison.OrdinalIgnoreCase) < 0)
            return false;
        string[] markers =
        {
            "google-sheets-html-origin", "data-sheets-", "Excel.Sheet", "urn:schemas-microsoft-com:office:excel",
            "x:str", "x:num", "mso-number-format", "ms-excel", "Excel Online", "ExcelOnline", "Microsoft Excel"
        };
        return markers.Any(m => html.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    public static int CellCount(IReadOnlyList<IReadOnlyList<string>> grid) => grid.Sum(r => r.Count);
}
