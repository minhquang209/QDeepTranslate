using QDeepTranslate.Native;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class MonitorDpiHelperTests
{
    [Fact]
    public void ClampsAndFlipsOnPrimary4KMonitorAt150Percent()
    {
        var workArea = new MonitorRect(0, 0, 3840, 2088); // 4K minus taskbar
        // Anchor near bottom-right corner
        var anchor = new PhysicalPoint(3780, 2040);

        var pos = MonitorDpiHelper.ComputeClampedPhysicalPosition(
            anchor,
            widthDip: 430,
            heightDip: 260,
            dpiScale: 1.5,
            workArea: workArea,
            offsetX: 12,
            offsetY: 16);

        int wPx = (int)Math.Ceiling(430 * 1.5);
        int hPx = (int)Math.Ceiling(260 * 1.5);

        Assert.True(pos.X >= workArea.Left);
        Assert.True(pos.Y >= workArea.Top);
        Assert.True(pos.X + wPx <= workArea.Right);
        Assert.True(pos.Y + hPx <= workArea.Bottom);
    }

    [Fact]
    public void SupportsNegativeCoordinatesOnLeftSecondaryFhdMonitor()
    {
        var leftMonitorWorkArea = new MonitorRect(-1920, 0, 0, 1040);
        var anchor = new PhysicalPoint(-1890, 200);

        var pos = MonitorDpiHelper.ComputeClampedPhysicalPosition(
            anchor,
            widthDip: 430,
            heightDip: 200,
            dpiScale: 1.0,
            workArea: leftMonitorWorkArea);

        Assert.InRange(pos.X, -1920, -430);
        Assert.InRange(pos.Y, 0, 1040 - 200);
    }
}
