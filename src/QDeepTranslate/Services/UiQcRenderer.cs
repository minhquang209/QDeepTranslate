using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QDeepTranslate.Models;
using QDeepTranslate.Native;
using QDeepTranslate.Services.Ocr;
using QDeepTranslate.UI;
using Wpf = System.Windows;

namespace QDeepTranslate.Services;

public static class UiQcRenderer
{
    public static int RenderAll(string outputDirectory, double dpi = 300)
    {
        if (dpi is < 72 or > 600) dpi = 300;
        Directory.CreateDirectory(outputDirectory);

        string tempConfigDir = Path.Combine(Path.GetTempPath(), $"QDeepQc_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempConfigDir);

        var manifestLines = new List<string>
        {
            $"QDeepTranslate Visual QC Render Report | DPI={dpi:0}"
        };

        try
        {
            var settings = new SettingsService(tempConfigDir);
            using var glossary = new GlossaryService(tempConfigDir, "glossary.xlsx", watchForChanges: false);
            var orchestrator = new TranslationOrchestrator(settings, glossary);
            var ocrService = new WindowsOcrService();
            var clipboard = new ClipboardCaptureService();

            // 1. Popup Translate (Light + Glossary Chips)
            {
                settings.Current.Theme = "Light";
                var popup = new TranslationPopupWindow(orchestrator, settings, clipboard);
                var src = "Verify Air Handling Unit (AHU) capacity, Chiller supply temperature 7°C, and cleanroom Pressure Differential 15 Pa.";
                var matched = glossary.FindMatches(src);
                popup.LoadQcDemoState(
                    isWriteMode: false,
                    showDiff: false,
                    sourceText: src,
                    result: new TranslationResult
                    {
                        Success = true,
                        EngineUsed = "Google",
                        DetectedSourceLanguage = "en",
                        TargetLanguage = "vi",
                        TranslatedText = "Kiểm tra công suất Bộ xử lý không khí (AHU), nhiệt độ nước cấp Chiller 7°C và Chênh lệch áp suất phòng sạch 15 Pa.",
                        MatchedGlossary = matched
                    });
                RenderAndRecord(popup, Path.Combine(outputDirectory, "01_Popup_Translate_Light_Glossary.png"), dpi, "#E2E8F0", manifestLines);
            }

            // 2. Popup Write Mode + Diff ON (Light + Email CĐT)
            {
                settings.Current.Theme = "Light";
                var popup = new TranslationPopupWindow(orchestrator, settings, clipboard);
                var src = "Bên mình gửi lại bản vẽ AHU tầng 2 nhé, anh xem giúp gấp để triển khai thi công.";
                var matched = glossary.FindMatches(src);
                popup.LoadQcDemoState(
                    isWriteMode: true,
                    showDiff: true,
                    sourceText: src,
                    writeStyle: RewriteStyle.FormalEmail,
                    result: new TranslationResult
                    {
                        Success = true,
                        EngineUsed = "Write",
                        DetectedSourceLanguage = "vi",
                        TargetLanguage = "vi",
                        TranslatedText = "Kính gửi Quý Chủ đầu tư, chúng tôi xin gửi bản vẽ cập nhật hệ thống AHU tầng 2. Kính mong Quý đơn vị xem xét và phản hồi sớm để kịp tiến độ thi công.",
                        MatchedGlossary = matched
                    });
                RenderAndRecord(popup, Path.Combine(outputDirectory, "02_Popup_Write_Diff_Light.png"), dpi, "#E2E8F0", manifestLines);
            }

            // 3. Popup Dark Mode + Missing Key CTA
            {
                settings.Current.Theme = "Dark";
                var popup = new TranslationPopupWindow(orchestrator, settings, clipboard);
                popup.LoadQcDemoState(
                    isWriteMode: false,
                    showDiff: false,
                    sourceText: "Inspect Smoke Exhaust damper interlock before commissioning.",
                    result: new TranslationResult
                    {
                        Success = false,
                        EngineUsed = "AI",
                        DetectedSourceLanguage = "en",
                        TargetLanguage = "vi",
                        ErrorMessage = "Chưa nhập Gemini hoặc OpenAI API Key trong Cài đặt."
                    });
                RenderAndRecord(popup, Path.Combine(outputDirectory, "03_Popup_Dark_MissingKey.png"), dpi, "#020617", manifestLines);
            }

            // 4. Floating Icon (Light)
            {
                var icon = new FloatingIconWindow();
                icon.PrepareQcDemo(dark: false);
                RenderAndRecord(icon, Path.Combine(outputDirectory, "04_FloatingIcon_Light.png"), dpi, "#E2E8F0", manifestLines);
            }

            // 5-8 & 10. Settings Tabs 1..5
            settings.Current.Theme = "Light";
            for (int tab = 0; tab < 5; tab++)
            {
                var win = new SettingsWindow(settings, glossary, ocrService);
                win.SelectTab(tab);
                if (tab == 1)
                    win.SetQcDemoStatus("OK (218 ms) — Tự chọn model tốt nhất của tài khoản: gemini-flash-lite-latest");
                else if (tab == 4)
                    win.SetQcDemoUpdateState();

                string fileName = tab switch
                {
                    0 => "05_Settings_Tab1_Hotkeys.png",
                    1 => "06_Settings_Tab2_Api.png",
                    2 => "07_Settings_Tab3_OcrGlossary.png",
                    3 => "08_Settings_Tab4_ThemeSystem.png",
                    _ => "10_Settings_Tab5_AboutUpdate.png"
                };

                RenderAndRecord(win, Path.Combine(outputDirectory, fileName), dpi, "#F8FAFC", manifestLines);
            }

            // 9. Resized Wide Popup (720 DIP) verifying capped responsive typography scaling
            {
                settings.Current.Theme = "Light";
                var widePopup = new TranslationPopupWindow(orchestrator, settings, clipboard);
                var src = "Verify Air Handling Unit (AHU) capacity, Chiller supply temperature 7°C, and cleanroom Pressure Differential 15 Pa.";
                var matched = glossary.FindMatches(src);
                widePopup.LoadQcDemoState(
                    isWriteMode: false,
                    showDiff: false,
                    sourceText: src,
                    overrideWidth: 720,
                    result: new TranslationResult
                    {
                        Success = true,
                        EngineUsed = "Google",
                        DetectedSourceLanguage = "en",
                        TargetLanguage = "vi",
                        TranslatedText = "Kiểm tra công suất Bộ xử lý không khí (AHU), nhiệt độ nước cấp Chiller 7°C và Chênh lệch áp suất phòng sạch 15 Pa.",
                        MatchedGlossary = matched
                    });
                RenderAndRecord(widePopup, Path.Combine(outputDirectory, "09_Popup_Resized_Wide_Light.png"), dpi, "#E2E8F0", manifestLines);
            }

            File.WriteAllLines(Path.Combine(outputDirectory, "qc_manifest.txt"), manifestLines);
            Console.WriteLine(string.Join(Environment.NewLine, manifestLines));
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"QC Render FAILED: {ex}");
            return 1;
        }
        finally
        {
            try { Directory.Delete(tempConfigDir, recursive: true); } catch { }
        }
    }

