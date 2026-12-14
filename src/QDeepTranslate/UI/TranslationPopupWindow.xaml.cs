using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using QDeepTranslate.Models;
using QDeepTranslate.Native;
using QDeepTranslate.Services;

namespace QDeepTranslate.UI;

public partial class TranslationPopupWindow : Window
{
    private readonly TranslationOrchestrator _orchestrator;
    private readonly SettingsService _settings;
    private readonly ClipboardCaptureService _clipboard;

    private string _currentSourceText = string.Empty;
    private string _currentEngine = "Google";
    private string _currentTargetLang = "vi";
    private bool _isWriteMode;
    private string _currentWriteStyle = RewriteStyle.Standard;
    private string _currentWriteTargetLang = "auto";
    private string _lastCleanResultText = string.Empty;
    private bool _lastResultSuccess;
    private bool _isPinned;
    private bool _suppressComboEvent;
    private bool _manuallyResizedHeight;
    private bool _manuallyResizedWidth;
    private bool _manuallyResizedSplitter;
    private bool _userDraggedWindow;
    private bool _manualTargetLangOverride;
    private bool _showCleanWriteText;
    private PhysicalPoint _anchorPoint;
    private CancellationTokenSource? _activeCts;

    public event EventHandler? OpenApiSettingsRequested;
    public event EventHandler? ExitAppRequested;
    public event EventHandler? PopupHidden;

    public TranslationPopupWindow(
        TranslationOrchestrator orchestrator,
        SettingsService settings,
        ClipboardCaptureService clipboard)
    {
        InitializeComponent();
        _orchestrator = orchestrator;
        _settings = settings;
        _clipboard = clipboard;
    }

    public async Task ShowAndTranslateAsync(
        string sourceText,
        PhysicalPoint anchorPoint,
        string? explicitEngine = null,
        bool focusInput = false)
    {
        _isWriteMode = false;
        _userDraggedWindow = false;
        _manualTargetLangOverride = false;
        _anchorPoint = anchorPoint;
        _currentSourceText = sourceText ?? string.Empty;
        _currentEngine = string.IsNullOrWhiteSpace(explicitEngine)
            ? _settings.Current.ActiveEngine
            : explicitEngine;
        if (string.Equals(_currentEngine, "DeepL", StringComparison.OrdinalIgnoreCase))
            _currentEngine = "Google";

        ResetPopupDimensionsForNewContent();

        _currentTargetLang = string.IsNullOrWhiteSpace(_currentSourceText)
            ? _settings.Current.PrimaryTargetLanguage
            : LanguageDetector.ResolveTargetLanguage(
                _currentSourceText,
                _settings.Current.PrimaryTargetLanguage,
                _settings.Current.SecondaryTargetLanguage);

        ApplyThemeAndFonts();
        SetTargetLangCombo(_currentTargetLang);
        UpdateModeUi();

        TxtSourcePreview.Text = _currentSourceText;
        SetSourcePanelVisibility(_settings.Current.ShowSourcePreview || focusInput);

        GlossaryStripBorder.Visibility = Visibility.Collapsed;

        ShowAtAnchor();

        if (focusInput && string.IsNullOrWhiteSpace(_currentSourceText))
        {
            _lastCleanResultText = string.Empty;
            _lastResultSuccess = false;
            TxtResult.Text = "Nhập văn bản vào ô trên rồi nhấn Enter để dịch...";
            RenderResultBody();
            TxtSourcePreview.Focus();
            return;
        }

        await ExecuteTranslationAsync();

        if (focusInput)
        {
            TxtSourcePreview.Focus();
            TxtSourcePreview.SelectAll();
        }
    }

    public async Task ShowAndRewriteAsync(
        string sourceText,
        PhysicalPoint anchorPoint,
        bool focusInput = false)
    {
        _isWriteMode = true;
        _userDraggedWindow = false;
        _showCleanWriteText = false;
        _currentEngine = "Write";
        _currentWriteTargetLang = "auto";
        _currentWriteStyle = string.IsNullOrWhiteSpace(_settings.Current.DefaultRewriteStyle)
            ? RewriteStyle.Standard
            : _settings.Current.DefaultRewriteStyle;
        _anchorPoint = anchorPoint;
        _currentSourceText = sourceText ?? string.Empty;

        ResetPopupDimensionsForNewContent();

        ApplyThemeAndFonts();
        SetWriteLangCombo(_currentWriteTargetLang);
        UpdateModeUi();

        TxtSourcePreview.Text = _currentSourceText;
        SetSourcePanelVisibility(_settings.Current.ShowSourcePreview || focusInput);
        GlossaryStripBorder.Visibility = Visibility.Collapsed;

        ShowAtAnchor();

        if (focusInput && string.IsNullOrWhiteSpace(_currentSourceText))
        {
            _lastCleanResultText = string.Empty;
            _lastResultSuccess = false;
            TxtResult.Text = "Nhập hoặc dán câu nháp vào ô trên rồi nhấn Enter để viết lại chuẩn xác...";
            RenderResultBody();
            TxtSourcePreview.Focus();
            return;
        }

        await ExecuteRewriteAsync();

        if (focusInput)
        {
            TxtSourcePreview.Focus();
            TxtSourcePreview.SelectAll();
        }
    }

