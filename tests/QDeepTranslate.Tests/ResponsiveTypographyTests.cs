using QDeepTranslate.Services;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class ResponsiveTypographyTests
{
    [Fact]
    public void ComputesDefaultMetricsAtDefaultWidth()
    {
        var m = ResponsiveTypography.Compute(13.5, 460);
        Assert.Equal(13.5, m.ResultFontSize);
        Assert.Equal(12.0, m.SourceFontSize);
        Assert.True(m.DiffLineHeight >= m.ResultFontSize * 1.45);
    }

    [Fact]
    public void CapsWidthScalingSmoothlyForWideAndNarrowPopups()
    {
        var wide = ResponsiveTypography.Compute(13.5, 900);
        Assert.Equal(18.0, wide.ResultFontSize); // +4.5pt cap
        Assert.Equal(16.5, wide.SourceFontSize);

        var midWide = ResponsiveTypography.Compute(13.5, 670);
        Assert.Equal(16.5, midWide.ResultFontSize);

        var narrow = ResponsiveTypography.Compute(13.5, 350);
        Assert.Equal(12.1, narrow.ResultFontSize);
        Assert.Equal(10.6, narrow.SourceFontSize);
    }

    [Fact]
    public void RespectsCustomCtrlScrollBaseFontSize()
    {
        var zoomed = ResponsiveTypography.Compute(20.0, 600);
        Assert.Equal(22.0, zoomed.ResultFontSize);
        Assert.Equal(20.5, zoomed.SourceFontSize);
    }
}