    private static void RenderAndRecord(
        Window win,
        string outPath,
        double dpi,
        string backdropHex,
        List<string> manifestLines)
    {
        var (pxW, pxH) = RenderWindowToPng(win, outPath, dpi, backdropHex);
        long bytes = new FileInfo(outPath).Length;
        manifestLines.Add($"{Path.GetFileName(outPath)} | {pxW}x{pxH} px @ {dpi:0} DPI | {bytes:N0} bytes");
    }

    private static (int pxW, int pxH) RenderWindowToPng(Window win, string outPath, double dpi, string backdropHex)
    {
        win.ShowActivated = false;
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        win.Left = -32000;
        win.Top = -32000;
        win.ShowInTaskbar = false;

        try
        {
            win.Show();
            PumpRender(win.Dispatcher);
            win.UpdateLayout();
            PumpRender(win.Dispatcher);

            var target = win.Content as FrameworkElement ?? win;
            double widthDip = target.ActualWidth > 1 ? target.ActualWidth : win.ActualWidth;
            double heightDip = target.ActualHeight > 1 ? target.ActualHeight : win.ActualHeight;

            if (widthDip <= 1) widthDip = win.Width > 1 ? win.Width : 400;
            if (heightDip <= 1) heightDip = win.Height > 1 ? win.Height : 300;

            int pxW = Math.Max(1, (int)Math.Ceiling(widthDip * dpi / 96.0));
            int pxH = Math.Max(1, (int)Math.Ceiling(heightDip * dpi / 96.0));

            var rtb = new RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var bgColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(backdropHex);
                dc.DrawRectangle(new SolidColorBrush(bgColor), null, new Rect(0, 0, widthDip, heightDip));
                dc.DrawRectangle(new VisualBrush(target), null, new Rect(0, 0, widthDip, heightDip));
            }
            rtb.Render(dv);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None);
            encoder.Save(fs);

            return (pxW, pxH);
        }
        finally
        {
            try { win.Close(); } catch { }
        }
    }

    private static void PumpRender(Dispatcher dispatcher)
    {
        dispatcher.Invoke(() => { }, DispatcherPriority.Render);
    }
}