    public void ShowPrecomputedResult(
        string sourceText,
        TranslationResult result,
        PhysicalPoint anchorPoint)
    {
        _isWriteMode = false;
        _userDraggedWindow = false;
        _anchorPoint = anchorPoint;
        _currentSourceText = sourceText;
        _currentEngine = string.IsNullOrWhiteSpace(result.EngineUsed) ? "AI" : result.EngineUsed;
        _currentTargetLang = result.TargetLanguage;

        ResetPopupDimensionsForNewContent();

        ApplyThemeAndFonts();
        SetTargetLangCombo(_currentTargetLang);
        UpdateModeUi();

        TxtSourcePreview.Text = sourceText;
        SetSourcePanelVisibility(_settings.Current.ShowSourcePreview);

        ApplyResult(result);
        ShowAtAnchor();
    }

    public void ShowLoadingState(
        string sourceLabel,
        string loadingMessage,
        PhysicalPoint anchorPoint,
        string engineTag = "AI")
    {
        _isWriteMode = false;
        _userDraggedWindow = false;
        _anchorPoint = anchorPoint;
        _currentSourceText = sourceLabel;
        _currentEngine = engineTag;
        _lastCleanResultText = string.Empty;
        _lastResultSuccess = false;

        ResetPopupDimensionsForNewContent();
        ApplyThemeAndFonts();
        SetTargetLangCombo(_currentTargetLang);
        UpdateModeUi();

        TxtSourcePreview.Text = sourceLabel;
        SetSourcePanelVisibility(_settings.Current.ShowSourcePreview);
        GlossaryStripBorder.Visibility = Visibility.Collapsed;
        BtnOpenApiSettings.Visibility = Visibility.Collapsed;

        TxtLoading.Text = loadingMessage;
        TxtLoading.Visibility = Visibility.Visible;
        TxtResult.Visibility = Visibility.Collapsed;
        DiffScrollViewer.Visibility = Visibility.Collapsed;

        ShowAtAnchor();
    }

    public void LoadQcDemoState(
        bool isWriteMode,
        bool showDiff,
        string sourceText,
        TranslationResult result,
        string writeStyle = RewriteStyle.FormalEmail,
        double? overrideWidth = null)
    {
        _isWriteMode = isWriteMode;
        _currentSourceText = sourceText;
        _currentWriteStyle = writeStyle;
        _currentEngine = isWriteMode ? "Write" : (string.IsNullOrWhiteSpace(result.EngineUsed) ? "Google" : result.EngineUsed);
        _currentTargetLang = string.IsNullOrWhiteSpace(result.TargetLanguage) ? "vi" : result.TargetLanguage;

        ResetPopupDimensionsForNewContent();
        if (overrideWidth.HasValue)
        {
            _manuallyResizedWidth = true;
            Width = overrideWidth.Value;
        }

        ApplyThemeAndFonts();
        SetTargetLangCombo(_currentTargetLang);
        UpdateModeUi();

        TxtSourcePreview.Text = sourceText;
        SetSourcePanelVisibility(true);
        ApplyResult(result);
    }

    private void SetSourcePanelVisibility(bool visible)
    {
        var vis = visible ? Visibility.Visible : Visibility.Collapsed;
        SourcePreviewBorder.Visibility = vis;
        SourceResultSplitter.Visibility = vis;
        SourceRow.MinHeight = visible ? 32 : 0;
        if (!visible)
        {
            SourceRow.Height = GridLength.Auto;
            SourceRow.MaxHeight = double.PositiveInfinity;
        }
    }

