using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using QDeepTranslate.Models;
using QDeepTranslate.Services;
using QDeepTranslate.Services.Ocr;

namespace QDeepTranslate.UI;

public partial class SettingsWindow : Window
{
    private const string StartupRunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "QDeepTranslate";

    private readonly SettingsService _settings;
    private readonly GlossaryService _glossary;
    private readonly WindowsOcrService _ocrService;
    private UpdateCheckResult? _lastUpdateResult;
    private bool _suppressThemePreview;
    private bool _suppressLangRoutingPreview;

    public event EventHandler? ExitForUpdateRequested;

    public SettingsWindow(SettingsService settings, GlossaryService glossary, WindowsOcrService ocrService)
    {
        InitializeComponent();
        Title = $"Cài đặt {AppInfo.AppName} v{AppInfo.CurrentVersion}";
        _settings = settings;
        _glossary = glossary;
        _ocrService = ocrService;
        LoadToUi();
    }

    public void SelectApiTab() => MainTabControl.SelectedIndex = 1;

    public void SelectAboutTab() => MainTabControl.SelectedIndex = 4;

    public void SelectTab(int index) =>
        MainTabControl.SelectedIndex = Math.Clamp(index, 0, MainTabControl.Items.Count - 1);

    public void SetQcDemoStatus(string geminiStatus)
    {
        TxtGeminiStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 163, 74));
        TxtGeminiStatus.Text = geminiStatus;
    }

    public void SetQcDemoUpdateState()
    {
        TxtUpdateStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 163, 74));
        TxtUpdateStatus.Text = $"Đã có bản mới v1.1.0 (bạn đang dùng v{AppInfo.CurrentVersion}).";
        BtnInstallUpdate.Visibility = Visibility.Visible;
        BtnOpenReleasePage.Visibility = Visibility.Visible;
        TxtReleaseNotes.Text =
            "• Cải thiện tốc độ dịch & viết lại câu AI (~1s)\n" +
            "• Tự động nhận diện văn bản pha Anh–Việt\n" +
            "• Giữ nguyên settings.json (API Key) và glossary.xlsx khi cập nhật";
    }

    private void LoadToUi()
    {
        var s = _settings.Current;

        ChkEnableDoubleTap.IsChecked = s.EnableDoubleCtrlC;
        TxtDoubleTapHotkey.Text = s.DoubleTapHotkey;
        TxtDoubleTapThreshold.Text = s.DoubleCtrlCThresholdMs.ToString();
        TxtTranslateHotkey.Text = s.TranslateHotkey;
        TxtReplaceHotkey.Text = s.ReplaceHotkey;
        TxtOcrHotkey.Text = s.OcrHotkey;
        TxtRewriteHotkey.Text = s.RewriteHotkey;
        ChkMouseSelectionIcon.IsChecked = s.EnableMouseSelectionIcon;
        TxtAutoHideMs.Text = s.MouseIconAutoHideMs.ToString();

        SelectComboByTag(CmbActiveEngine, s.ActiveEngine);
        SelectComboByTag(CmbAiProvider, s.AiProvider);
        var prio = s.EnginePriority ?? new List<string>();
        var prioCombos = new[] { CmbPriority1, CmbPriority2, CmbPriority3, CmbPriority4, CmbPriority5 };
        for (int i = 0; i < prioCombos.Length; i++)
            SelectComboByTag(prioCombos[i], i < prio.Count ? prio[i] ?? string.Empty : string.Empty);
        SelectComboByTag(CmbBilingualLayer1, BilingualFormatter.Normalize(s.BilingualMode));
        SelectComboByTag(CmbBilingualLayer2, BilingualFormatter.Normalize(s.BilingualModeLayer2));

        PwdGemini.Password = _settings.GetGeminiApiKey();
        TxtGeminiModel.Text = s.GeminiModel;
        PwdOpenAi.Password = _settings.GetOpenAIApiKey();
        TxtOpenAiBaseUrl.Text = s.OpenAIBaseUrl;
        TxtOpenAiModel.Text = s.OpenAIModel;
        PwdClaude.Password = _settings.GetClaudeApiKey();
        CmbClaudeModel.Text = string.IsNullOrWhiteSpace(s.ClaudeModel) ? "claude-haiku-5-5" : s.ClaudeModel;

        SelectComboByTag(CmbOcrMode, s.DefaultOcrMode switch
        {
            "AiVision" => "AiVision",
            _ => s.WindowsOcrLanguage switch
            {
                "en-US" => "WinEn",
                "ja" => "WinJa",
                _ => "WinAuto"
            }
        });

        var langs = _ocrService.GetAvailableLanguages();
        TxtAvailableOcrLangs.Text = langs.Count > 0 ? string.Join(", ", langs) : "(Chưa cài gói offline)";

        RefreshGlossaryInfo();

        _suppressThemePreview = true;
        SelectComboByTag(CmbTheme, s.Theme);
        _suppressThemePreview = false;
        ApplyTheme(s.Theme);

        _suppressLangRoutingPreview = true;
        SelectComboByTag(CmbPrimaryLang, s.PrimaryTargetLanguage);
        SelectComboByTag(CmbSecondaryLang, s.SecondaryTargetLanguage);
        SelectComboByTag(CmbCloseAction, s.CloseButtonAction);
        ChkEnableSecondLayer.IsChecked = s.EnableSecondTranslationLayer;
        SelectComboByTag(CmbSecondLayerLang, s.SecondLayerTargetLanguage);
        CmbSecondLayerLang.IsEnabled = s.EnableSecondTranslationLayer;
        ChkLayer2AutoSwap.IsChecked = s.SecondLayerAutoSwap;
        _suppressLangRoutingPreview = false;
        UpdateLangRoutingPreview();
        TxtFontSize.Text = s.PopupFontSize.ToString("0.#");
        ChkShowSourcePreview.IsChecked = s.ShowSourcePreview;
        ChkEnableWheelZoom.IsChecked = s.EnableWheelZoomOnPopup;
        ChkRunAtStartup.IsChecked = IsStartupEnabled();
        TxtExcludedProcesses.Text = string.Join(", ", s.ExcludedProcesses);

        TxtAboutTitle.Text = AppInfo.AppName;
        TxtAboutVersion.Text = $"v{AppInfo.CurrentVersion}";
        TxtAboutAuthor.Text = $"Tác giả: {AppInfo.Author}";
        TxtAboutOrigin.Text = AppInfo.OriginNote;
        TxtFullChangelog.Text = AppInfo.FormatFullChangelog();
        ChkAutoCheckUpdates.IsChecked = s.AutoCheckUpdates;
        TxtUpdateStatus.Text = "Nhấn 'Kiểm tra cập nhật' để kiểm tra bản mới nhất từ GitHub Releases.";
        TxtReleaseNotes.Text = "Cập nhật tự động giữ nguyên API Key (settings.json) và từ điển thuật ngữ (glossary.xlsx).";
    }

    private void RefreshGlossaryInfo()
    {
        TxtGlossaryPath.Text = $"File: {_glossary.ActiveFilePath}";
        TxtGlossaryCount.Text = $"Đã nạp: {_glossary.Count} thuật ngữ";
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox cmb, string tag)
    {
        foreach (ComboBoxItem item in cmb.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                cmb.SelectedItem = item;
                return;
            }
        }
        if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
    }

    private void HotkeyBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (sender is not System.Windows.Controls.TextBox tb) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        if (key == Key.Back || key == Key.Delete || key == Key.Tab)
            return;

        var mods = Keyboard.Modifiers;
        if (mods == ModifierKeys.None) return; // Keep manual typing or require modifier

        e.Handled = true;
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");

        int vk = KeyInterop.VirtualKeyFromKey(key);
        string keyName = HotkeySpec.FormatKeyName(vk);
        parts.Add(keyName);

        if (ReferenceEquals(tb, TxtDoubleTapHotkey))
            parts.Add(keyName);

        tb.Text = string.Join("+", parts);
    }

    private void BtnOpenGlossary_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (File.Exists(_glossary.ActiveFilePath))
            {
                Process.Start(new ProcessStartInfo(_glossary.ActiveFilePath) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Không mở được file Glossary: {ex.Message}", "QDeepTranslate");
        }
    }

    private void ChkLayer2AutoSwap_Changed(object sender, RoutedEventArgs e)
    {
        if (!_suppressLangRoutingPreview)
            UpdateLangRoutingPreview();
    }

    private void ChkEnableSecondLayer_Changed(object sender, RoutedEventArgs e)
    {
        if (CmbSecondLayerLang != null)
            CmbSecondLayerLang.IsEnabled = ChkEnableSecondLayer.IsChecked == true;
        UpdateLangRoutingPreview();
    }

    private void LangRoutingControl_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressLangRoutingPreview)
            UpdateLangRoutingPreview();
    }

    private void UpdateLangRoutingPreview()
    {
        if (TxtSecondaryLangLabel == null || TxtLangRoutingPreview == null)
            return;

        string p = (CmbPrimaryLang.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "vi";
        string s = (CmbSecondaryLang.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "en";
        string l2 = (CmbSecondLayerLang.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ja";
        bool l2On = ChkEnableSecondLayer.IsChecked == true;

        string pUp = p.ToUpperInvariant();
        string sUp = s.ToUpperInvariant();
        TxtSecondaryLangLabel.Text = $"Khi nguồn là {pUp} →";

        if (!l2On)
        {
            TxtLangRoutingPreview.Text = $"Ví dụ Lớp 1: Ngoại ngữ → {pUp}   |   Nguồn {pUp} → {sUp}";
            return;
        }

        string enL1 = LanguageDetector.ResolveTargetLanguage("Hello", p, s);
        bool swap = ChkLayer2AutoSwap?.IsChecked == true;
        string enL2 = swap ? LanguageDetector.ResolveSecondTargetLanguage("Hello", enL1, l2) : l2;
        string viL1 = LanguageDetector.ResolveTargetLanguage("Tiếng Việt", p, s);
        string viL2 = swap ? LanguageDetector.ResolveSecondTargetLanguage("Tiếng Việt", viL1, l2) : l2;
        string jaL1 = LanguageDetector.ResolveTargetLanguage("こんにちは", p, s);
        string jaL2 = swap ? LanguageDetector.ResolveSecondTargetLanguage("こんにちは", jaL1, l2) : l2;

        TxtLangRoutingPreview.Text =
            $"Ví dụ: EN → (1) {enL1.ToUpperInvariant()} · (2) {enL2.ToUpperInvariant()}   |   " +
            $"VI → (1) {viL1.ToUpperInvariant()} · (2) {viL2.ToUpperInvariant()}   |   " +
            $"JA → (1) {jaL1.ToUpperInvariant()} · (2) {jaL2.ToUpperInvariant()}";
    }

    private void CmbTheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressThemePreview) return;
        if (CmbTheme.SelectedItem is ComboBoxItem item && item.Tag is string theme)
            ApplyTheme(theme);
    }

    public void ApplyTheme(string? theme)
    {
        bool dark = string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase);
        if (dark)
        {
            // High-contrast dark: pure black surfaces, pure white text
            Resources["WinBg"] = BrushFromRgb(0, 0, 0);
            Resources["CardBg"] = BrushFromRgb(18, 18, 18);
            Resources["SubCardBg"] = BrushFromRgb(0, 0, 0);
            Resources["BorderClr"] = BrushFromRgb(128, 128, 128);
            Resources["SubBorderClr"] = BrushFromRgb(80, 80, 80);
            Resources["TextPrimary"] = BrushFromRgb(255, 255, 255);
            Resources["TextMuted"] = BrushFromRgb(210, 210, 210);
            Resources["InputBg"] = BrushFromRgb(10, 10, 10);
            Resources["BtnBg"] = BrushFromRgb(45, 45, 45);
            Resources["BtnFg"] = BrushFromRgb(255, 255, 255);
        }
        else
        {
            // High-contrast light: pure white surfaces, pure black text
            Resources["WinBg"] = BrushFromRgb(255, 255, 255);
            Resources["CardBg"] = BrushFromRgb(255, 255, 255);
            Resources["SubCardBg"] = BrushFromRgb(245, 245, 245);
            Resources["BorderClr"] = BrushFromRgb(110, 110, 110);
            Resources["SubBorderClr"] = BrushFromRgb(170, 170, 170);
            Resources["TextPrimary"] = BrushFromRgb(0, 0, 0);
            Resources["TextMuted"] = BrushFromRgb(40, 40, 40);
            Resources["InputBg"] = BrushFromRgb(255, 255, 255);
            Resources["BtnBg"] = BrushFromRgb(232, 232, 232);
            Resources["BtnFg"] = BrushFromRgb(0, 0, 0);
        }
    }

    private static SolidColorBrush BrushFromRgb(byte r, byte g, byte b) =>
        new(System.Windows.Media.Color.FromRgb(r, g, b));

    private void BtnAddGlossaryTerm_Click(object sender, RoutedEventArgs e)
    {
        string src = TxtNewTermSource.Text.Trim();
        string tgt = TxtNewTermTarget.Text.Trim();
        string note = TxtNewTermNote.Text.Trim();

        if (string.IsNullOrWhiteSpace(src) || string.IsNullOrWhiteSpace(tgt))
        {
            TxtQuickAddHint.Foreground = BrushFromRgb(220, 38, 38);
            TxtQuickAddHint.Text = "Vui lòng nhập cả Từ gốc và Nghĩa dịch trước khi thêm.";
            return;
        }

        if (_glossary.AddOrUpdateEntry(src, tgt, note))
        {
            RefreshGlossaryInfo();
            TxtNewTermSource.Clear();
            TxtNewTermTarget.Clear();
            TxtNewTermNote.Clear();
            TxtQuickAddHint.Foreground = BrushFromRgb(22, 163, 74);
            TxtQuickAddHint.Text = $"Đã lưu \"{src} → {tgt}\" vào từ điển 2 chiều.";
        }
        else
        {
            TxtQuickAddHint.Foreground = BrushFromRgb(220, 38, 38);
            TxtQuickAddHint.Text = "Không ghi được file (nếu Excel đang giữ khóa, hãy đóng hoặc lưu bằng Excel).";
        }
    }

    private void BtnReloadGlossary_Click(object sender, RoutedEventArgs e)
    {
        _glossary.Reload();
        RefreshGlossaryInfo();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();

    private void BtnGetGeminiKey_Click(object sender, RoutedEventArgs e) =>
        OpenUrl("https://aistudio.google.com/app/apikey");

    private async void BtnTestGemini_Click(object sender, RoutedEventArgs e) =>
        await RunTestAsync(BtnTestGemini, TxtGeminiStatus, async () =>
        {
            var res = await ConnectionTester.TestGeminiAsync(PwdGemini.Password, TxtGeminiModel.Text);
            if (res.Success && !string.IsNullOrWhiteSpace(res.ResolvedModel))
                TxtGeminiModel.Text = res.ResolvedModel;
            return res;
        });

    private void BtnGetClaudeKey_Click(object sender, RoutedEventArgs e) =>
        OpenUrl("https://console.anthropic.com/settings/keys");

    private async void BtnTestClaude_Click(object sender, RoutedEventArgs e) =>
        await RunTestAsync(BtnTestClaude, TxtClaudeStatus, () =>
            ConnectionTester.TestClaudeAsync(PwdClaude.Password, CmbClaudeModel.Text));

    private async void BtnTestOpenAi_Click(object sender, RoutedEventArgs e) =>
        await RunTestAsync(BtnTestOpenAi, TxtOpenAiStatus, () =>
            ConnectionTester.TestOpenAiAsync(PwdOpenAi.Password, TxtOpenAiBaseUrl.Text));

    private static async Task RunTestAsync(
        System.Windows.Controls.Button btn,
        TextBlock statusLabel,
        Func<Task<ConnectionTestResult>> testAction)
    {
        btn.IsEnabled = false;
        statusLabel.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139));
        statusLabel.Text = "Đang kiểm tra...";
        try
        {
            var res = await testAction();
            statusLabel.Foreground = res.Success
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 163, 74))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38));
            statusLabel.Text = res.Message;
            statusLabel.ToolTip = res.Message;
        }
        finally
        {
            btn.IsEnabled = true;
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Không mở được trình duyệt: {ex.Message}", "QDeepTranslate");
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var s = _settings.Current;

        if (!HotkeySpec.TryParse(TxtDoubleTapHotkey.Text, out _))
        {
            System.Windows.MessageBox.Show("Phím bấm đúp không hợp lệ (ví dụ: Ctrl+C+C).", "QDeepTranslate");
            return;
        }
        if (!HotkeySpec.TryParse(TxtTranslateHotkey.Text, out _) ||
            !HotkeySpec.TryParse(TxtReplaceHotkey.Text, out _) ||
            !HotkeySpec.TryParse(TxtOcrHotkey.Text, out _) ||
            !HotkeySpec.TryParse(TxtRewriteHotkey.Text, out _))
        {
            System.Windows.MessageBox.Show("Một trong các phím tắt không hợp lệ (ví dụ: Ctrl+Q, Alt+Q, Alt+W).", "QDeepTranslate");
            return;
        }

        if (!int.TryParse(TxtDoubleTapThreshold.Text.Trim(), out int thr) || thr < 150 || thr > 1200)
        {
            System.Windows.MessageBox.Show("Độ trễ bấm đúp phải là số nguyên từ 150 đến 1200 ms.", "QDeepTranslate");
            return;
        }
        if (!int.TryParse(TxtAutoHideMs.Text.Trim(), out int hideMs) || hideMs < 800 || hideMs > 10000)
        {
            System.Windows.MessageBox.Show("Thời gian tự ẩn icon nổi phải từ 800 đến 10000 ms.", "QDeepTranslate");
            return;
        }
        if (!double.TryParse(TxtFontSize.Text.Trim(), out double fs) || fs < 11 || fs > 26)
        {
            System.Windows.MessageBox.Show("Cỡ chữ kết quả dịch phải từ 11 đến 26.", "QDeepTranslate");
            return;
        }

        s.EnableDoubleCtrlC = ChkEnableDoubleTap.IsChecked == true;
        s.DoubleTapHotkey = TxtDoubleTapHotkey.Text.Trim();
        s.DoubleCtrlCThresholdMs = thr;

        s.TranslateHotkey = TxtTranslateHotkey.Text.Trim();
        s.ReplaceHotkey = TxtReplaceHotkey.Text.Trim();
        s.OcrHotkey = TxtOcrHotkey.Text.Trim();
        s.RewriteHotkey = TxtRewriteHotkey.Text.Trim();

        s.EnableMouseSelectionIcon = ChkMouseSelectionIcon.IsChecked == true;
        s.MouseIconAutoHideMs = hideMs;

        if (CmbActiveEngine.SelectedItem is ComboBoxItem engItem)
            s.ActiveEngine = engItem.Tag?.ToString() ?? "Google";
        if (CmbAiProvider.SelectedItem is ComboBoxItem aiItem)
            s.AiProvider = aiItem.Tag?.ToString() ?? "Gemini";

        s.EnginePriority = new[] { CmbPriority1, CmbPriority2, CmbPriority3, CmbPriority4, CmbPriority5 }
            .Select(c => (c.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? string.Empty)
            .ToList();
        if (CmbBilingualLayer1.SelectedItem is ComboBoxItem bi1)
            s.BilingualMode = BilingualFormatter.Normalize(bi1.Tag?.ToString());
        if (CmbBilingualLayer2.SelectedItem is ComboBoxItem bi2)
            s.BilingualModeLayer2 = BilingualFormatter.Normalize(bi2.Tag?.ToString());
        s.SecondLayerAutoSwap = ChkLayer2AutoSwap.IsChecked == true;

        _settings.SetApiKeys(s, null, PwdGemini.Password, PwdOpenAi.Password, PwdClaude.Password);
        s.ClaudeModel = string.IsNullOrWhiteSpace(CmbClaudeModel.Text) ? "claude-haiku-5-5" : CmbClaudeModel.Text.Trim();
        s.GeminiModel = string.IsNullOrWhiteSpace(TxtGeminiModel.Text) ? "auto" : TxtGeminiModel.Text.Trim();
        s.OpenAIBaseUrl = string.IsNullOrWhiteSpace(TxtOpenAiBaseUrl.Text) ? "https://api.openai.com/v1" : TxtOpenAiBaseUrl.Text.Trim();
        s.OpenAIModel = string.IsNullOrWhiteSpace(TxtOpenAiModel.Text) ? "gpt-4o-mini" : TxtOpenAiModel.Text.Trim();

        if (CmbOcrMode.SelectedItem is ComboBoxItem ocrItem)
        {
            string tag = ocrItem.Tag?.ToString() ?? "WinAuto";
            if (tag == "AiVision")
            {
                s.DefaultOcrMode = "AiVision";
            }
            else
            {
                s.DefaultOcrMode = "Windows";
                s.WindowsOcrLanguage = tag switch
                {
                    "WinEn" => "en-US",
                    "WinJa" => "ja",
                    _ => "auto"
                };
            }
        }

        if (CmbTheme.SelectedItem is ComboBoxItem themeItem)
            s.Theme = themeItem.Tag?.ToString() ?? "Light";
        if (CmbPrimaryLang.SelectedItem is ComboBoxItem primItem)
            s.PrimaryTargetLanguage = primItem.Tag?.ToString() ?? "vi";
        if (CmbSecondaryLang.SelectedItem is ComboBoxItem secItem)
            s.SecondaryTargetLanguage = secItem.Tag?.ToString() ?? "en";
        if (CmbCloseAction.SelectedItem is ComboBoxItem closeItem)
            s.CloseButtonAction = closeItem.Tag?.ToString() ?? "HideToTray";
        s.EnableSecondTranslationLayer = ChkEnableSecondLayer.IsChecked == true;
        if (CmbSecondLayerLang.SelectedItem is ComboBoxItem layer2Item)
            s.SecondLayerTargetLanguage = layer2Item.Tag?.ToString() ?? "ja";
        s.PopupFontSize = Math.Round(fs, 1);
        s.ShowSourcePreview = ChkShowSourcePreview.IsChecked == true;
        s.EnableWheelZoomOnPopup = ChkEnableWheelZoom.IsChecked == true;
        s.AutoCheckUpdates = ChkAutoCheckUpdates.IsChecked == true;

        s.ExcludedProcesses = TxtExcludedProcesses.Text
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        _settings.Save(s);
        SetStartupEnabled(ChkRunAtStartup.IsChecked == true);
        Close();
    }

    private async void BtnCheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        BtnCheckUpdate.IsEnabled = false;
        BtnInstallUpdate.Visibility = Visibility.Collapsed;
        BtnOpenReleasePage.Visibility = Visibility.Collapsed;
        TxtUpdateStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139));
        TxtUpdateStatus.Text = "Đang kiểm tra phiên bản mới trên GitHub...";

        try
        {
            var res = await UpdateService.CheckForUpdatesAsync(_settings.Current.UpdateGitHubRepo);
            _lastUpdateResult = res;

            if (!res.Success)
            {
                TxtUpdateStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(217, 119, 6));
                TxtUpdateStatus.Text = res.Message;
                return;
            }

            if (res.HasUpdate)
            {
                TxtUpdateStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 163, 74));
                string sizeInfo = res.AssetSizeBytes > 0 ? $" ({res.AssetSizeBytes / (1024.0 * 1024.0):0.1} MB)" : "";
                TxtUpdateStatus.Text = res.Message + sizeInfo;
                BtnInstallUpdate.Visibility = !string.IsNullOrWhiteSpace(res.DownloadUrl) ? Visibility.Visible : Visibility.Collapsed;
                BtnOpenReleasePage.Visibility = !string.IsNullOrWhiteSpace(res.ReleasePageUrl) ? Visibility.Visible : Visibility.Collapsed;
                TxtReleaseNotes.Text = string.IsNullOrWhiteSpace(res.ReleaseNotes)
                    ? $"Phiên bản v{res.LatestVersion} đã sẵn sàng."
                    : res.ReleaseNotes;
            }
            else
            {
                TxtUpdateStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 163, 74));
                TxtUpdateStatus.Text = res.Message;
                BtnOpenReleasePage.Visibility = !string.IsNullOrWhiteSpace(res.ReleasePageUrl) ? Visibility.Visible : Visibility.Collapsed;
                if (!string.IsNullOrWhiteSpace(res.ReleaseNotes))
                    TxtReleaseNotes.Text = res.ReleaseNotes;
            }
        }
        finally
        {
            BtnCheckUpdate.IsEnabled = true;
        }
    }

    private async void BtnInstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        var dlUrl = _lastUpdateResult?.DownloadUrl;
        if (string.IsNullOrWhiteSpace(dlUrl)) return;

        BtnCheckUpdate.IsEnabled = false;
        BtnInstallUpdate.IsEnabled = false;
        PbUpdateProgress.Visibility = Visibility.Visible;
        PbUpdateProgress.Value = 0;
        TxtUpdateStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(37, 99, 235));
        TxtUpdateStatus.Text = "Đang tải bản cập nhật mới...";

        var progress = new Progress<int>(pct =>
        {
            PbUpdateProgress.Value = pct;
            TxtUpdateStatus.Text = $"Đang tải bản cập nhật... {pct}%";
        });

        var (ok, msg) = await UpdateService.DownloadAndInstallUpdateAsync(
            dlUrl,
            progress,
            shutdownApp: () => ExitForUpdateRequested?.Invoke(this, EventArgs.Empty));

        if (!ok)
        {
            PbUpdateProgress.Visibility = Visibility.Collapsed;
            BtnCheckUpdate.IsEnabled = true;
            BtnInstallUpdate.IsEnabled = true;
            TxtUpdateStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38));
            TxtUpdateStatus.Text = msg;
        }
    }

    private void BtnOpenReleasePage_Click(object sender, RoutedEventArgs e)
    {
        var url = _lastUpdateResult?.ReleasePageUrl;
        if (!string.IsNullOrWhiteSpace(url))
            OpenUrl(url);
    }

    private static bool IsStartupEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRunKey, false);
            return key?.GetValue(StartupValueName) != null;
        }
        catch { return false; }
    }

    private static void SetStartupEnabled(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRunKey, true);
            if (key == null) return;
            if (enable)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath))
                    key.SetValue(StartupValueName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(StartupValueName, throwOnMissingValue: false);
            }
        }
        catch { }
    }
}
