using QDeepTranslate.Models;

namespace QDeepTranslate.Services;

/// <summary>
/// Turns a cell-by-cell translation (from Excel) into what the popup shows and what is pasted back:
/// one value per cell; with bilingual on, source + translation stay together INSIDE the same cell.
/// </summary>
public static class SpreadsheetOutput
{
    public static bool HasCells(TranslationResult? res) =>
        res?.SourceCells != null && res.TranslatedCells != null;

    public static string CellValue(string source, string translation, string? targetLang, string? bilingualMode)
    {
        if (string.IsNullOrWhiteSpace(source)) return string.Empty;
        if (!BilingualFormatter.IsOn(bilingualMode)) return translation;
        // Inside one cell keep it tight: no empty lines between the language pairs.
        return BilingualFormatter.RemoveBlankLines(
            BilingualFormatter.Format(source, translation, LanguageDetector.Detect(source), targetLang, bilingualMode));
    }

    private static IEnumerable<(int Row, int Col, string Value)> Values(TranslationResult res, string? mode)
    {
        var src = res.SourceCells!;
        var tr = res.TranslatedCells!;
        for (int r = 0; r < src.Count; r++)
            for (int c = 0; c < src[r].Count; c++)
            {
                string t = r < tr.Count && c < tr[r].Count ? tr[r][c] : string.Empty;
                yield return (r, c, CellValue(src[r][c], t, res.TargetLanguage, mode));
            }
    }

    /// <summary>
    /// Value to write into cell (row, col) of the original selection, or null to leave the cell as it is
    /// (empty cells, cells without letters such as numbers/dates, cells outside the grid).
    /// </summary>
    public static string? CellValueAt(TranslationResult res, string? mode, int row, int col)
    {
        if (!HasCells(res)) return null;
        var src = res.SourceCells!;
        var tr = res.TranslatedCells!;
        if (row >= src.Count || col >= src[row].Count) return null;
        string source = src[row][col];
        if (string.IsNullOrWhiteSpace(source) || !source.Any(char.IsLetter)) return null;
        string t = row < tr.Count && col < tr[row].Count ? tr[row][col] : string.Empty;
        if (string.IsNullOrWhiteSpace(t)) return null;
        return SpreadsheetText.NormalizeCellLineBreaks(CellValue(source, t, res.TargetLanguage, mode));
    }

    /// <summary>Popup text: one cell after another (blank line between cells when bilingual).</summary>
    public static string BuildDisplay(TranslationResult res, string? mode)
    {
        string sep = BilingualFormatter.IsOn(mode) ? "\r\n\r\n" : "\r\n";
        return string.Join(sep, Values(res, mode).Select(v => v.Value).Where(v => !string.IsNullOrWhiteSpace(v)));
    }

    /// <summary>Cell values in the same rows/columns as the selection.</summary>
    public static string[][] BuildGrid(TranslationResult res, string? mode)
    {
        var src = res.SourceCells!;
        var grid = src.Select(r => Enumerable.Repeat(string.Empty, r.Count).ToArray()).ToArray();
        foreach (var (row, col, value) in Values(res, mode))
            grid[row][col] = value;
        return grid;
    }

    /// <summary>Clipboard text for Excel: same rows/columns as the selection, each value kept in its cell.</summary>
    public static string BuildClipboard(TranslationResult res, string? mode) =>
        SpreadsheetText.Build(BuildGrid(res, mode));

    /// <summary>Same grid as an HTML table (CF_HTML) — what web spreadsheets need to keep line breaks inside a cell.</summary>
    /// <param name="sourceHtml">HTML copied from the web spreadsheet — used to rebuild its merged cells.</param>
    public static string BuildClipboardHtml(TranslationResult res, string? mode, string? sourceHtml = null) =>
        SpreadsheetText.ToClipboardHtml(TableHtml(BuildGrid(res, mode), sourceHtml));

    /// <summary>Plain table, or — when the copied HTML shows merged cells — a table with the same merges.</summary>
    private static string TableHtml(string[][] grid, string? sourceHtml)
    {
        int rows = grid.Length;
        int cols = rows == 0 ? 0 : grid.Max(r => r.Length);
        var layout = SpreadsheetText.ParseTableLayout(sourceHtml, rows, cols);
        return layout != null
            ? SpreadsheetText.BuildHtmlTable(grid, layout)
            : SpreadsheetText.BuildHtmlTable(grid);
    }

    /// <summary>Layer 1 and Layer 2 together in each cell (Layer 2 on the line below).</summary>
    public static string BuildClipboardBoth(TranslationResult layer1, string? mode1, TranslationResult layer2, string? mode2) =>
        SpreadsheetText.Build(BuildGridBoth(layer1, mode1, layer2, mode2));

    public static string BuildClipboardBothHtml(TranslationResult layer1, string? mode1, TranslationResult layer2, string? mode2, string? sourceHtml = null) =>
        SpreadsheetText.ToClipboardHtml(TableHtml(BuildGridBoth(layer1, mode1, layer2, mode2), sourceHtml));

    private static string[][] BuildGridBoth(TranslationResult layer1, string? mode1, TranslationResult layer2, string? mode2)
    {
        var src = layer1.SourceCells!;
        var grid = src.Select(r => Enumerable.Repeat(string.Empty, r.Count).ToArray()).ToArray();
        var v2 = Values(layer2, mode2).ToDictionary(v => (v.Row, v.Col), v => v.Value);
        foreach (var (row, col, value) in Values(layer1, mode1))
        {
            string second = v2.TryGetValue((row, col), out var s2) ? s2 : string.Empty;
            grid[row][col] = string.IsNullOrWhiteSpace(second) ? value : value + "\n" + second;
        }
        return grid;
    }
}