    private void ResetPopupDimensionsForNewContent()
    {
        _manuallyResizedHeight = false;
        _manuallyResizedWidth = false;
        _manuallyResizedSplitter = false;
        SizeToContent = SizeToContent.Height;
        Height = double.NaN;
        SourceRow.Height = GridLength.Auto;
        Width = Math.Clamp(_settings.Current.PopupWidth, 350, 900);
        ApplyAutoBoundsForCurrentContent(sourceLength: _currentSourceText.Length, resultLength: 0);
        ApplyResponsiveTypography();
    }

    private void ApplyAutoBoundsForCurrentContent(int sourceLength, int resultLength)
    {
        var mon = MonitorDpiHelper.GetMonitorAtPhysicalPoint(_anchorPoint.X, _anchorPoint.Y);
        double workW = mon.WorkArea.Width / mon.DpiScale;
        double workH = mon.WorkArea.Height / mon.DpiScale;

        MaxWidth = Math.Max(480, workW * 0.88);
        if (!_manuallyResizedHeight)
            MaxHeight = Math.Max(320, workH * 0.78);

        if (!_manuallyResizedSplitter && SourcePreviewBorder.Visibility == Visibility.Visible)
        {
            SourceRow.Height = GridLength.Auto;
            SourceRow.MaxHeight = Math.Max(140, workH * 0.36);
        }

        if (!_manuallyResizedWidth)
        {
            double autoW = ResponsiveTypography.ComputeAutoPopupWidth(
                _settings.Current.PopupWidth,
                sourceLength,
                resultLength,
                workW);
            Width = Math.Clamp(autoW, MinWidth, MaxWidth);
        }

        ApplyResponsiveTypography();
    }

    private void ShowAtAnchor()
    {
        ApplyAutoBoundsForCurrentContent(_currentSourceText.Length, _lastCleanResultText.Length);

        if (!IsVisible)
        {
            Left = -32000;
            Top = -32000;
            Show();
        }

        UpdateLayout();
        MonitorDpiHelper.PositionWindowAtPhysicalPoint(
            this,
            _anchorPoint.X,
            _anchorPoint.Y,
            estimatedWidthDip: Width,
            estimatedHeightDip: ActualHeight > 20 ? ActualHeight : 220,
            offsetX: 12,
            offsetY: 16,
            noActivate: false);

        Activate();
    }

