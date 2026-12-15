namespace QDeepTranslate.Services;

public readonly record struct TypographyMetrics(
    double ResultFontSize,
    double SourceFontSize,
    double DiffLineHeight);

public static class ResponsiveTypography
{
    public const double DefaultBaseFontSize = 13.5;
    public const double DefaultPopupWidth = 460.0;
    public const double WheelZoomWidthStepDip = 28.0;

    public static (double FontSize, double PopupWidth) ComputeWheelZoomStep(
        double currentFontSize,
        double currentWidthDip,
        int notchDelta,
        double minWidthDip,
        double maxWidthDip)
    {
        int dir = Math.Sign(notchDelta);
        double clampedCurFont = Math.Clamp(currentFontSize, 11.0, 26.0);
        double safeMaxW = Math.Max(minWidthDip, maxWidthDip);
        if (dir == 0)
            return (clampedCurFont, Math.Clamp(currentWidthDip, minWidthDip, safeMaxW));

        double nextFont = Math.Clamp(Math.Round(clampedCurFont + dir * 1.0, 1), 11.0, 26.0);
        double actualDelta = nextFont - clampedCurFont;
        double nextWidth = Math.Clamp(
            Math.Round(currentWidthDip + actualDelta * WheelZoomWidthStepDip),
            minWidthDip,
            safeMaxW);

        return (nextFont, nextWidth);
    }

    public static TypographyMetrics Compute(double baseFontSize, double popupWidthDip, bool scaleWithWidth = true)
    {
        double clampedBase = Math.Clamp(baseFontSize, 11.0, 26.0);
        double width = popupWidthDip > 1 ? popupWidthDip : DefaultPopupWidth;

        // Smooth capped delta: grows gently up to +4.5pt as width increases, shrinks at most -1.5pt when narrow
        double delta = 0.0;
        if (scaleWithWidth)
        {
            delta = width >= DefaultPopupWidth
                ? Math.Min(4.5, (width - DefaultPopupWidth) / 70.0)
                : Math.Max(-1.5, (width - DefaultPopupWidth) / 80.0);
        }

        double result = Math.Round(Math.Clamp(clampedBase + delta, 11.0, 28.0), 1);
        double source = Math.Round(Math.Clamp(result - 1.5, 10.5, 24.0), 1);
        double lineHeight = Math.Round(result * 1.48, 1);

        return new TypographyMetrics(result, source, lineHeight);
    }

    public static double ComputeAutoPopupWidth(
        double userPreferredWidth,
        int sourceLength,
        int resultLength,
        double monitorWorkWidthDip)
    {
        double pref = Math.Clamp(userPreferredWidth, 350.0, 900.0);
        double safeMonitorWidth = monitorWorkWidthDip > 1 ? monitorWorkWidthDip : 1280.0;
        double maxAuto = Math.Max(pref, Math.Min(740.0, safeMonitorWidth * 0.72));

        int dominant = Math.Max(sourceLength, resultLength);
        int combined = sourceLength + resultLength;
        if (dominant <= 140 && combined <= 260)
            return Math.Round(pref);

        double pressure = Math.Clamp(
            Math.Max((dominant - 140.0) / 360.0, (combined - 260.0) / 720.0),
            0.0,
            1.0);

        return Math.Round(Math.Clamp(Math.Max(pref, DefaultPopupWidth + pressure * 240.0), 350.0, maxAuto));
    }
}
