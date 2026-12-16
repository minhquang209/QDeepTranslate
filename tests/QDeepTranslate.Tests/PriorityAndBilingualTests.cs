using QDeepTranslate.Services;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class PriorityAndBilingualTests
{
    [Fact]
    public void PriorityChain_NormalizesRemovesDuplicates_AndAppendsGoogle()
    {
        var chain = TranslationOrchestrator.BuildPriorityChain(new[] { "claude", "", "Gemini", "Claude", "unknown" });
        Assert.Equal(new[] { "Claude", "Gemini", "Google" }, chain);
    }

    [Fact]
    public void PriorityChain_KeepsUserOrder_WhenGoogleAlreadyListed()
    {
        var chain = TranslationOrchestrator.BuildPriorityChain(new[] { "Google", "Claude" });
        Assert.Equal(new[] { "Google", "Claude" }, chain);
    }

    [Fact]
    public void Bilingual_EnVi_InterleavesParagraphs_EnglishOnTop()
    {
        string result = BilingualFormatter.Format("Hello world\nSecond line", "Xin chào\nDòng hai", "en", "vi", "EN/VI");
        Assert.Equal("Hello world\r\nXin chào\r\n\r\nSecond line\r\nDòng hai", result);
    }

    [Theory]
    [InlineData("Hello", "Xin chào", "en", "vi", "VI/EN", "Xin chào\r\nHello")]
    [InlineData("Xin chào", "Hello", "vi", "en", "EN/VI", "Hello\r\nXin chào")]
    [InlineData("Xin chào", "Hello", "vi", "en", "VI/EN", "Xin chào\r\nHello")]
    public void Bilingual_PutsTopLanguageFirst(string src, string tr, string srcLang, string tgtLang, string mode, string expected)
    {
        Assert.Equal(expected, BilingualFormatter.Format(src, tr, srcLang, tgtLang, mode));
    }

    [Theory]
    [InlineData("SRC/TGT", "こんにちは\r\nXin chào")]
    [InlineData("TGT/SRC", "Xin chào\r\nこんにちは")]
    public void Bilingual_SourceTargetModes_WorkForAnyLanguage(string mode, string expected)
    {
        Assert.Equal(expected, BilingualFormatter.Format("こんにちは", "Xin chào", "ja", "vi", mode));
        Assert.Null(BilingualFormatter.ResolveTarget(mode, "en"));
    }

    [Theory]
    [InlineData("TGT/EN", "vi", "ja", true)]   // Vietnamese → Japanese: needs an English line
    [InlineData("TGT/EN", "en", "ja", false)]  // source already English → shown underneath
    [InlineData("TGT/VI", "vi", "en", false)]  // source already Vietnamese
    [InlineData("TGT/VI", "en", "ja", true)]
    [InlineData("EN/VI", "vi", "ja", false)]
    public void CompanionModes_KnowWhenAnExtraTranslationIsNeeded(string mode, string src, string tgt, bool expected)
    {
        Assert.Equal(expected, BilingualFormatter.NeedsCompanionTranslation(mode, src, tgt));
    }

    [Fact]
    public void CompanionModes_PutTranslationOnTop()
    {
        Assert.Equal("ファン\r\nFan", BilingualFormatter.Format("Fan", "ファン", "en", "ja", "TGT/EN"));
        Assert.Equal("en", BilingualFormatter.CompanionLanguage("TGT/EN"));
        Assert.Equal("vi", BilingualFormatter.CompanionLanguage("TGT/VI"));
        Assert.Null(BilingualFormatter.ResolveTarget("TGT/EN", "en"));
    }

    [Fact]
    public void Bilingual_FallsBackToBlocks_WhenParagraphCountsDiffer()
    {
        Assert.Equal("a\r\nb\r\n\r\nx y", BilingualFormatter.Format("a\nb", "x y", "en", "vi", "EN/VI"));
    }

    [Fact]
    public void CopyLayout_Compact_RemovesBlankLinesButKeepsLineBreaks()
    {
        string spaced = "Hello\r\nXin chào\r\n\r\nSecond\r\nDòng hai\r\n\r\n";
        Assert.Equal("Hello\r\nXin chào\r\nSecond\r\nDòng hai", BilingualFormatter.ApplyLayout(spaced, "Compact"));
        Assert.Equal(spaced, BilingualFormatter.ApplyLayout(spaced, "Spaced"));
    }

    [Fact]
    public void Bilingual_Off_ReturnsTranslationOnly()
    {
        Assert.Equal("x", BilingualFormatter.Format("a", "x", "en", "vi", "Off"));
    }

    [Theory]
    [InlineData("EN/VI", "vi", "en")]
    [InlineData("VI/EN", "en", "vi")]
    [InlineData("EN/VI", "ja", null)]
    [InlineData("Off", "en", null)]
    public void Bilingual_ResolvesTargetFromPair(string mode, string src, string? expected)
    {
        Assert.Equal(expected, BilingualFormatter.ResolveTarget(mode, src));
    }
}