    private async Task ExecuteTranslationAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentSourceText))
            return;

        _activeCts?.Cancel();
        _activeCts?.Dispose();
        _activeCts = new CancellationTokenSource();
        var ct = _activeCts.Token;

        TxtLoading.Text = "Đang dịch...";
        TxtLoading.Visibility = Visibility.Visible;
        TxtResult.Visibility = Visibility.Collapsed;
        DiffScrollViewer.Visibility = Visibility.Collapsed;
        BtnOpenApiSettings.Visibility = Visibility.Collapsed;
        GlossaryStripBorder.Visibility = Visibility.Collapsed;

        try
        {
            var res = await _orchestrator.TranslateAsync(
                _currentSourceText,
                explicitEngine: _currentEngine,
                explicitTargetLang: _currentTargetLang,
                ct: ct);

            if (!ct.IsCancellationRequested)
            {
                ApplyResult(res);
                RepositionAfterContentUpdate();
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer translation call
        }
    }

    private async Task ExecuteRewriteAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentSourceText))
            return;

        _activeCts?.Cancel();
        _activeCts?.Dispose();
        _activeCts = new CancellationTokenSource();
        var ct = _activeCts.Token;

        TxtLoading.Text = "Đang viết lại câu...";
        TxtLoading.Visibility = Visibility.Visible;
        TxtResult.Visibility = Visibility.Collapsed;
        DiffScrollViewer.Visibility = Visibility.Collapsed;
        BtnOpenApiSettings.Visibility = Visibility.Collapsed;
        GlossaryStripBorder.Visibility = Visibility.Collapsed;

        try
        {
            var res = await _orchestrator.RewriteAsync(
                _currentSourceText,
                styleKey: _currentWriteStyle,
                targetLangOverride: _currentWriteTargetLang,
                ct: ct);

            if (!ct.IsCancellationRequested)
            {
                ApplyResult(res);
                RepositionAfterContentUpdate();
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer rewrite call
        }
    }

    private void RepositionAfterContentUpdate()
    {
        UpdateLayout();
        if (_userDraggedWindow) return;
        MonitorDpiHelper.PositionWindowAtPhysicalPoint(
            this,
            _anchorPoint.X,
            _anchorPoint.Y,
            estimatedWidthDip: Width,
            estimatedHeightDip: ActualHeight,
            offsetX: 12,
            offsetY: 16,
            noActivate: true);
    }

    private void ApplyResult(TranslationResult res)
    {
        TxtLoading.Visibility = Visibility.Collapsed;
        _lastResultSuccess = res.Success;

        if (res.Success)
        {
            _lastCleanResultText = res.TranslatedText;
            TxtResult.Text = res.TranslatedText;
            TxtSourceLangBadge.Text = string.IsNullOrWhiteSpace(res.DetectedSourceLanguage)
                ? "Auto"
                : res.DetectedSourceLanguage.ToUpperInvariant();
        }
        else
        {
            _lastCleanResultText = string.Empty;
            TxtResult.Text = $"⚠ {res.ErrorMessage ?? "Không thể xử lý văn bản."}";
        }

        BtnOpenApiSettings.Visibility = !res.Success &&
            (res.ErrorMessage?.Contains("Chưa nhập", StringComparison.OrdinalIgnoreCase) == true)
            ? Visibility.Visible
            : Visibility.Collapsed;

        RenderResultBody();
        ApplyAutoBoundsForCurrentContent(_currentSourceText.Length, _lastCleanResultText.Length);

        if (res.MatchedGlossary.Count > 0)
        {
            GlossaryItemsControl.ItemsSource = res.MatchedGlossary;
            GlossaryStripBorder.Visibility = Visibility.Visible;
        }
        else
        {
            GlossaryItemsControl.ItemsSource = null;
            GlossaryStripBorder.Visibility = Visibility.Collapsed;
        }
    }

    private void RenderResultBody()
    {
        if (_isWriteMode && _lastResultSuccess && !string.IsNullOrEmpty(_lastCleanResultText) && !_showCleanWriteText)
        {
            TxtResult.Visibility = Visibility.Collapsed;
            DiffScrollViewer.Visibility = Visibility.Visible;
            PopulateDiffInlines();
        }
        else
        {
            DiffScrollViewer.Visibility = Visibility.Collapsed;
            TxtResult.Visibility = Visibility.Visible;
        }
    }

    private void PopulateDiffInlines()
    {
        TxtDiffResult.Inlines.Clear();
        bool dark = string.Equals(_settings.Current.Theme, "Dark", StringComparison.OrdinalIgnoreCase);

        var removedBg = dark ? BrushFromRgb(127, 29, 29) : BrushFromRgb(254, 226, 226);
        var removedFg = dark ? BrushFromRgb(252, 165, 165) : BrushFromRgb(185, 28, 28);
        var addedBg = dark ? BrushFromRgb(20, 83, 45) : BrushFromRgb(220, 252, 231);
        var addedFg = dark ? BrushFromRgb(134, 239, 172) : BrushFromRgb(21, 128, 61);
        var normalFg = dark ? BrushFromRgb(241, 245, 249) : BrushFromRgb(15, 23, 42);

        var segments = TextDiffService.ComputeDiff(_currentSourceText, _lastCleanResultText);
        for (int i = 0; i < segments.Count; i++)
        {
            var seg = segments[i];
            if (i > 0 &&
                ((segments[i - 1].Kind == DiffKind.Removed && seg.Kind == DiffKind.Added) ||
                 (segments[i - 1].Kind == DiffKind.Added && seg.Kind == DiffKind.Removed)))
            {
                TxtDiffResult.Inlines.Add(new Run(" "));
            }

            var run = new Run(seg.Text);
            switch (seg.Kind)
            {
                case DiffKind.Removed:
                    run.Background = removedBg;
                    run.Foreground = removedFg;
                    run.TextDecorations = TextDecorations.Strikethrough;
                    break;
                case DiffKind.Added:
                    run.Background = addedBg;
                    run.Foreground = addedFg;
                    run.FontWeight = FontWeights.SemiBold;
                    break;
                default:
                    run.Foreground = normalFg;
                    break;
            }
            TxtDiffResult.Inlines.Add(run);
        }
    }

    private void ApplyResponsiveTypography()
    {
        bool scaleWithWidth = _manuallyResizedWidth || Width < ResponsiveTypography.DefaultPopupWidth;
        var m = ResponsiveTypography.Compute(_settings.Current.PopupFontSize, Width, scaleWithWidth);
        TxtResult.FontSize = m.ResultFontSize;
        TxtDiffResult.FontSize = m.ResultFontSize;
        TxtDiffResult.LineHeight = m.DiffLineHeight;
        TxtSourcePreview.FontSize = m.SourceFontSize;
    }

    private void ApplyThemeAndFonts()
    {
        bool dark = string.Equals(_settings.Current.Theme, "Dark", StringComparison.OrdinalIgnoreCase);
        ApplyResponsiveTypography();

        if (dark)
        {
            RootCard.Background = BrushFromRgb(30, 41, 59);
            RootCard.BorderBrush = BrushFromRgb(71, 85, 105);
            HeaderBorder.Background = BrushFromRgb(15, 23, 42);
            HeaderBorder.BorderBrush = BrushFromRgb(51, 65, 85);
            RewriteBarBorder.Background = BrushFromRgb(15, 23, 42);
            RewriteBarBorder.BorderBrush = BrushFromRgb(51, 65, 85);
            SourceResultSplitter.BorderBrush = BrushFromRgb(51, 65, 85);
            SourceResultSplitter.Foreground = BrushFromRgb(71, 85, 105);
            GlossaryStripBorder.Background = BrushFromRgb(15, 23, 42);
            GlossaryStripBorder.BorderBrush = BrushFromRgb(51, 65, 85);

            var fg = BrushFromRgb(241, 245, 249);
            TxtResult.Foreground = fg;
            TxtResult.CaretBrush = fg;
            TxtDiffResult.Foreground = fg;
            TxtLoading.Foreground = BrushFromRgb(148, 163, 184);
            TxtGlossaryHeader.Foreground = BrushFromRgb(148, 163, 184);
            TxtSourcePreview.Foreground = BrushFromRgb(203, 213, 225);
            TxtSourcePreview.CaretBrush = fg;
            TxtSourceLangBadge.Foreground = fg;
            Resources["GlossaryChipBg"] = BrushFromRgb(51, 65, 85);
            Resources["GlossaryChipFg"] = fg;
            CmbTargetLang.Background = BrushFromRgb(30, 41, 59);
            CmbTargetLang.BorderBrush = BrushFromRgb(71, 85, 105);
            CmbTargetLang.Foreground = fg;
            CmbWriteLang.Background = BrushFromRgb(30, 41, 59);
            CmbWriteLang.BorderBrush = BrushFromRgb(71, 85, 105);
            CmbWriteLang.Foreground = fg;
            BtnPin.Foreground = fg;
            BtnCopy.Foreground = fg;
            BtnReplace.Foreground = fg;
            BtnMinimize.Foreground = fg;
            BtnClose.Foreground = fg;
            BtnSwapLang.Foreground = fg;
        }
        else
        {
            RootCard.Background = System.Windows.Media.Brushes.White;
            RootCard.BorderBrush = BrushFromRgb(203, 213, 225);
            HeaderBorder.Background = BrushFromRgb(248, 250, 252);
            HeaderBorder.BorderBrush = BrushFromRgb(226, 232, 240);
            RewriteBarBorder.Background = BrushFromRgb(241, 245, 249);
            RewriteBarBorder.BorderBrush = BrushFromRgb(226, 232, 240);
            SourceResultSplitter.BorderBrush = BrushFromRgb(226, 232, 240);
            SourceResultSplitter.Foreground = BrushFromRgb(203, 213, 225);
            GlossaryStripBorder.Background = BrushFromRgb(241, 245, 249);
            GlossaryStripBorder.BorderBrush = BrushFromRgb(226, 232, 240);

            var fg = BrushFromRgb(15, 23, 42);
            TxtResult.Foreground = fg;
            TxtResult.CaretBrush = fg;
            TxtDiffResult.Foreground = fg;
            TxtLoading.Foreground = BrushFromRgb(100, 116, 139);
            TxtGlossaryHeader.Foreground = BrushFromRgb(71, 85, 105);
            TxtSourcePreview.Foreground = BrushFromRgb(71, 85, 105);
            TxtSourcePreview.CaretBrush = fg;
            TxtSourceLangBadge.Foreground = fg;
            Resources["GlossaryChipBg"] = BrushFromRgb(226, 232, 240);
            Resources["GlossaryChipFg"] = BrushFromRgb(30, 41, 59);
            CmbTargetLang.Background = BrushFromRgb(241, 245, 249);
            CmbTargetLang.BorderBrush = BrushFromRgb(203, 213, 225);
            CmbTargetLang.Foreground = fg;
            CmbWriteLang.Background = System.Windows.Media.Brushes.White;
            CmbWriteLang.BorderBrush = BrushFromRgb(203, 213, 225);
            CmbWriteLang.Foreground = fg;
            BtnPin.Foreground = fg;
            BtnCopy.Foreground = fg;
            BtnReplace.Foreground = fg;
            BtnMinimize.Foreground = fg;
            BtnClose.Foreground = fg;
            BtnSwapLang.Foreground = fg;
        }

        bool exitOnClose = string.Equals(_settings.Current.CloseButtonAction, "ExitApp", StringComparison.OrdinalIgnoreCase);
        BtnClose.ToolTip = exitOnClose ? "Thoát hẳn ứng dụng" : "Ẩn về khay hệ thống (Esc)";
    }

    private void UpdateModeUi()
    {
        bool dark = string.Equals(_settings.Current.Theme, "Dark", StringComparison.OrdinalIgnoreCase);
        var activeBg = BrushFromRgb(37, 99, 235);
        var writeActiveBg = BrushFromRgb(5, 150, 105);
        var activeFg = System.Windows.Media.Brushes.White;
        var idleBg = System.Windows.Media.Brushes.Transparent;
        var idleFg = dark ? BrushFromRgb(203, 213, 225) : BrushFromRgb(71, 85, 105);

        var buttons = new[] { BtnGoogle, BtnBing, BtnAI, BtnWrite };
        foreach (var btn in buttons)
        {
            var tag = btn.Tag?.ToString() ?? "";
            bool isActive = _isWriteMode
                ? tag == "Write"
                : !_isWriteMode && _currentEngine.StartsWith(tag, StringComparison.OrdinalIgnoreCase);

            btn.Background = isActive ? (tag == "Write" ? writeActiveBg : activeBg) : idleBg;
            btn.Foreground = isActive ? activeFg : idleFg;
        }

        RewriteBarBorder.Visibility = _isWriteMode ? Visibility.Visible : Visibility.Collapsed;
        LanguageControlsPanel.Visibility = _isWriteMode ? Visibility.Collapsed : Visibility.Visible;

        if (_isWriteMode)
        {
            var styleButtons = new[] { BtnStyleStandard, BtnStyleFormal, BtnStyleTechnical, BtnStyleCasual };
            foreach (var btn in styleButtons)
            {
                bool active = string.Equals(btn.Tag?.ToString(), _currentWriteStyle, StringComparison.OrdinalIgnoreCase);
                btn.Background = active ? writeActiveBg : idleBg;
                btn.Foreground = active ? activeFg : idleFg;
            }

            BtnToggleCleanView.Content = _showCleanWriteText ? "So sánh" : "Bản sạch";
            BtnToggleCleanView.Background = _showCleanWriteText
                ? (dark ? BrushFromRgb(51, 65, 85) : BrushFromRgb(226, 232, 240))
                : idleBg;
            BtnToggleCleanView.Foreground = _showCleanWriteText
                ? (dark ? BrushFromRgb(241, 245, 249) : BrushFromRgb(15, 23, 42))
                : idleFg;
        }
    }

    private void SetTargetLangCombo(string langCode)
    {
        _suppressComboEvent = true;
        foreach (ComboBoxItem item in CmbTargetLang.Items)
        {
            if (string.Equals(item.Tag?.ToString(), langCode, StringComparison.OrdinalIgnoreCase))
            {
                CmbTargetLang.SelectedItem = item;
                break;
            }
        }
        _suppressComboEvent = false;
    }

    private void SetWriteLangCombo(string langCode)
    {
        _suppressComboEvent = true;
        foreach (ComboBoxItem item in CmbWriteLang.Items)
        {
            if (string.Equals(item.Tag?.ToString(), langCode, StringComparison.OrdinalIgnoreCase))
            {
                CmbWriteLang.SelectedItem = item;
                break;
            }
        }
        _suppressComboEvent = false;
    }

    private static SolidColorBrush BrushFromRgb(byte r, byte g, byte b) =>
        new(System.Windows.Media.Color.FromRgb(r, g, b));

    private void BtnToggleCleanView_Click(object sender, RoutedEventArgs e)
    {
        _showCleanWriteText = !_showCleanWriteText;
        UpdateModeUi();
        RenderResultBody();
    }

    private async void EngineBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string engine)
            await SwitchEngineAsync(engine);
    }

    private async Task SwitchEngineAsync(string engine)
    {
        if (engine == "Write")
        {
            _isWriteMode = true;
            _showCleanWriteText = false;
            _currentEngine = "Write";
            _currentWriteTargetLang = "auto";
            SetWriteLangCombo(_currentWriteTargetLang);
            UpdateModeUi();
            await ExecuteRewriteAsync();
        }
        else
        {
            _isWriteMode = false;
            _currentEngine = engine;
            UpdateModeUi();
            RenderResultBody();
            await ExecuteTranslationAsync();
        }
    }

    private async void WriteStyleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string styleKey)
        {
            _currentWriteStyle = styleKey;
            UpdateModeUi();
            await ExecuteRewriteAsync();
        }
    }

    private async void CmbWriteLang_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressComboEvent) return;
        if (CmbWriteLang.SelectedItem is ComboBoxItem item && item.Tag is string lang)
        {
            _currentWriteTargetLang = lang;
            if (_isWriteMode && !string.IsNullOrWhiteSpace(_currentSourceText))
                await ExecuteRewriteAsync();
        }
    }

    private async void CmbTargetLang_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressComboEvent) return;
        if (CmbTargetLang.SelectedItem is ComboBoxItem item && item.Tag is string lang)
        {
            _manualTargetLangOverride = true;
            _currentTargetLang = lang;
            await ExecuteTranslationAsync();
        }
    }

    private async void BtnSwapLang_Click(object sender, RoutedEventArgs e)
    {
        _manualTargetLangOverride = true;
        _currentTargetLang = string.Equals(_currentTargetLang, _settings.Current.PrimaryTargetLanguage, StringComparison.OrdinalIgnoreCase)
            ? _settings.Current.SecondaryTargetLanguage
            : _settings.Current.PrimaryTargetLanguage;
        SetTargetLangCombo(_currentTargetLang);
        await ExecuteTranslationAsync();
    }

    private void BtnPin_Click(object sender, RoutedEventArgs e)
    {
        _isPinned = !_isPinned;
        BtnPin.Opacity = _isPinned ? 1.0 : 0.45;
        BtnPin.Background = _isPinned ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 37, 99, 235)) : System.Windows.Media.Brushes.Transparent;
    }

    private async void BtnCopy_Click(object sender, RoutedEventArgs e)
    {
        string toCopy = _lastResultSuccess && !string.IsNullOrWhiteSpace(_lastCleanResultText)
            ? _lastCleanResultText
            : TxtResult.Text;

        if (!string.IsNullOrWhiteSpace(toCopy) && !toCopy.StartsWith("⚠"))
        {
            await _clipboard.SetClipboardTextAsync(toCopy);
            BtnCopy.Content = "✓";
            await Task.Delay(900);
            BtnCopy.Content = "⧉";
        }
    }

    private async void BtnReplace_Click(object sender, RoutedEventArgs e)
    {
        string text = _lastResultSuccess && !string.IsNullOrWhiteSpace(_lastCleanResultText)
            ? _lastCleanResultText
            : TxtResult.Text;
        if (string.IsNullOrWhiteSpace(text) || text.StartsWith("⚠")) return;

        Hide();
        await Task.Delay(80);
        await _clipboard.ReplaceSelectionAsync(text);
    }

    private void BtnMinimize_Click(object sender, RoutedEventArgs e) => HidePopup();

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        HidePopup();
        if (string.Equals(_settings.Current.CloseButtonAction, "ExitApp", StringComparison.OrdinalIgnoreCase))
            ExitAppRequested?.Invoke(this, EventArgs.Empty);
    }

    private void BtnOpenApiSettings_Click(object sender, RoutedEventArgs e)
    {
        HidePopup();
        OpenApiSettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void HeaderBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            _settings.Current.PopupWidth = ResponsiveTypography.DefaultPopupWidth;
            _settings.Current.PopupFontSize = ResponsiveTypography.DefaultBaseFontSize;
            _settings.Save(_settings.Current);
            ResetPopupDimensionsForNewContent();
            RepositionAfterContentUpdate();
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            _userDraggedWindow = true;
            DragMove();
        }
    }

    private void EnsureManualResizeMode()
    {
        var mon = MonitorDpiHelper.GetMonitorAtPhysicalPoint(_anchorPoint.X, _anchorPoint.Y);
        MaxWidth = Math.Max(480, (mon.WorkArea.Width / mon.DpiScale) * 0.90);
        MaxHeight = Math.Max(320, (mon.WorkArea.Height / mon.DpiScale) * 0.90);

        if (!_manuallyResizedHeight || SizeToContent != SizeToContent.Manual)
        {
            Height = Math.Max(MinHeight, ActualHeight);
            SizeToContent = SizeToContent.Manual;
            _manuallyResizedHeight = true;
        }
    }

    private void SourceResultSplitter_DragStarted(object sender, DragStartedEventArgs e)
    {
        EnsureManualResizeMode();
        _manuallyResizedSplitter = true;
        SourceRow.MaxHeight = double.PositiveInfinity;
        double curSourceH = Math.Max(SourceRow.MinHeight, SourcePreviewBorder.ActualHeight);
        SourceRow.Height = new GridLength(curSourceH, GridUnitType.Pixel);
    }

    private void SourceResultSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        // Keep user-adjusted split height for the current popup without altering saved PopupWidth
    }

    private void ResizeRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        _manuallyResizedWidth = true;
        double nextW = Math.Clamp(Width + e.HorizontalChange, MinWidth, MaxWidth);
        Width = nextW;
        ApplyResponsiveTypography();
    }

    private void ResizeBottom_DragDelta(object sender, DragDeltaEventArgs e)
    {
        EnsureManualResizeMode();
        double nextH = Math.Clamp(Height + e.VerticalChange, MinHeight, MaxHeight);
        Height = nextH;
    }

    private void ResizeCorner_DragDelta(object sender, DragDeltaEventArgs e)
    {
        EnsureManualResizeMode();
        _manuallyResizedWidth = true;
        Width = Math.Clamp(Width + e.HorizontalChange, MinWidth, MaxWidth);
        Height = Math.Clamp(Height + e.VerticalChange, MinHeight, MaxHeight);
        ApplyResponsiveTypography();
    }

    private void Resize_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (_manuallyResizedWidth)
        {
            _settings.Current.PopupWidth = Math.Round(Width);
            _settings.Save(_settings.Current);
        }
    }

    private void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        e.Handled = true;
        AdjustBaseFontSize(e.Delta > 0 ? 1.0 : -1.0);
    }

    private void AdjustBaseFontSize(double step)
    {
        _settings.Current.PopupFontSize = Math.Clamp(
            Math.Round(_settings.Current.PopupFontSize + step, 1),
            11.0,
            26.0);
        ApplyResponsiveTypography();
        _settings.Save(_settings.Current);
    }

    private async void TxtSourcePreview_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            {
                int caret = TxtSourcePreview.CaretIndex;
                TxtSourcePreview.Text = TxtSourcePreview.Text.Insert(caret, Environment.NewLine);
                TxtSourcePreview.CaretIndex = caret + Environment.NewLine.Length;
                return;
            }

            _currentSourceText = TxtSourcePreview.Text.Trim();
            if (_isWriteMode)
            {
                await ExecuteRewriteAsync();
            }
            else
            {
                if (!_manualTargetLangOverride)
                {
                    _currentTargetLang = LanguageDetector.ResolveTargetLanguage(
                        _currentSourceText,
                        _settings.Current.PrimaryTargetLanguage,
                        _settings.Current.SecondaryTargetLanguage);
                    SetTargetLangCombo(_currentTargetLang);
                }
                await ExecuteTranslationAsync();
            }
        }
    }

    private async void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HidePopup();
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0 && e.SystemKey == Key.P)
        {
            e.Handled = true;
            BtnPin_Click(this, new RoutedEventArgs());
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                BtnReplace_Click(this, new RoutedEventArgs());
                return;
            }

            if (shift && e.Key == Key.C)
            {
                e.Handled = true;
                BtnCopy_Click(this, new RoutedEventArgs());
                return;
            }

            if (e.Key == Key.D1) { e.Handled = true; await SwitchEngineAsync("Google"); return; }
            if (e.Key == Key.D2) { e.Handled = true; await SwitchEngineAsync("Bing"); return; }
            if (e.Key == Key.D3) { e.Handled = true; await SwitchEngineAsync("AI"); return; }
            if (e.Key == Key.D4) { e.Handled = true; await SwitchEngineAsync("Write"); return; }

            if (e.Key is Key.OemPlus or Key.Add)
            {
                e.Handled = true;
                AdjustBaseFontSize(1.0);
            }
            else if (e.Key is Key.OemMinus or Key.Subtract)
            {
                e.Handled = true;
                AdjustBaseFontSize(-1.0);
            }
            else if (e.Key is Key.D0 or Key.NumPad0)
            {
                e.Handled = true;
                _settings.Current.PopupFontSize = ResponsiveTypography.DefaultBaseFontSize;
                ApplyResponsiveTypography();
                _settings.Save(_settings.Current);
            }
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (!_isPinned && IsVisible)
            HidePopup();
    }

    public void HidePopup()
    {
        _activeCts?.Cancel();
        _isPinned = false;
        BtnPin.Opacity = 0.45;
        BtnPin.Background = System.Windows.Media.Brushes.Transparent;
        if (IsVisible) Hide();
        PopupHidden?.Invoke(this, EventArgs.Empty);
    }
}
