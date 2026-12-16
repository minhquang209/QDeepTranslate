using QDeepTranslate.Models;
using QDeepTranslate.Services;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class SpreadsheetTests
{
    [Fact]
    public void Parse_ReadsExcelClipboard_WithQuotedMultilineCellAndEmptyCell()
    {
        var grid = SpreadsheetText.Parse("Chiller\tCooling tower\r\n\"Pump\nPrimary\"\t\r\n");
        Assert.Equal(2, grid.Count);
        Assert.Equal(new[] { "Chiller", "Cooling tower" }, grid[0]);
        Assert.Equal(new[] { "Pump\nPrimary", "" }, grid[1]);
    }

    [Fact]
    public void Build_QuotesMultilineCells_SoTheyPasteIntoOneCell()
    {
        string text = SpreadsheetText.Build(new[] { new[] { "Chiller\r\nMáy làm lạnh", "Say \"hi\"" } });
        Assert.Equal("\"Chiller\nMáy làm lạnh\"\t\"Say \"\"hi\"\"\"\r\n", text);
        Assert.Equal(new[] { "Chiller\nMáy làm lạnh", "Say \"hi\"" }, SpreadsheetText.Parse(text)[0]);
    }

    [Fact]
    public void CellValueAt_SkipsEmptyAndNumberCells_ForMergedBlocks()
    {
        // Merged A1:B1 copies as "Header<TAB>" — only the top-left cell carries text.
        var res = new TranslationResult
        {
            Success = true,
            TargetLanguage = "vi",
            SourceCells = new[] { new[] { "Header", "" }, new[] { "125", "Fan" } },
            TranslatedCells = new[] { new[] { "Tiêu đề", "" }, new[] { "125", "Quạt" } }
        };
        Assert.Equal("Header\nTiêu đề", SpreadsheetOutput.CellValueAt(res, "EN/VI", 0, 0));
        Assert.Null(SpreadsheetOutput.CellValueAt(res, "EN/VI", 0, 1)); // merged part → untouched
        Assert.Null(SpreadsheetOutput.CellValueAt(res, "EN/VI", 1, 0)); // number → untouched
        Assert.Equal("Quạt", SpreadsheetOutput.CellValueAt(res, "Off", 1, 1));
    }

    [Fact]
    public void ClipboardHtml_UsesBrInsideCell_AndValidOffsets()
    {
        var res = new TranslationResult
        {
            Success = true,
            TargetLanguage = "vi",
            SourceCells = new[] { new[] { "Requirement" } },
            TranslatedCells = new[] { new[] { "Yêu cầu" } }
        };
        string cf = SpreadsheetOutput.BuildClipboardHtml(res, "EN/VI");
        var bytes = System.Text.Encoding.UTF8.GetBytes(cf);
        int Get(string key) => int.Parse(cf.Substring(cf.IndexOf(key + ":") + key.Length + 1, 10));
        string fragment = System.Text.Encoding.UTF8.GetString(bytes, Get("StartFragment"), Get("EndFragment") - Get("StartFragment"));
        Assert.StartsWith("<table><tr><td", fragment);
        Assert.Contains("Requirement<br", fragment);
        Assert.Equal(bytes.Length, Get("EndHTML"));
    }

    [Fact]
    public void ClipboardHtml_RebuildsMergedCellsFromCopiedWebTable()
    {
        string source = "<google-sheets-html-origin><table><tbody>" +
            "<tr><td colspan=\"2\" rowspan=\"1\">Header</td><td rowspan=\"2\">Side</td></tr>" +
            "<tr><td>Fan</td><td>Pump</td></tr></tbody></table>";
        var res = new TranslationResult
        {
            Success = true,
            TargetLanguage = "vi",
            SourceCells = new[] { new[] { "Header", "", "Side" }, new[] { "Fan", "Pump", "" } },
            TranslatedCells = new[] { new[] { "Tiêu đề", "", "Bên" }, new[] { "Quạt", "Bơm", "" } }
        };
        string cf = SpreadsheetOutput.BuildClipboardHtml(res, "Off", source);
        Assert.Contains("colspan=\"2\">Ti", cf);
        Assert.Contains("rowspan=\"2\">B", cf);
        Assert.Null(SpreadsheetText.ParseTableLayout("<table><tr><td>x</td></tr></table>", 2, 3));
    }

    [Fact]
    public void DetectsGoogleSheetsHtml_ButNotOrdinaryHtml()
    {
        Assert.True(SpreadsheetText.LooksLikeSpreadsheetHtml("<google-sheets-html-origin><table><tr><td>x</td></tr></table>"));
        Assert.False(SpreadsheetText.LooksLikeSpreadsheetHtml("<p>hello</p>"));
    }

    [Fact]
    public void BuildClipboard_Bilingual_KeepsEachPairInsideItsCell()
    {
        var res = new TranslationResult
        {
            Success = true,
            TargetLanguage = "vi",
            SourceCells = new[] { new[] { "Chiller", "" } },
            TranslatedCells = new[] { new[] { "Máy làm lạnh", "" } }
        };
        Assert.Equal("\"Chiller\nMáy làm lạnh\"\t\r\n", SpreadsheetOutput.BuildClipboard(res, "EN/VI"));
        Assert.Equal("Máy làm lạnh\t\r\n", SpreadsheetOutput.BuildClipboard(res, "Off"));
    }
}
