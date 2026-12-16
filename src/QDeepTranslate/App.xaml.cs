using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows;
using QDeepTranslate.Native;
using QDeepTranslate.Services;
using QDeepTranslate.Services.Ocr;
using QDeepTranslate.UI;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using Wpf = System.Windows;

namespace QDeepTranslate;

public partial class App : Wpf.Application
{
    private Mutex? _singleInstanceMutex;
    private Forms.NotifyIcon? _trayIcon;
    private Drawing.Icon? _trayDrawingIcon;

    private SettingsService? _settings;
    private GlossaryService? _glossary;
    private TranslationOrchestrator? _orchestrator;
    private IdleMemoryTrimmer? _memoryTrimmer;
    private WindowsOcrService? _windowsOcr;
    private ClipboardCaptureService? _clipboard;
    private GlobalHookService? _hooks;

    private FloatingIconWindow? _floatingIcon;
    private TranslationPopupWindow? _popup;
    private SettingsWindow? _settingsWindow;
    private Forms.ToolStripMenuItem? _mouseIconToggleItem;
    private Forms.ToolStripMenuItem? _secondLayerToggleItem;
    private Forms.ToolStripMenuItem? _ocrMenuItem;
    private Forms.ToolStripMenuItem? _writeMenuItem;
    private CancellationTokenSource? _visionOcrCts;
    private bool _ocrActive;
    private bool _suppressTrayToggleEvent;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => string.Equals(a, "--self-check", StringComparison.OrdinalIgnoreCase)))
        {
            int code = RunSelfCheck();
            Shutdown(code);
            return;
        }

        int qcIdx = Array.FindIndex(e.Args, a => string.Equals(a, "--render-qc", StringComparison.OrdinalIgnoreCase));
        if (qcIdx >= 0)
        {
            string outDir = qcIdx + 1 < e.Args.Length && !e.Args[qcIdx + 1].StartsWith("--")
                ? e.Args[qcIdx + 1]
                : Path.Combine(AppContext.BaseDirectory, "qc_renders");
            double dpi = 300;
            int dpiIdx = Array.FindIndex(e.Args, a => string.Equals(a, "--dpi", StringComparison.OrdinalIgnoreCase));
            if (dpiIdx >= 0 && dpiIdx + 1 < e.Args.Length && double.TryParse(e.Args[dpiIdx + 1], out double parsedDpi))
                dpi = parsedDpi;

            int code = UiQcRenderer.RenderAll(outDir, dpi);
            Shutdown(code);
            return;
        }

        _singleInstanceMutex = new Mutex(true, @"Local\QDeepTranslate_SingleInstance_v1", out bool isNew);
        if (!isNew)
        {
            Wpf.MessageBox.Show("QDeepTranslate đang chạy dưới khay hệ thống (System Tray).", "QDeepTranslate",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(0);
            return;
        }

        _settings = new SettingsService();
        _glossary = new GlossaryService(preferredFileName: _settings.Current.GlossaryFileName);
        _orchestrator = new TranslationOrchestrator(_settings, _glossary);
        _orchestrator.WarmUpConnections();
        _windowsOcr = new WindowsOcrService();
        _clipboard = new ClipboardCaptureService();

        _floatingIcon = new FloatingIconWindow();
        _floatingIcon.IconClicked += async (_, pt) => await HandleFloatingIconClickedAsync(pt);

        _popup = new TranslationPopupWindow(_orchestrator, _settings, _clipboard);
        _popup.OpenApiSettingsRequested += (_, _) => OpenSettings(initialTab: 1);
        _popup.ExitAppRequested += (_, _) => ExitApplication();
        _popup.PopupHidden += (_, _) => _visionOcrCts?.Cancel();

        // Lighter while waiting in the tray: 30 s after the last window closes, give unused memory back to Windows
        _memoryTrimmer = new IdleMemoryTrimmer(TimeSpan.FromSeconds(30), () =>
            Current.Windows.OfType<Window>().All(w => !w.IsVisible));
        _popup.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) _memoryTrimmer.Cancel();
            else _memoryTrimmer.Schedule();
        };
        _memoryTrimmer.Schedule();

        _hooks = new GlobalHookService(Dispatcher, _settings.Current);
        _hooks.DoubleTapTriggered += async (_, _) => await HandleDoubleTapAsync();
        _hooks.TranslateHotkeyTriggered += async (_, _) => await HandleTranslateHotkeyAsync();
        _hooks.ReplaceHotkeyTriggered += async (_, _) => await HandleReplaceHotkeyAsync();
        _hooks.OcrHotkeyTriggered += async (_, _) => await HandleOcrAsync();
        _hooks.RewriteHotkeyTriggered += async (_, _) => await HandleRewriteHotkeyAsync();
        _hooks.MouseTextSelected += (_, pt) => HandleMouseSelected(pt);
        _hooks.MouseActivityOutside += (_, pt) =>
        {
            if (_floatingIcon != null && _floatingIcon.IsVisible && !_floatingIcon.ContainsPhysicalPoint(pt))
                _floatingIcon.HideIcon();
        };

        _settings.SettingsChanged += (_, updated) =>
        {
            _hooks?.UpdateSettings(updated);
            _suppressTrayToggleEvent = true;
            if (_mouseIconToggleItem != null)
                _mouseIconToggleItem.Checked = updated.EnableMouseSelectionIcon;
            if (_secondLayerToggleItem != null)
            {
                _secondLayerToggleItem.Checked = updated.EnableSecondTranslationLayer;
                _secondLayerToggleItem.Text = $"Bật lớp dịch thứ 2 ({updated.SecondLayerTargetLanguage.ToUpperInvariant()})";
            }
            _suppressTrayToggleEvent = false;
            if (_ocrMenuItem != null)
                _ocrMenuItem.Text = $"Chụp màn hình OCR ({updated.OcrHotkey})";
            if (_writeMenuItem != null)
                _writeMenuItem.Text = $"Viết lại câu - Write ({updated.RewriteHotkey})";
            if (_trayIcon != null)
                _trayIcon.Text = $"{Models.AppInfo.AppName} ({updated.DoubleTapHotkey})";
        };

        InitializeTrayIcon();
        _hooks.Start();

        _ = CheckForUpdatesSilentlyAsync();
    }

    private int RunSelfCheck()
    {
        try
        {
            var settings = new SettingsService();
            using var glossary = new GlossaryService(preferredFileName: settings.Current.GlossaryFileName, watchForChanges: false);
            var ocr = new WindowsOcrService();
            var ocrLangs = ocr.GetAvailableLanguages();
            var monitors = MonitorDpiHelper.EnumerateMonitors();

            var summary =
                $"QDeepTranslate Self-Check OK\n" +
                $"PrimaryTrigger={settings.Current.DoubleTapHotkey} (Enabled={settings.Current.EnableDoubleCtrlC})\n" +
                $"RewriteHotkey={settings.Current.RewriteHotkey}\n" +
                $"GlossaryPath={glossary.ActiveFilePath} (Count={glossary.Count})\n" +
                $"WindowsOcrLangs={string.Join(",", ocrLangs)}\n" +
                $"Monitors={monitors.Count} ({string.Join("; ", monitors.Select(m => $"{m.Bounds.Width}x{m.Bounds.Height}@{m.DpiScale:0.##}x"))})";

            Console.WriteLine(summary);
            File.WriteAllText(Path.Combine(AppDataPaths.ResolveUserDataDirectory(), "_self_check.log"), summary);
            return glossary.Count > 0 && monitors.Count > 0 ? 0 : 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Self-Check FAILED: {ex}");
            return 1;
        }
    }

    private void InitializeTrayIcon()
    {
        _trayDrawingIcon = CreateVectorTrayIcon();
        var menu = new Forms.ContextMenuStrip();

        var quickItem = new Forms.ToolStripMenuItem("Dịch nhanh (mở hộp nhập)");
        quickItem.Click += async (_, _) => await OpenManualTranslateAsync();

        _ocrMenuItem = new Forms.ToolStripMenuItem($"Chụp màn hình OCR ({_settings!.Current.OcrHotkey})");
        _ocrMenuItem.Click += async (_, _) => await HandleOcrAsync();

        _writeMenuItem = new Forms.ToolStripMenuItem($"Viết lại câu - Write ({_settings.Current.RewriteHotkey})");
        _writeMenuItem.Click += async (_, _) => await HandleRewriteHotkeyAsync();

        _mouseIconToggleItem = new Forms.ToolStripMenuItem("Bật icon nổi khi bôi đen")
        {
            Checked = _settings.Current.EnableMouseSelectionIcon,
            CheckOnClick = true
        };
        _mouseIconToggleItem.CheckedChanged += (_, _) =>
        {
            if (_settings == null || _suppressTrayToggleEvent) return;
            _settings.Current.EnableMouseSelectionIcon = _mouseIconToggleItem.Checked;
            _settings.Save(_settings.Current);
        };

        _secondLayerToggleItem = new Forms.ToolStripMenuItem(
            $"Bật lớp dịch thứ 2 ({_settings.Current.SecondLayerTargetLanguage.ToUpperInvariant()})")
        {
            Checked = _settings.Current.EnableSecondTranslationLayer,
            CheckOnClick = true
        };
        _secondLayerToggleItem.CheckedChanged += (_, _) =>
        {
            if (_settings == null || _suppressTrayToggleEvent) return;
            _settings.Current.EnableSecondTranslationLayer = _secondLayerToggleItem.Checked;
            _settings.Save(_settings.Current);
        };

        var undoExcelItem = new Forms.ToolStripMenuItem("Hoàn tác thay thế Excel gần nhất") { Enabled = false };
        undoExcelItem.Click += (_, _) =>
        {
            int n = ExcelComBridge.UndoLastWrite();
            _trayIcon?.ShowBalloonTip(2500, "QDeepTranslate",
                n > 0 ? $"Đã khôi phục {n} ô Excel về nội dung trước khi thay thế." : "Không hoàn tác được (Excel đã đóng hoặc ô đã thay đổi).",
                n > 0 ? Forms.ToolTipIcon.Info : Forms.ToolTipIcon.Warning);
        };
        menu.Opening += (_, _) => undoExcelItem.Enabled = ExcelComBridge.CanUndo;

        var settingsItem = new Forms.ToolStripMenuItem("Cài đặt...");
        settingsItem.Click += (_, _) => OpenSettings();

        var aboutItem = new Forms.ToolStripMenuItem("Thông tin & Cập nhật...");
        aboutItem.Click += (_, _) => OpenSettings(initialTab: 4);

        var exitItem = new Forms.ToolStripMenuItem("Thoát");
        exitItem.Click += (_, _) => ExitApplication();

        menu.Items.Add(quickItem);
        menu.Items.Add(_ocrMenuItem);
        menu.Items.Add(_writeMenuItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_mouseIconToggleItem);
        menu.Items.Add(_secondLayerToggleItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(undoExcelItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(settingsItem);
        menu.Items.Add(aboutItem);
        menu.Items.Add(exitItem);

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _trayDrawingIcon,
            Text = $"QDeepTranslate ({_settings.Current.DoubleTapHotkey})",
            Visible = true,
            ContextMenuStrip = menu
        };

        _trayIcon.DoubleClick += async (_, _) => await OpenManualTranslateAsync();
    }

    private void HandleMouseSelected(PhysicalPoint pt)
    {
        if (_ocrActive || _settings == null || _floatingIcon == null) return;
        // A pinned popup stays open on purpose, so still offer the quick-translate icon for new selections.
        if (_popup != null && _popup.IsVisible && !_popup.IsPinned) return;

        bool dark = string.Equals(_settings.Current.Theme, "Dark", StringComparison.OrdinalIgnoreCase);
        _floatingIcon.ShowNearPoint(pt, _settings.Current.MouseIconAutoHideMs, dark);
    }

    private async Task HandleFloatingIconClickedAsync(PhysicalPoint anchorPt)
    {
        _orchestrator?.WarmUpConnections(); // open connections while the text is being captured
        if (_clipboard == null || _popup == null) return;
        string? text = await _clipboard.CaptureSelectionAsync();
        if (string.IsNullOrWhiteSpace(text)) return;
        await _popup.ShowAndTranslateAsync(text, anchorPt, fromSpreadsheet: _clipboard.LastCaptureWasSpreadsheet);
    }

    private async Task HandleDoubleTapAsync()
    {
        _orchestrator?.WarmUpConnections(); // open connections while the text is being captured
        if (_clipboard == null || _popup == null || _floatingIcon == null) return;
        _floatingIcon.HideIcon();

        var pt = MonitorDpiHelper.GetCursorPhysicalPosition();
        string? text = await _clipboard.ReadCurrentClipboardTextAsync(initialWaitMs: 35);
        if (string.IsNullOrWhiteSpace(text)) return;

        // Excel in front: remember the exact cells so the result can be written back cell by cell
        var excelSelection = ExcelComBridge.IsExcelForeground() ? ExcelComBridge.CaptureSelection() : null;
        bool fromSheet = _clipboard.LastCaptureWasSpreadsheet || excelSelection != null;
        await _popup.ShowAndTranslateAsync(text, pt, fromSpreadsheet: fromSheet, excelSelection: excelSelection,
            sourceHtml: _clipboard.LastCapturedHtml);
    }

    private async Task HandleTranslateHotkeyAsync()
    {
        _orchestrator?.WarmUpConnections(); // open connections while the text is being captured
        if (_clipboard == null || _popup == null || _floatingIcon == null) return;
        _floatingIcon.HideIcon();

        var pt = MonitorDpiHelper.GetCursorPhysicalPosition();
        string? text = await _clipboard.CaptureSelectionAsync();
        if (string.IsNullOrWhiteSpace(text)) return;

        // Excel in front: remember the exact cells so the result can be written back cell by cell
        var excelSelection = ExcelComBridge.IsExcelForeground() ? ExcelComBridge.CaptureSelection() : null;
        bool fromSheet = _clipboard.LastCaptureWasSpreadsheet || excelSelection != null;
        await _popup.ShowAndTranslateAsync(text, pt, fromSpreadsheet: fromSheet, excelSelection: excelSelection,
            sourceHtml: _clipboard.LastCapturedHtml);
    }

    private async Task HandleRewriteHotkeyAsync()
    {
        _orchestrator?.WarmUpConnections(); // open connections while the text is being captured
        if (_clipboard == null || _popup == null || _floatingIcon == null) return;
        _floatingIcon.HideIcon();

        var pt = MonitorDpiHelper.GetCursorPhysicalPosition();
        string? text = await _clipboard.CaptureSelectionAsync();
        await _popup.ShowAndRewriteAsync(text ?? string.Empty, pt, focusInput: string.IsNullOrWhiteSpace(text));
    }

    private async Task HandleReplaceHotkeyAsync()
    {
        _orchestrator?.WarmUpConnections(); // open connections while the text is being captured
        if (_clipboard == null || _orchestrator == null || _floatingIcon == null) return;
        _floatingIcon.HideIcon();

        string? text = await _clipboard.CaptureSelectionAsync();
        if (string.IsNullOrWhiteSpace(text)) return;
        var excelSelection = ExcelComBridge.IsExcelForeground() ? ExcelComBridge.CaptureSelection() : null;
        bool fromSheet = _clipboard.LastCaptureWasSpreadsheet || excelSelection != null;
        string? sourceHtml = _clipboard.LastCapturedHtml;
        var s = _settings!.Current;

        var res = fromSheet
            ? await _orchestrator.TranslateCellsAsync(text)
            : await _orchestrator.TranslateAsync(text);
        if (res.Success && !string.IsNullOrWhiteSpace(res.TranslatedText))
        {
            // "Dịch/EN" / "Dịch/VN": put the English / Vietnamese version under the translation
            if (BilingualFormatter.NeedsCompanionTranslation(s.BilingualMode, LanguageDetector.Detect(text), res.TargetLanguage))
            {
                string companionLang = BilingualFormatter.CompanionLanguage(s.BilingualMode)!;
                var companion = fromSheet
                    ? await _orchestrator.TranslateCellsAsync(text, null, companionLang)
                    : await _orchestrator.TranslateAsync(text, explicitTargetLang: companionLang);
                if (companion.Success)
                {
                    res = new Models.TranslationResult
                    {
                        Success = true,
                        TranslatedText = res.TranslatedText,
                        TargetLanguage = res.TargetLanguage,
                        EngineUsed = res.EngineUsed,
                        TranslatedCells = res.TranslatedCells,
                        SourceCells = res.SourceCells != null ? (companion.TranslatedCells ?? res.SourceCells) : null,
                        ExtractedSourceText = companion.TranslatedText,
                        DetectedSourceLanguage = companionLang
                    };
                    text = companion.TranslatedText;
                }
            }

            // Excel: write straight into each cell — bilingual text stays inside ONE cell, merges/format kept
            if (fromSheet && excelSelection != null && SpreadsheetOutput.HasCells(res) &&
                ExcelComBridge.MatchesGrid(excelSelection, res.SourceCells!) &&
                ExcelComBridge.WriteCells(excelSelection, (r, c) => SpreadsheetOutput.CellValueAt(res, s.BilingualMode, r, c)) >= 0)
            {
                return;
            }

            string output;
            string? html = null;
            if (fromSheet && SpreadsheetOutput.HasCells(res))
            {
                // Spreadsheet (Excel / Google Sheets / Excel for the web): every value goes back into its own cell;
                // the HTML table keeps line breaks inside the cell in web spreadsheets.
                output = SpreadsheetOutput.BuildClipboard(res, s.BilingualMode);
                html = SpreadsheetOutput.BuildClipboardHtml(res, s.BilingualMode, sourceHtml);
            }
            else
            {
                string formatted = BilingualFormatter.Format(
                    text, res.TranslatedText, LanguageDetector.Detect(text), res.TargetLanguage, s.BilingualMode);
                output = BilingualFormatter.ApplyLayout(formatted, s.CopyLayout);
            }
            await _clipboard.ReplaceSelectionAsync(output, html);
        }
        else if (_popup != null)
        {
            var pt = MonitorDpiHelper.GetCursorPhysicalPosition();
            _popup.ShowPrecomputedResult(text, res, pt);
        }
    }

    private async Task HandleOcrAsync()
    {
        _orchestrator?.WarmUpConnections(); // open connections while the text is being captured
        if (_ocrActive || _settings == null || _windowsOcr == null || _orchestrator == null || _popup == null)
            return;

        _ocrActive = true;
        _floatingIcon?.HideIcon();

        try
        {
            string defaultMode = _settings.Current.DefaultOcrMode == "AiVision"
                ? "AiVision"
                : _settings.Current.WindowsOcrLanguage switch
                {
                    "en-US" => "WinEn",
                    "ja" => "WinJa",
                    _ => "WinAuto"
                };

            var outcome = await OcrSnipCoordinator.CaptureAndSelectAsync(defaultMode);
            if (outcome.Cancelled || outcome.CroppedBitmap == null)
                return;

            using var bmp = outcome.CroppedBitmap;

            if (outcome.Mode == "AiVision")
            {
                await RunAiVisionOcrAsync(bmp, outcome.AnchorPoint);
                return;
            }

            string ocrLang = outcome.Mode switch
            {
                "WinEn" => "en-US",
                "WinJa" => "ja",
                _ => "auto"
            };

            var ocrRes = await _windowsOcr.RecognizeAsync(bmp, ocrLang);

            // Smart auto-upgrade: when WinAuto hits garbled Vietnamese/mixed text and AI is configured, use AI Vision OCR
            if (outcome.Mode == "WinAuto" &&
                _orchestrator.AiEngine.IsConfigured() &&
                (!ocrRes.Success || string.IsNullOrWhiteSpace(ocrRes.Text) || WindowsOcrService.LooksLikeGarbledVietnamese(ocrRes.Text)))
            {
                await RunAiVisionOcrAsync(bmp, outcome.AnchorPoint);
                return;
            }

            if (!ocrRes.Success || string.IsNullOrWhiteSpace(ocrRes.Text))
            {
                string msg = ocrRes.ErrorMessage ?? "Không nhận diện được chữ trong vùng đã chọn. Hãy thử chế độ AI Vision.";
                _popup.ShowPrecomputedResult(
                    "[OCR]",
                    new Models.TranslationResult { Success = false, ErrorMessage = msg, EngineUsed = "OCR" },
                    outcome.AnchorPoint);
                return;
            }

            await _popup.ShowAndTranslateAsync(ocrRes.Text, outcome.AnchorPoint);
        }
        finally
        {
            _ocrActive = false;
        }
    }

    private async Task RunAiVisionOcrAsync(Drawing.Bitmap bmp, PhysicalPoint anchorPoint)
    {
        if (_orchestrator == null || _popup == null) return;
        _visionOcrCts?.Cancel();
        _visionOcrCts?.Dispose();
        _visionOcrCts = new CancellationTokenSource();
        var ct = _visionOcrCts.Token;

        byte[] pngBytes = ScreenCaptureService.BitmapToPngBytes(bmp);
        _popup.ShowLoadingState("[AI Vision OCR]", "Đang đọc ảnh & dịch bằng AI Vision...", anchorPoint);

        try
        {
            var aiResult = await _orchestrator.TranslateImageWithAiAsync(pngBytes, ct: ct);
            if (!ct.IsCancellationRequested)
                _popup.ShowPrecomputedResult(aiResult.ExtractedSourceText ?? "[AI Vision OCR]", aiResult, anchorPoint);
        }
        catch (OperationCanceledException)
        {
            // Popup was closed mid-OCR; do not reopen
        }
    }

    private async Task OpenManualTranslateAsync()
    {
        if (_popup == null) return;
        var pt = MonitorDpiHelper.GetCursorPhysicalPosition();
        await _popup.ShowAndTranslateAsync(string.Empty, pt, focusInput: true);
    }

    private void OpenSettings(int? initialTab = null)
    {
        if (_settings == null || _glossary == null || _windowsOcr == null) return;

        if (_settingsWindow != null && _settingsWindow.IsVisible)
        {
            if (initialTab.HasValue) _settingsWindow.SelectTab(initialTab.Value);
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, _glossary, _windowsOcr);
        if (_hooks != null) _hooks.SuspendHotkeys = true;
        _settingsWindow.ExitForUpdateRequested += (_, _) => ExitApplication();
        _settingsWindow.Closed += (_, _) =>
        {
            if (_hooks != null) _hooks.SuspendHotkeys = false;
            _settingsWindow = null;
        };
        if (initialTab.HasValue) _settingsWindow.SelectTab(initialTab.Value);
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private async Task CheckForUpdatesSilentlyAsync()
    {
        if (_settings == null || !_settings.Current.AutoCheckUpdates) return;
        string repo = UpdateService.ResolveEffectiveRepo(_settings.Current.UpdateGitHubRepo);
        if (string.IsNullOrWhiteSpace(repo)) return;

        try
        {
            await Task.Delay(5000);
            var res = await UpdateService.CheckForUpdatesAsync(repo);
            if (res.Success && res.HasUpdate)
            {
                _trayIcon?.ShowBalloonTip(
                    4000,
                    "QDeepTranslate — Có bản mới!",
                    $"Đã có phiên bản v{res.LatestVersion}. Chuột phải icon → Thông tin & Cập nhật để nâng cấp.",
                    Forms.ToolTipIcon.Info);
            }
        }
        catch { }
    }

    private void ExitApplication()
    {
        _hooks?.Dispose();
        _glossary?.Dispose();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _trayDrawingIcon?.Dispose();
        _singleInstanceMutex?.Dispose();
        Shutdown(0);
    }

    private static Drawing.Icon CreateVectorTrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Drawing.Color.Transparent);

        using var bgBrush = new SolidBrush(Drawing.Color.FromArgb(37, 99, 235));
        using var path = new GraphicsPath();
        int r = 7;
        path.AddArc(1, 1, r * 2, r * 2, 180, 90);
        path.AddArc(30 - r * 2, 1, r * 2, r * 2, 270, 90);
        path.AddArc(30 - r * 2, 30 - r * 2, r * 2, r * 2, 0, 90);
        path.AddArc(1, 30 - r * 2, r * 2, r * 2, 90, 90);
        path.CloseFigure();
        g.FillPath(bgBrush, path);

        using var pen = new Pen(Drawing.Color.White, 3.2f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        g.DrawEllipse(pen, 8, 7, 14, 14);
        g.DrawLine(pen, 19, 18, 24, 24);

        return Drawing.Icon.FromHandle(bmp.GetHicon());
    }
}
