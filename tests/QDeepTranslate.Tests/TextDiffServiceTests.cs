using QDeepTranslate.Services;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class TextDiffServiceTests
{
    [Fact]
    public void ReturnsSingleUnchangedSegment_WhenTextsMatch()
    {
        var diff = TextDiffService.ComputeDiff("Check AHU airflow 1200 m3/h.", "Check AHU airflow 1200 m3/h.");
        var item = Assert.Single(diff);
        Assert.Equal(DiffKind.Unchanged, item.Kind);
    }

    [Fact]
    public void HighlightsWordReplacementInEnglish()
    {
        var diff = TextDiffService.ComputeDiff(
            "Please send me the file fast.",
            "Please send me the file promptly.");

        Assert.Contains(diff, s => s.Kind == DiffKind.Removed && s.Text.Contains("fast"));
        Assert.Contains(diff, s => s.Kind == DiffKind.Added && s.Text.Contains("promptly"));
        Assert.Contains(diff, s => s.Kind == DiffKind.Unchanged && s.Text.Contains("Please send me the file"));
    }

    [Fact]
    public void HighlightsVietnameseAndJapaneseEditsCleanly()
    {
        var viDiff = TextDiffService.ComputeDiff(
            "Bên mình gửi lại bản vẽ gấp nhé.",
            "Kính gửi Quý khách bản vẽ cập nhật.");

        Assert.Contains(viDiff, s => s.Kind == DiffKind.Removed);
        Assert.Contains(viDiff, s => s.Kind == DiffKind.Added);

        var jaDiff = TextDiffService.ComputeDiff(
            "空調機を確認する",
            "空調機をご確認いただけますか");

        Assert.Contains(jaDiff, s => s.Kind == DiffKind.Unchanged && s.Text == "空調機を");
        Assert.Contains(jaDiff, s => s.Kind == DiffKind.Added);
    }

    [Fact]
    public void HandlesEmptyInputs()
    {
        Assert.Empty(TextDiffService.ComputeDiff("", ""));
        var added = Assert.Single(TextDiffService.ComputeDiff("", "New"));
        Assert.Equal(DiffKind.Added, added.Kind);
        var removed = Assert.Single(TextDiffService.ComputeDiff("Old", ""));
        Assert.Equal(DiffKind.Removed, removed.Kind);
    }
}
