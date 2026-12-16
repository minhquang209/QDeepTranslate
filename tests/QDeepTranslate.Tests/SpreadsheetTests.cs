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
