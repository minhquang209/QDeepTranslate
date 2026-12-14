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

    public event EventHandler? ExitForUpdateRequested;

    public SettingsWindow(SettingsService settings, GlossaryService glossary, WindowsOcrService ocrService)
    {
        InitializeComponent();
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

        PwdGemini.Password = _settings.GetGeminiApiKey();
        TxtGeminiModel.Text = s.GeminiModel;
        PwdOpenAi.Password = _settings.GetOpenAIApiKey();
        TxtOpenAiBaseUrl.Text = s.OpenAIBaseUrl;
        TxtOpenAiModel.Text = s.OpenAIModel;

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

        SelectComboByTag(CmbTheme, s.Theme);
        SelectComboByTag(CmbCloseAction, s.CloseButtonAction);
        TxtFontSize.Text = s.PopupFontSize.ToString("0.#");
        ChkShowSourcePreview.IsChecked = s.ShowSourcePreview;
        ChkRunAtStartup.IsChecked = IsStartupEnabled();
        TxtExcludedProcesses.Text = string.Join(", ", s.ExcludedProcesses);

        TxtAboutTitle.Text = AppInfo.AppName;
        TxtAboutVersion.Text = $"v{AppInfo.CurrentVersion}";
        TxtAboutAuthor.Text = $"Tác giả: {AppInfo.Author}";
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

        s.EnableDoubleCtrlC = ChkEnableDoubleTap.IsChecked == true;
        s.DoubleTapHotkey = TxtDoubleTapHotkey.Text.Trim();
        if (int.TryParse(TxtDoubleTapThreshold.Text, out int thr))
            s.DoubleCtrlCThresholdMs = Math.Clamp(thr, 150, 1200);

        s.TranslateHotkey = TxtTranslateHotkey.Text.Trim();
        s.ReplaceHotkey = TxtReplaceHotkey.Text.Trim();
        s.OcrHotkey = TxtOcrHotkey.Text.Trim();
        s.RewriteHotkey = TxtRewriteHotkey.Text.Trim();

        s.EnableMouseSelectionIcon = ChkMouseSelectionIcon.IsChecked == true;
        if (int.TryParse(TxtAutoHideMs.Text, out int hideMs))
            s.MouseIconAutoHideMs = Math.Clamp(hideMs, 800, 10000);

        if (CmbActiveEngine.SelectedItem is ComboBoxItem engItem)
            s.ActiveEngine = engItem.Tag?.ToString() ?? "Google";
        if (CmbAiProvider.SelectedItem is ComboBoxItem aiItem)
            s.AiProvider = aiItem.Tag?.ToString() ?? "Gemini";

        _settings.SetApiKeys(s, null, PwdGemini.Password, PwdOpenAi.Password);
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
        if (CmbCloseAction.SelectedItem is ComboBoxItem closeItem)
            s.CloseButtonAction = closeItem.Tag?.ToString() ?? "HideToTray";
        if (double.TryParse(TxtFontSize.Text, out double fs))
            s.PopupFontSize = Math.Clamp(fs, 11, 22);
        s.ShowSourcePreview = ChkShowSourcePreview.IsChecked == true;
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
