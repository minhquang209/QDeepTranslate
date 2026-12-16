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

            // 3. Popup Dark Mode + Missing Key CTA + Dark Glossary Strip
            {
                settings.Current.Theme = "Dark";
                var popup = new TranslationPopupWindow(orchestrator, settings, clipboard);
                var src = "Inspect Smoke Exhaust damper interlock before commissioning.";
                var matched = glossary.FindMatches(src);
                popup.LoadQcDemoState(
                    isWriteMode: false,
                    showDiff: false,
                    sourceText: src,
                    result: new TranslationResult
                    {
                        Success = false,
                        EngineUsed = "AI",
                        DetectedSourceLanguage = "en",
                        TargetLanguage = "vi",
                        ErrorMessage = "Chưa nhập Gemini, OpenAI hoặc Claude API Key trong Cài đặt.",
                        MatchedGlossary = matched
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

            // 11. Long Bilingual Text (Dark) verifying auto-expand without scrollbars & GridSplitter divider
            {
                settings.Current.Theme = "Dark";
                var longPopup = new TranslationPopupWindow(orchestrator, settings, clipboard);
                var src = "Sang Câu 4 (Câu cuối — Đánh mã phân đoạn IM và mã địa chỉ Node L1-001..L1-137): Vì đã chốt tuyển FACP-01 đặt tại 2058 và 1 Loop duy nhất cho 2F, bạn muốn xử lý mã Node ngay trong Part 2B theo cách nào? (Lưu ý: ngay sau khi chốt câu này, bước đầu tiên mình sẽ ẩn toàn bộ lớp Không in (Plot=NO) trên Live CAD để mặt bằng thoáng sạch trước khi vẽ dây Part 2B.)";
                var dst = "Go to Question 4 (Last sentence — Enter IM segment code and Node address code L1-001..L1-137): Since you have locked position FACP-01 at 2058 and 1 unique Loop for 2F, how do you want to handle the Node code right in Part 2B? (Note: right after finishing this sentence, the first step is to hide the entire Do Not Print layer (Plot=NO) on Live CAD so that the surface is clear and clean before drawing Part 2B.)";
                longPopup.LoadQcDemoState(
                    isWriteMode: false,
                    showDiff: false,
                    sourceText: src,
                    overrideWidth: null,
                    result: new TranslationResult
                    {
                        Success = true,
                        EngineUsed = "Google",
                        DetectedSourceLanguage = "vi",
                        TargetLanguage = "en",
                        TranslatedText = dst
                    });
                RenderAndRecord(longPopup, Path.Combine(outputDirectory, "11_Popup_LongText_NoScroll_Dark.png"), dpi, "#020617", manifestLines);
            }

            // 12. Settings Window Dark Mode (Tab 4)
            {
                settings.Current.Theme = "Dark";
                var darkSettings = new SettingsWindow(settings, glossary, ocrService);
                darkSettings.SelectTab(3);
                RenderAndRecord(darkSettings, Path.Combine(outputDirectory, "12_Settings_Tab4_Dark.png"), dpi, "#0F172A", manifestLines);
            }

            // 13. Dual-Layer Popup Light (EN -> (1) VI + (2) JA + Glossary)
            {
                settings.Current.Theme = "Light";
                var dualLight = new TranslationPopupWindow(orchestrator, settings, clipboard);
                var src = "Verify Air Handling Unit (AHU) capacity, Chiller supply temperature 7°C, and cleanroom Pressure Differential 15 Pa.";
                var matched = glossary.FindMatches(src);
                dualLight.LoadQcDemoState(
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
                    },
                    secondLayerResult: new TranslationResult
                    {
                        Success = true,
                        EngineUsed = "Google",
                        DetectedSourceLanguage = "en",
                        TargetLanguage = "ja",
                        TranslatedText = "エアハンドリングユニット（AHU）の能力、チラーの往水温度7°C、およびクリーンルームの差圧15 Paを確認してください。"
                    },
                    forceSecondLayerVisible: true);
                RenderAndRecord(dualLight, Path.Combine(outputDirectory, "13_Popup_DualLayer_Light.png"), dpi, "#E2E8F0", manifestLines);
            }

            // 14. Dual-Layer Popup Dark (EN -> (1) VI + (2) JA)
            {
                settings.Current.Theme = "Dark";
                var dualDark = new TranslationPopupWindow(orchestrator, settings, clipboard);
                var src = "Inspect Smoke Exhaust damper interlock before commissioning.";
                var matched = glossary.FindMatches(src);
                dualDark.LoadQcDemoState(
                    isWriteMode: false,
                    showDiff: false,
                    sourceText: src,
                    result: new TranslationResult
                    {
                        Success = true,
                        EngineUsed = "AI",
                        DetectedSourceLanguage = "en",
                        TargetLanguage = "vi",
                        TranslatedText = "Kiểm tra liên động van chặn khói hệ thống Hút khói trước khi chạy thử nghiệm thu.",
                        MatchedGlossary = matched
                    },
                    secondLayerResult: new TranslationResult
                    {
                        Success = true,
                        EngineUsed = "AI",
                        DetectedSourceLanguage = "en",
                        TargetLanguage = "ja",
                        TranslatedText = "試運転の前に排煙ダンパーのインターロックを確認してください。"
                    },
                    forceSecondLayerVisible: true);
                RenderAndRecord(dualDark, Path.Combine(outputDirectory, "14_Popup_DualLayer_Dark.png"), dpi, "#020617", manifestLines);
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
