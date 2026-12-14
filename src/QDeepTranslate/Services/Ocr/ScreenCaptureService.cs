using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media.Imaging;
using QDeepTranslate.Native;
using Drawing = System.Drawing;

namespace QDeepTranslate.Services.Ocr;

public static class ScreenCaptureService
{
    public static Drawing.Bitmap CaptureMonitorPhysical(MonitorRect bounds)
    {
        var bmp = new Drawing.Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, new Drawing.Size(bounds.Width, bounds.Height), CopyPixelOperation.SourceCopy);
        return bmp;
    }

    public static Drawing.Bitmap CropPhysical(Drawing.Bitmap source, Drawing.Rectangle rect)
    {
        var clamped = Drawing.Rectangle.Intersect(rect, new Drawing.Rectangle(0, 0, source.Width, source.Height));
        if (clamped.Width <= 0 || clamped.Height <= 0)
            clamped = new Drawing.Rectangle(0, 0, 1, 1);

        var cropped = new Drawing.Bitmap(clamped.Width, clamped.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(cropped);
        g.DrawImage(source, new Drawing.Rectangle(0, 0, clamped.Width, clamped.Height), clamped, GraphicsUnit.Pixel);
        return cropped;
    }

    public static byte[] BitmapToPngBytes(Drawing.Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    public static BitmapImage BitmapToWpfImage(Drawing.Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Bmp);
        ms.Position = 0;

        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.StreamSource = ms;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }
}
