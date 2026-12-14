using QDeepTranslate.Services;
using QDeepTranslate.Services.Engines;
using QDeepTranslate.Services.Ocr;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class LanguageDetectorTests
{
    [Theory]
    [InlineData("Hệ thống điều hòa không khí trung tâm", "vi", "en")]
    [InlineData("Kiểm tra áp suất phòng sạch AHU tầng 2", "vi", "en")]
    [InlineData("Cleanroom pressure differential is 15 Pa", "en", "vi")]
    [InlineData("空調機の給気風量を確認してください", "ja", "vi")]
    [InlineData("中央空调系统风量平衡", "zh", "vi")]
    [InlineData("12345 - 67890", "auto", "vi")]
    public void DetectsAndResolvesTargetLanguageCorrectly(string input, string expectedDetected, string expectedTarget)
    {
        var detected = LanguageDetector.Detect(input);
        var target = LanguageDetector.ResolveTargetLanguage(input, "vi", "en");

        Assert.Equal(expectedDetected, detected);
        Assert.Equal(expectedTarget, target);
    }

    [Fact]
    public void KeepsTargetVietnameseForMixedVietnameseAndEnglishText()
    {
        var mixed1 = "Bước tiếp theo: Bạn mở Popup. 300 DPI Visual UX QC Gallery of QDeepTranslate v1.0 screens (Light/Dark Popup, Write Diff, Floating Icon, and all 4 Settings tabs) with self-audit fixes applied.";
        var profile1 = LanguageDetector.DetectDetailed(mixed1);
        Assert.True(profile1.IsMixed);
        Assert.Equal("vi", LanguageDetector.ResolveTargetLanguage(mixed1, "vi", "en"));

        var mixed2 = "I'd like to send you gửi bạn báo cáo và chi tiết lịch họp";
        var profile2 = LanguageDetector.DetectDetailed(mixed2);
        Assert.True(profile2.IsMixed);
        Assert.Equal("vi", LanguageDetector.ResolveTargetLanguage(mixed2, "vi", "en"));
    }

    [Fact]
    public void DetectsGarbledVietnameseFromEnUsOcr()
    {
        Assert.True(WindowsOcrService.LooksLikeGarbledVietnamese(
            "Budc tiép theo: Ben md Popup ( Ctrl+C+C hoöc ALt+W ), kéo thü góc dudi-phải dé xem chCr"));
        Assert.False(WindowsOcrService.LooksLikeGarbledVietnamese(
            "Cleanroom pressure differential is 15 Pa"));
    }

    [Fact]
    public void ParsesStructuredVisionOcrResponse()
    {
        var raw = "<<<OCR>>>\nBước tiếp theo: Open Popup\n<<<TRANSLATION>>>\nBước tiếp theo: Mở Popup";
        var (ocr, trans) = AiLlmEngine.ParseVisionResponse(raw);
        Assert.Equal("Bước tiếp theo: Open Popup", ocr);
        Assert.Equal("Bước tiếp theo: Mở Popup", trans);
    }
}
