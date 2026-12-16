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

    /// <summary>Position and merge size of one &lt;td&gt; in a copied spreadsheet table.</summary>
    public sealed record HtmlCellSpan(int Row, int Col, int RowSpan, int ColSpan);

    private static readonly System.Text.RegularExpressions.Regex TableRx =
        new(@"<table\b.*?</table>", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
    private static readonly System.Text.RegularExpressions.Regex RowRx =
        new(@"<tr\b[^>]*>(.*?)</tr>", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
    private static readonly System.Text.RegularExpressions.Regex CellRx =
        new(@"<t[dh]\b([^>]*)>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    private static readonly System.Text.RegularExpressions.Regex ColSpanRx =
        new(@"colspan\s*=\s*[""']?(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    private static readonly System.Text.RegularExpressions.Regex RowSpanRx =
        new(@"rowspan\s*=\s*[""']?(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// Reads the merged-cell layout (colspan / rowspan) of the table copied from a spreadsheet.
    /// Returns null when there is no table or the layout does not cover exactly rows x cols.
    /// </summary>
    public static List<List<HtmlCellSpan>>? ParseTableLayout(string? html, int rows, int cols)
    {
        if (string.IsNullOrEmpty(html) || rows <= 0 || cols <= 0) return null;
        var table = TableRx.Match(html);
        if (!table.Success) return null;

        var occupied = new HashSet<(int, int)>();
        var layout = new List<List<HtmlCellSpan>>();
        int r = 0;
        foreach (System.Text.RegularExpressions.Match tr in RowRx.Matches(table.Value))
        {
            var rowCells = new List<HtmlCellSpan>();
            int c = 0;
            foreach (System.Text.RegularExpressions.Match td in CellRx.Matches(tr.Groups[1].Value))
            {
                string attrs = td.Groups[1].Value;
                int cs = ColSpanRx.Match(attrs) is { Success: true } m1 ? Math.Max(1, int.Parse(m1.Groups[1].Value)) : 1;
                int rs = RowSpanRx.Match(attrs) is { Success: true } m2 ? Math.Max(1, int.Parse(m2.Groups[1].Value)) : 1;
                while (occupied.Contains((r, c))) c++;
                if (r + rs > rows || c + cs > cols) return null;
                for (int i = 0; i < rs; i++)
                    for (int j = 0; j < cs; j++)
                        occupied.Add((r + i, c + j));
                rowCells.Add(new HtmlCellSpan(r, c, rs, cs));
                c += cs;
            }
            layout.Add(rowCells);
            r++;
        }

        // Must describe exactly the copied block, otherwise don't trust it
        if (layout.Count != rows || occupied.Count != rows * cols) return null;
        return layout;
    }

    /// <summary>HTML table with the same merged cells (colspan / rowspan) as the copied one; values from <paramref name="grid"/>.</summary>
    public static string BuildHtmlTable(IReadOnlyList<IReadOnlyList<string>> grid, List<List<HtmlCellSpan>> layout)
    {
        var sb = new StringBuilder();
        sb.Append("<table>");
        foreach (var row in layout)
        {
            sb.Append("<tr>");
            foreach (var cell in row)
            {
                string value = cell.Row < grid.Count && cell.Col < grid[cell.Row].Count ? grid[cell.Row][cell.Col] : string.Empty;
                string content = System.Net.WebUtility.HtmlEncode(NormalizeCellLineBreaks(value))
                    .Replace("\n", "<br style=\"mso-data-placement:same-cell\">");
                sb.Append("<td style=\"white-space:pre-wrap\"");
                if (cell.ColSpan > 1) sb.Append(" colspan=\"").Append(cell.ColSpan).Append('"');
                if (cell.RowSpan > 1) sb.Append(" rowspan=\"").Append(cell.RowSpan).Append('"');
                sb.Append('>').Append(content).Append("</td>");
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
