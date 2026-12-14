namespace QDeepTranslate.Services;

public readonly record struct TypographyMetrics(
    double ResultFontSize,
    double SourceFontSize,
    double DiffLineHeight);

public static class ResponsiveTypography
{
    public const double DefaultBaseFontSize = 13.5;
    public const double DefaultPopupWidth = 460.0;

    public static TypographyMetrics Compute(double baseFontSize, double popupWidthDip)
    {
        double clampedBase = Math.Clamp(baseFontSize, 11.0, 26.0);
        double width = popupWidthDip > 1 ? popupWidthDip : DefaultPopupWidth;

        // Smooth capped delta: grows gently up to +4.5pt as width increases, shrinks at most -1.5pt when narrow
        double delta = width >= DefaultPopupWidth
            ? Math.Min(4.5, (width - DefaultPopupWidth) / 70.0)
            : Math.Max(-1.5, (width - DefaultPopupWidth) / 80.0);

        double result = Math.Round(Math.Clamp(clampedBase + delta, 11.0, 28.0), 1);
        double source = Math.Round(Math.Clamp(result - 1.5, 10.5, 24.0), 1);
        double lineHeight = Math.Round(result * 1.48, 1);

        return new TypographyMetrics(result, source, lineHeight);
    }
}
