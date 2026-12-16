using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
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
    private string _currentLayer2TargetLang = "ja";
    private bool _isWriteMode;
    private string _currentWriteStyle = RewriteStyle.Standard;
    private string _currentWriteTargetLang = "auto";
    private string _lastCleanResultText = string.Empty;
    private bool _lastResultSuccess;
    private string _lastCleanLayer2Text = string.Empty;
    private bool _lastLayer2Success;
    private bool _isPinned;
    private bool _suppressComboEvent;
    private bool _manuallyResizedHeight;
    private bool _manuallyResizedWidth;
    private bool _manuallyResizedSplitter;
    private bool _userDraggedWindow;
    private bool _manualTargetLangOverride;
    private bool _manualLayer2LangOverride;
    private bool _showCleanWriteText;
    private TranslationResult? _lastLayer1Result;
    private TranslationResult? _lastLayer2Result;
    // "Dịch/EN" / "Dịch/VN": the English / Vietnamese version shown under each layer's translation
    private TranslationResult? _layer1Companion;
    private TranslationResult? _layer2Companion;
    private readonly int[] _companionVersion = new int[3]; // per layer (index 1, 2)
    private bool _isSpreadsheetSource; // source copied from Excel cells → translate & paste back cell by cell
    private ExcelSelectionRef? _excelSelection; // the Excel cells it came from (used when they include merged cells)
    private string? _sourceSheetHtml;           // HTML copied from a web spreadsheet (merged-cell layout)
    private bool _isTemporaryWheelZoomed;
    private double _sessionFontSize = ResponsiveTypography.DefaultBaseFontSize;
    private PhysicalPoint _anchorPoint;
    private CancellationTokenSource? _activeCts;
    private CancellationTokenSource? _activeLayer2Cts;
    private int _layer1RequestVersion;
    private int _layer2RequestVersion;

    private bool IsSecondLayerActive => !_isWriteMode && _settings.Current.EnableSecondTranslationLayer;

    public event EventHandler? OpenApiSettingsRequested;
    public event EventHandler? ExitAppRequested;
    public event EventHandler? PopupHidden;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        DwmWindowStyle.ApplyRoundedCorners(hwnd);
        if (RootCard.BorderBrush is SolidColorBrush border)
            DwmWindowStyle.SetBorderColor(hwnd, border.Color);
        if (DwmWindowStyle.IsWindows11)
            RootCard.BorderThickness = new Thickness(0); // DWM draws the (rounded) border itself
    }

    public TranslationPopupWindow(
        TranslationOrchestrator orchestrator,
        SettingsService settings,
        ClipboardCaptureService clipboard)
    {
        InitializeComponent();
        AttachCopyLayoutMenus();
        _orchestrator = orchestrator;
        _settings = settings;
        _clipboard = clipboard;
    }

    public async Task ShowAndTranslateAsync(
        string sourceText,
        PhysicalPoint anchorPoint,
        string? explicitEngine = null,
        bool focusInput = false,
        bool fromSpreadsheet = false,
        ExcelSelectionRef? excelSelection = null,
        string? sourceHtml = null)
    {
        _isSpreadsheetSource = fromSpreadsheet && !string.IsNullOrWhiteSpace(sourceText);
        _excelSelection = _isSpreadsheetSource ? excelSelection : null;
        _sourceSheetHtml = _isSpreadsheetSource ? sourceHtml : null;
        _isWriteMode = false;
        _userDraggedWindow = _isPinned; // pinned: keep the window exactly where it is
        _manualTargetLangOverride = false;
        _manualLayer2LangOverride = false;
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
        _currentTargetLang = ApplyBilingualTarget(_currentTargetLang);
        _currentLayer2TargetLang = ResolveLayer2Target(
            _currentSourceText,
            _currentTargetLang,
            _settings.Current.SecondLayerTargetLanguage);

        ApplyThemeAndFonts();
        SetBilingualCombo(_settings.Current.BilingualMode);
        SelectComboItemByTag(CmbBilingualLayer2, BilingualFormatter.Normalize(_settings.Current.BilingualModeLayer2));
        SetTargetLangCombo(_currentTargetLang);
        SetLayer2TargetLangCombo(_currentLayer2TargetLang);
        UpdateModeUi();

        TxtSourcePreview.Text = _currentSourceText;
        SetSourcePanelVisibility(_settings.Current.ShowSourcePreview || focusInput);

        GlossaryStripBorder.Visibility = Visibility.Collapsed;

        ShowAtAnchor();

        if (focusInput && string.IsNullOrWhiteSpace(_currentSourceText))
        {
            _lastCleanResultText = string.Empty;
            _lastResultSuccess = false;
            _lastCleanLayer2Text = string.Empty;
            _lastLayer2Success = false;
            TxtResult.Text = "Nhập văn bản vào ô trên rồi nhấn Enter để dịch...";
            TxtResultLayer2.Text = string.Empty;
            RenderResultBody();
            if (_isPinned) Activate(); // typing needs keyboard focus
            TxtSourcePreview.Focus();
            return;
        }

        await ExecuteTranslationAsync();

        if (focusInput)
        {
            if (_isPinned) Activate(); // typing needs keyboard focus
            TxtSourcePreview.Focus();
            TxtSourcePreview.SelectAll();
        }
    }

    public async Task ShowAndRewriteAsync(
        string sourceText,
        PhysicalPoint anchorPoint,
        bool focusInput = false)
    {
        _isSpreadsheetSource = false;
        _excelSelection = null;
        _sourceSheetHtml = null;
        _isWriteMode = true;
        _userDraggedWindow = _isPinned; // pinned: keep the window exactly where it is
        _showCleanWriteText = false;
        _activeLayer2Cts?.Cancel();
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
        SetSecondLayerVisibility(false);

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
            if (_isPinned) Activate(); // typing needs keyboard focus
            TxtSourcePreview.Focus();
            return;
        }

        await ExecuteRewriteAsync();

        if (focusInput)
        {
            if (_isPinned) Activate(); // typing needs keyboard focus
            TxtSourcePreview.Focus();
            TxtSourcePreview.SelectAll();
        }
    }

    public void ShowPrecomputedResult(
        string sourceText,
        TranslationResult result,
        PhysicalPoint anchorPoint)
    {
        _isSpreadsheetSource = false;
        _excelSelection = null;
        _sourceSheetHtml = null;
        _isWriteMode = false;
        _userDraggedWindow = _isPinned; // pinned: keep the window exactly where it is
        _manualTargetLangOverride = false;
        _manualLayer2LangOverride = false;
        _anchorPoint = anchorPoint;
        _currentSourceText = sourceText;
        _currentEngine = NormalizeEngineTag(result.EngineUsed);
        _currentTargetLang = string.IsNullOrWhiteSpace(result.TargetLanguage)
            ? _settings.Current.PrimaryTargetLanguage
            : result.TargetLanguage;

        bool canTriggerLayer2 = IsSecondLayerActive &&
                                result.Success &&
                                !string.IsNullOrWhiteSpace(sourceText) &&
                                sourceText != "[OCR]" &&
                                sourceText != "[AI Vision OCR]";

        if (canTriggerLayer2)
        {
            _currentLayer2TargetLang = ResolveLayer2Target(
                sourceText,
                _currentTargetLang,
                _settings.Current.SecondLayerTargetLanguage);
        }

        ResetPopupDimensionsForNewContent();

        ApplyThemeAndFonts();
        SetBilingualCombo(_settings.Current.BilingualMode);
        SelectComboItemByTag(CmbBilingualLayer2, BilingualFormatter.Normalize(_settings.Current.BilingualModeLayer2));
        SetTargetLangCombo(_currentTargetLang);
        if (canTriggerLayer2)
            SetLayer2TargetLangCombo(_currentLayer2TargetLang);
        UpdateModeUi();
        SetSecondLayerVisibility(canTriggerLayer2);

        TxtSourcePreview.Text = sourceText;
        SetSourcePanelVisibility(_settings.Current.ShowSourcePreview);

        ApplyResult(result);
        ShowAtAnchor();

        if (canTriggerLayer2)
            _ = ExecuteLayer2TranslationAsync();
    }

    public void ShowLoadingState(
        string sourceLabel,
        string loadingMessage,
        PhysicalPoint anchorPoint,
        string engineTag = "AI")
    {
        _isSpreadsheetSource = false;
        _excelSelection = null;
        _sourceSheetHtml = null;
        _isWriteMode = false;
        _userDraggedWindow = _isPinned; // pinned: keep the window exactly where it is
        _activeLayer2Cts?.Cancel();
        _anchorPoint = anchorPoint;
        _currentSourceText = sourceLabel;
        _currentEngine = engineTag;
        _lastCleanResultText = string.Empty;
        _lastResultSuccess = false;
        _lastCleanLayer2Text = string.Empty;
        _lastLayer2Success = false;

        ResetPopupDimensionsForNewContent();
        ApplyThemeAndFonts();
        SetTargetLangCombo(_currentTargetLang);
        UpdateModeUi();
        SetSecondLayerVisibility(false);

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
        double? overrideWidth = null,
        TranslationResult? secondLayerResult = null,
        bool forceSecondLayerVisible = false)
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

        if (!isWriteMode && forceSecondLayerVisible && secondLayerResult != null)
        {
            _currentLayer2TargetLang = string.IsNullOrWhiteSpace(secondLayerResult.TargetLanguage)
                ? "ja"
                : secondLayerResult.TargetLanguage;
            SetLayer2TargetLangCombo(_currentLayer2TargetLang);
            SetSecondLayerVisibility(true);
            ApplyLayer2Result(secondLayerResult);
        }
        else
        {
            SetSecondLayerVisibility(false);
        }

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

    private void SetSecondLayerVisibility(bool visible)
    {
        var vis = visible ? Visibility.Visible : Visibility.Collapsed;
        Layer1SubHeader.Visibility = vis;
        Layer2Splitter.Visibility = vis;
        Layer2Panel.Visibility = vis;

        if (visible)
        {
            Layer2ResultRow.MinHeight = 56;
            Layer2ResultRow.Height = new GridLength(1, GridUnitType.Star);
        }
        else
        {
            Layer2ResultRow.MinHeight = 0;
            Layer2ResultRow.Height = GridLength.Auto;
        }

        LanguageControlsPanel.Visibility = (!_isWriteMode && !visible)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ResetPopupDimensionsForNewContent()
    {
        bool keepPinnedWidth = _isPinned && IsVisible;
        double pinnedWidth = Width;
        _manuallyResizedHeight = false;
        _manuallyResizedWidth = false;
        _manuallyResizedSplitter = false;
        _isTemporaryWheelZoomed = false;
        _sessionFontSize = _settings.Current.PopupFontSize;
        SizeToContent = SizeToContent.Height;
        Height = double.NaN;
        SourceRow.Height = GridLength.Auto;
        ResultRow.Height = new GridLength(1, GridUnitType.Star);
        Width = Math.Clamp(_settings.Current.PopupWidth, 350, 900);
        if (keepPinnedWidth && !double.IsNaN(pinnedWidth))
        {
            // Pinned: keep the same width too, so the window looks exactly the same — only the text changes.
            Width = pinnedWidth;
            _manuallyResizedWidth = true;
        }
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
        bool keepPinnedPosition = _isPinned && IsVisible;
        int combinedResultLen = _lastCleanResultText.Length + (IsSecondLayerActive ? _lastCleanLayer2Text.Length : 0);
        ApplyAutoBoundsForCurrentContent(_currentSourceText.Length, combinedResultLen);

        if (!IsVisible)
        {
            Left = -32000;
            Top = -32000;
            Show();
        }

        UpdateLayout();

        if (keepPinnedPosition)
        {
            // Pinned: stay in place, only refresh the content; don't steal focus from the document being read.
            FitPinnedWindowOnScreen();
            return;
        }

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

        if (IsSecondLayerActive)
        {
            SetSecondLayerVisibility(true);
            await Task.WhenAll(ExecuteLayer1TranslationAsync(), ExecuteLayer2TranslationAsync());
        }
        else
        {
            _activeLayer2Cts?.Cancel();
            SetSecondLayerVisibility(false);
            await ExecuteLayer1TranslationAsync();
        }
    }

    private async Task ExecuteLayer1TranslationAsync()
    {
        int reqVer = ++_layer1RequestVersion;
        _activeCts?.Cancel();
        using var cts = new CancellationTokenSource();
        _activeCts = cts;
        var ct = cts.Token;

        _layer1Companion = null;
        TxtLoading.Text = "Đang dịch...";
        TxtLoading.Visibility = Visibility.Visible;
        TxtResult.Visibility = Visibility.Collapsed;
        DiffScrollViewer.Visibility = Visibility.Collapsed;
        BtnOpenApiSettings.Visibility = Visibility.Collapsed;
        GlossaryStripBorder.Visibility = Visibility.Collapsed;

        try
        {
            var res = await TranslateCurrentAsync(
                _currentTargetLang,
                ct,
                msg => Dispatcher.BeginInvoke(() =>
                {
                    if (reqVer == _layer1RequestVersion && TxtLoading.Visibility == Visibility.Visible)
                        TxtLoading.Text = msg;
                }));

            if (!ct.IsCancellationRequested && reqVer == _layer1RequestVersion)
            {
                ApplyResult(res);
                RepositionAfterContentUpdate();
                _ = FetchCompanionAsync(1);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer translation call
        }
        catch (Exception ex)
        {
            if (reqVer == _layer1RequestVersion)
            {
                ApplyResult(new TranslationResult
                {
                    Success = false,
                    EngineUsed = _currentEngine,
                    TargetLanguage = _currentTargetLang,
                    ErrorMessage = $"Lỗi xử lý: {ex.Message}"
                });
                RepositionAfterContentUpdate();
            }
        }
        finally
        {
            if (ReferenceEquals(_activeCts, cts))
                _activeCts = null;
        }
    }

    private async Task ExecuteLayer2TranslationAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentSourceText) || !IsSecondLayerActive)
            return;

        int reqVer = ++_layer2RequestVersion;
        _activeLayer2Cts?.Cancel();
        using var cts = new CancellationTokenSource();
        _activeLayer2Cts = cts;
        var ct = cts.Token;

        _layer2Companion = null;
        TxtLoadingLayer2.Text = "Đang dịch lớp 2...";
        TxtLoadingLayer2.Visibility = Visibility.Visible;
        TxtResultLayer2.Visibility = Visibility.Collapsed;

        try
        {
            var res = await TranslateCurrentAsync(
                _currentLayer2TargetLang,
                ct,
                msg => Dispatcher.BeginInvoke(() =>
                {
                    if (reqVer == _layer2RequestVersion && TxtLoadingLayer2.Visibility == Visibility.Visible)
                        TxtLoadingLayer2.Text = msg;
                }));

            if (!ct.IsCancellationRequested && reqVer == _layer2RequestVersion)
            {
                ApplyLayer2Result(res);
                RepositionAfterContentUpdate();
                _ = FetchCompanionAsync(2);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer Layer 2 translation call
        }
        catch (Exception ex)
        {
            if (reqVer == _layer2RequestVersion)
            {
                ApplyLayer2Result(new TranslationResult
                {
                    Success = false,
                    EngineUsed = _currentEngine,
                    TargetLanguage = _currentLayer2TargetLang,
                    ErrorMessage = $"Lỗi xử lý lớp 2: {ex.Message}"
                });
                RepositionAfterContentUpdate();
            }
        }
        finally
        {
            if (ReferenceEquals(_activeLayer2Cts, cts))
                _activeLayer2Cts = null;
        }
    }

    private async Task ExecuteRewriteAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentSourceText))
            return;

        int reqVer = ++_layer1RequestVersion;
        _activeCts?.Cancel();
        using var cts = new CancellationTokenSource();
        _activeCts = cts;
        var ct = cts.Token;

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
                ct: ct,
                onStatus: msg => Dispatcher.BeginInvoke(() =>
                {
                    if (reqVer == _layer1RequestVersion && TxtLoading.Visibility == Visibility.Visible)
                        TxtLoading.Text = msg;
                }));

            if (!ct.IsCancellationRequested && reqVer == _layer1RequestVersion)
            {
                ApplyResult(res);
                RepositionAfterContentUpdate();
                _ = FetchCompanionAsync(1);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer rewrite call
        }
        catch (Exception ex)
        {
            if (reqVer == _layer1RequestVersion)
            {
                ApplyResult(new TranslationResult
                {
                    Success = false,
                    EngineUsed = "Write",
                    TargetLanguage = _currentWriteTargetLang,
                    ErrorMessage = $"Lỗi viết lại: {ex.Message}"
                });
                RepositionAfterContentUpdate();
            }
        }
        finally
        {
            if (ReferenceEquals(_activeCts, cts))
                _activeCts = null;
        }
    }

    private void RepositionAfterContentUpdate()
    {
        UpdateLayout();
        if (_isPinned)
        {
            FitPinnedWindowOnScreen();
            return;
        }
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

        _lastLayer1Result = _isWriteMode ? null : res;
        UpdatePriorityButton(res);

        if (res.Success)
        {
            string display = FormatBilingualIfEnabled(OutputResult(res, _layer1Companion, _settings.Current.BilingualMode));
            _lastCleanResultText = display;
            TxtResult.Text = display;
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
        int combinedResultLen = _lastCleanResultText.Length +
                                (Layer2Panel.Visibility == Visibility.Visible ? _lastCleanLayer2Text.Length : 0);
        ApplyAutoBoundsForCurrentContent(_currentSourceText.Length, combinedResultLen);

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

    private void ApplyLayer2Result(TranslationResult res)
    {
        TxtLoadingLayer2.Visibility = Visibility.Collapsed;
        TxtResultLayer2.Visibility = Visibility.Visible;
        _lastLayer2Success = res.Success;

        _lastLayer2Result = res;

        if (res.Success)
        {
            string display = FormatBilingual(OutputResult(res, _layer2Companion, _settings.Current.BilingualModeLayer2), _settings.Current.BilingualModeLayer2);
            _lastCleanLayer2Text = display;
            TxtResultLayer2.Text = display;
        }
        else
        {
            _lastCleanLayer2Text = string.Empty;
            TxtResultLayer2.Text = $"⚠ {res.ErrorMessage ?? "Không thể dịch lớp 2."}";
        }

        int combinedResultLen = _lastCleanResultText.Length + _lastCleanLayer2Text.Length;
        ApplyAutoBoundsForCurrentContent(_currentSourceText.Length, combinedResultLen);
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

        var removedBg = dark ? BrushFromRgb(110, 0, 0) : BrushFromRgb(254, 226, 226);
        var removedFg = dark ? BrushFromRgb(255, 200, 200) : BrushFromRgb(160, 0, 0);
        var addedBg = dark ? BrushFromRgb(0, 80, 25) : BrushFromRgb(220, 252, 231);
        var addedFg = dark ? BrushFromRgb(190, 255, 200) : BrushFromRgb(0, 95, 30);
        var normalFg = dark ? BrushFromRgb(255, 255, 255) : BrushFromRgb(0, 0, 0);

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
        double baseFont = _isTemporaryWheelZoomed ? _sessionFontSize : _settings.Current.PopupFontSize;
        bool scaleWithWidth = !_isTemporaryWheelZoomed && (_manuallyResizedWidth || Width < ResponsiveTypography.DefaultPopupWidth);
        var m = ResponsiveTypography.Compute(baseFont, Width, scaleWithWidth);
        TxtResult.FontSize = m.ResultFontSize;
        TxtResultLayer2.FontSize = m.ResultFontSize;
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
            RootCard.Background = BrushFromRgb(0, 0, 0);
            RootCard.BorderBrush = BrushFromRgb(128, 128, 128);
            HeaderBorder.Background = BrushFromRgb(20, 20, 20);
            HeaderBorder.BorderBrush = BrushFromRgb(90, 90, 90);
            RewriteBarBorder.Background = BrushFromRgb(20, 20, 20);
            RewriteBarBorder.BorderBrush = BrushFromRgb(90, 90, 90);
            SourceResultSplitter.BorderBrush = BrushFromRgb(90, 90, 90);
            SourceResultSplitter.Foreground = BrushFromRgb(140, 140, 140);
            Layer2Splitter.BorderBrush = BrushFromRgb(90, 90, 90);
            Layer2Splitter.Foreground = BrushFromRgb(140, 140, 140);
            GlossaryStripBorder.Background = BrushFromRgb(20, 20, 20);
            GlossaryStripBorder.BorderBrush = BrushFromRgb(90, 90, 90);

            var fg = BrushFromRgb(255, 255, 255);
            var mutedFg = BrushFromRgb(210, 210, 210);
            TxtResult.Foreground = fg;
            TxtResult.CaretBrush = fg;
            TxtResultLayer2.Foreground = fg;
            TxtResultLayer2.CaretBrush = fg;
            TxtDiffResult.Foreground = fg;
            TxtLoading.Foreground = mutedFg;
            TxtLoadingLayer2.Foreground = mutedFg;
            TxtLayer1Prefix.Foreground = mutedFg;
            TxtLayer2Prefix.Foreground = mutedFg;
            TxtGlossaryHeader.Foreground = mutedFg;
            TxtSourcePreview.Foreground = BrushFromRgb(230, 230, 230);
            TxtSourcePreview.CaretBrush = fg;
            TxtSourceLangBadge.Foreground = fg;
            Resources["GlossaryChipBg"] = BrushFromRgb(45, 45, 45);
            Resources["GlossaryChipFg"] = fg;
            CmbTargetLang.Background = BrushFromRgb(15, 15, 15);
            CmbTargetLang.BorderBrush = BrushFromRgb(150, 150, 150);
            CmbTargetLang.Foreground = fg;
            CmbLayer1TargetLang.Background = BrushFromRgb(15, 15, 15);
            CmbLayer1TargetLang.BorderBrush = BrushFromRgb(150, 150, 150);
            CmbLayer1TargetLang.Foreground = fg;
            CmbLayer2TargetLang.Background = BrushFromRgb(15, 15, 15);
            CmbLayer2TargetLang.BorderBrush = BrushFromRgb(150, 150, 150);
            CmbLayer2TargetLang.Foreground = fg;
            CmbBilingual.Background = BrushFromRgb(15, 15, 15);
            CmbBilingual.BorderBrush = BrushFromRgb(150, 150, 150);
            CmbBilingual.Foreground = fg;
            CmbBilingualLayer2.Background = BrushFromRgb(15, 15, 15);
            CmbBilingualLayer2.BorderBrush = BrushFromRgb(150, 150, 150);
            CmbBilingualLayer2.Foreground = fg;
            CmbWriteLang.Background = BrushFromRgb(15, 15, 15);
            CmbWriteLang.BorderBrush = BrushFromRgb(150, 150, 150);
            CmbWriteLang.Foreground = fg;
            BtnPin.Foreground = fg;
            BtnCopy.Foreground = fg;
            BtnCopyLayout.Foreground = fg;
            BtnReplace.Foreground = fg;
            BtnCopyLayer1.Foreground = fg;
            BtnReplaceLayer1.Foreground = fg;
            BtnCopyBoth.Foreground = fg;
            BtnCopyLayer2.Foreground = fg;
            BtnReplaceLayer2.Foreground = fg;
            BtnMinimize.Foreground = fg;
            BtnClose.Foreground = fg;
            BtnSwapLang.Foreground = fg;
        }
        else
        {
            RootCard.Background = System.Windows.Media.Brushes.White;
            RootCard.BorderBrush = BrushFromRgb(110, 110, 110);
            HeaderBorder.Background = BrushFromRgb(242, 242, 242);
            HeaderBorder.BorderBrush = BrushFromRgb(170, 170, 170);
            RewriteBarBorder.Background = BrushFromRgb(242, 242, 242);
            RewriteBarBorder.BorderBrush = BrushFromRgb(170, 170, 170);
            SourceResultSplitter.BorderBrush = BrushFromRgb(170, 170, 170);
            SourceResultSplitter.Foreground = BrushFromRgb(120, 120, 120);
            Layer2Splitter.BorderBrush = BrushFromRgb(170, 170, 170);
            Layer2Splitter.Foreground = BrushFromRgb(120, 120, 120);
            GlossaryStripBorder.Background = BrushFromRgb(242, 242, 242);
            GlossaryStripBorder.BorderBrush = BrushFromRgb(170, 170, 170);

            var fg = BrushFromRgb(0, 0, 0);
            var mutedFg = BrushFromRgb(40, 40, 40);
            TxtResult.Foreground = fg;
            TxtResult.CaretBrush = fg;
            TxtResultLayer2.Foreground = fg;
            TxtResultLayer2.CaretBrush = fg;
            TxtDiffResult.Foreground = fg;
            TxtLoading.Foreground = BrushFromRgb(60, 60, 60);
            TxtLoadingLayer2.Foreground = BrushFromRgb(60, 60, 60);
            TxtLayer1Prefix.Foreground = mutedFg;
            TxtLayer2Prefix.Foreground = mutedFg;
            TxtGlossaryHeader.Foreground = mutedFg;
            TxtSourcePreview.Foreground = BrushFromRgb(25, 25, 25);
            TxtSourcePreview.CaretBrush = fg;
            TxtSourceLangBadge.Foreground = fg;
            Resources["GlossaryChipBg"] = BrushFromRgb(225, 225, 225);
            Resources["GlossaryChipFg"] = BrushFromRgb(0, 0, 0);
            CmbBilingual.Background = BrushFromRgb(255, 255, 255);
            CmbBilingual.BorderBrush = BrushFromRgb(110, 110, 110);
            CmbBilingual.Foreground = fg;
            CmbBilingualLayer2.Background = BrushFromRgb(255, 255, 255);
            CmbBilingualLayer2.BorderBrush = BrushFromRgb(110, 110, 110);
            CmbBilingualLayer2.Foreground = fg;
            CmbTargetLang.Background = BrushFromRgb(255, 255, 255);
            CmbTargetLang.BorderBrush = BrushFromRgb(110, 110, 110);
            CmbTargetLang.Foreground = fg;
            CmbLayer1TargetLang.Background = BrushFromRgb(255, 255, 255);
            CmbLayer1TargetLang.BorderBrush = BrushFromRgb(110, 110, 110);
            CmbLayer1TargetLang.Foreground = fg;
            CmbLayer2TargetLang.Background = BrushFromRgb(255, 255, 255);
            CmbLayer2TargetLang.BorderBrush = BrushFromRgb(110, 110, 110);
            CmbLayer2TargetLang.Foreground = fg;
            CmbWriteLang.Background = BrushFromRgb(255, 255, 255);
            CmbWriteLang.BorderBrush = BrushFromRgb(110, 110, 110);
            CmbWriteLang.Foreground = fg;
            BtnPin.Foreground = fg;
            BtnCopy.Foreground = fg;
            BtnCopyLayout.Foreground = fg;
            BtnReplace.Foreground = fg;
            BtnCopyLayer1.Foreground = fg;
            BtnReplaceLayer1.Foreground = fg;
            BtnCopyBoth.Foreground = fg;
            BtnCopyLayer2.Foreground = fg;
            BtnReplaceLayer2.Foreground = fg;
            BtnMinimize.Foreground = fg;
            BtnClose.Foreground = fg;
            BtnSwapLang.Foreground = fg;
        }

        // Opaque window: its background must match the card; Windows 11 draws the border in the theme colour
        Background = RootCard.Background;
        if (RootCard.BorderBrush is SolidColorBrush borderBrush)
            DwmWindowStyle.SetBorderColor(new WindowInteropHelper(this).Handle, borderBrush.Color);
        UpdateCopyLayoutButton();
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
        var idleFg = dark ? BrushFromRgb(235, 235, 235) : BrushFromRgb(25, 25, 25);

        var buttons = new[] { BtnPriority, BtnGoogle, BtnBing, BtnAI, BtnWrite };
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
        BilingualPanel.Visibility = _isWriteMode ? Visibility.Collapsed : Visibility.Visible;
        LanguageControlsPanel.Visibility = (!_isWriteMode && !IsSecondLayerActive)
            ? Visibility.Visible
            : Visibility.Collapsed;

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
                ? (dark ? BrushFromRgb(60, 60, 60) : BrushFromRgb(226, 232, 240))
                : idleBg;
            BtnToggleCleanView.Foreground = _showCleanWriteText
                ? (dark ? BrushFromRgb(255, 255, 255) : BrushFromRgb(15, 23, 42))
                : idleFg;
        }
    }

    private void SetTargetLangCombo(string langCode)
    {
        SelectComboItemByTag(CmbTargetLang, langCode);
        SelectComboItemByTag(CmbLayer1TargetLang, langCode);
    }

    private void SetLayer2TargetLangCombo(string langCode) => SelectComboItemByTag(CmbLayer2TargetLang, langCode);

    private void SetWriteLangCombo(string langCode) => SelectComboItemByTag(CmbWriteLang, langCode);

    private void SelectComboItemByTag(System.Windows.Controls.ComboBox combo, string langCode)
    {
        _suppressComboEvent = true;
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), langCode, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                break;
            }
        }
        _suppressComboEvent = false;
    }

    private string NormalizeEngineTag(string engineUsed)
    {
        if (string.Equals(_settings.Current.ActiveEngine, "Priority", StringComparison.OrdinalIgnoreCase))
            return "Priority";
        if (string.IsNullOrWhiteSpace(engineUsed)) return "Google";
        if (engineUsed.StartsWith("Bing", StringComparison.OrdinalIgnoreCase)) return "Bing";
        if (engineUsed.StartsWith("AI", StringComparison.OrdinalIgnoreCase) ||
            engineUsed.StartsWith("Gemini", StringComparison.OrdinalIgnoreCase) ||
            engineUsed.StartsWith("OpenAI", StringComparison.OrdinalIgnoreCase) ||
            engineUsed.StartsWith("Claude", StringComparison.OrdinalIgnoreCase))
            return "AI";
        return "Google";
    }

    private static SolidColorBrush BrushFromRgb(byte r, byte g, byte b) =>
        new(System.Windows.Media.Color.FromRgb(r, g, b));

    private void BtnToggleCleanView_Click(object sender, RoutedEventArgs e)
    {
        _showCleanWriteText = !_showCleanWriteText;
        UpdateModeUi();
        RenderResultBody();
    }

    // ───────────── Song ngữ (bilingual) & Ưu tiên (priority) helpers ─────────────

    private string ApplyBilingualTarget(string currentTarget)
    {
        if (_manualTargetLangOverride || string.IsNullOrWhiteSpace(_currentSourceText)) return currentTarget;
        var forced = BilingualFormatter.ResolveTarget(
            _settings.Current.BilingualMode,
            LanguageDetector.Detect(_currentSourceText));
        return forced ?? currentTarget;
    }

    private string FormatBilingualIfEnabled(TranslationResult res) =>
        FormatBilingual(res, _settings.Current.BilingualMode);

    /// <summary>Layer 2 target: the language chosen by the user, unless auto-swap is enabled in Settings.</summary>
    private string ResolveLayer2Target(string text, string layer1Target, string configuredSecondTarget)
    {
        if (_settings.Current.SecondLayerAutoSwap)
            return LanguageDetector.ResolveSecondTargetLanguage(text, layer1Target, configuredSecondTarget);
        return string.IsNullOrWhiteSpace(configuredSecondTarget) ? "ja" : configuredSecondTarget.Trim().ToLowerInvariant();
    }

    private async void CmbBilingualLayer2_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressComboEvent) return;
        if (CmbBilingualLayer2.SelectedItem is not ComboBoxItem item || item.Tag is not string mode) return;

        var s = _settings.Current;
        s.BilingualModeLayer2 = BilingualFormatter.Normalize(mode);
        _settings.Save(s);

        if (_lastLayer2Result != null && IsSecondLayerActive)
        {
            ApplyLayer2Result(_lastLayer2Result);
            RepositionAfterContentUpdate();
            await FetchCompanionAsync(2);
        }
    }

    /// <summary>Translates the current source: cell by cell when it came from Excel, otherwise as one text.</summary>
    private Task<TranslationResult> TranslateCurrentAsync(string targetLang, CancellationToken ct, Action<string>? onStatus)
    {
        if (_isSpreadsheetSource)
            return _orchestrator.TranslateCellsAsync(_currentSourceText, _currentEngine, targetLang, ct, onStatus);
        return _orchestrator.TranslateAsync(
            _currentSourceText, explicitEngine: _currentEngine, explicitTargetLang: targetLang, ct: ct, onStatus: onStatus);
    }

    private string FormatBilingual(TranslationResult res, string? mode)
    {
        if (!_isWriteMode && SpreadsheetOutput.HasCells(res))
            return SpreadsheetOutput.BuildDisplay(res, mode);
        if (_isWriteMode || !BilingualFormatter.IsOn(mode))
            return res.TranslatedText;

        string source = !string.IsNullOrWhiteSpace(res.ExtractedSourceText)
            ? res.ExtractedSourceText!
            : _currentSourceText;
        if (string.IsNullOrWhiteSpace(source) || source is "[OCR]" or "[AI Vision OCR]")
            return res.TranslatedText;

        string srcLang = string.IsNullOrWhiteSpace(res.DetectedSourceLanguage) ||
                         string.Equals(res.DetectedSourceLanguage, "auto", StringComparison.OrdinalIgnoreCase)
            ? LanguageDetector.Detect(source)
            : res.DetectedSourceLanguage;
        string tgtLang = string.IsNullOrWhiteSpace(res.TargetLanguage) ? _currentTargetLang : res.TargetLanguage;

        return BilingualFormatter.Format(source, res.TranslatedText, srcLang, tgtLang, mode);
    }

    private void SetBilingualCombo(string? mode) =>
        SelectComboItemByTag(CmbBilingual, BilingualFormatter.Normalize(mode));

    private void UpdatePriorityButton(TranslationResult res)
    {
        if (!string.Equals(_currentEngine, "Priority", StringComparison.OrdinalIgnoreCase) || _isWriteMode)
        {
            BtnPriority.Content = "Ưu tiên";
            return;
        }

        string used = res.EngineUsed ?? string.Empty;
        string shortName =
            used.Contains("Claude", StringComparison.OrdinalIgnoreCase) ? "Claude" :
            used.Contains("Gemini", StringComparison.OrdinalIgnoreCase) ? "Gemini" :
            used.Contains("OpenAI", StringComparison.OrdinalIgnoreCase) ? "OpenAI" :
            used.StartsWith("Bing", StringComparison.OrdinalIgnoreCase) ? "Bing" :
            used.StartsWith("Google", StringComparison.OrdinalIgnoreCase) ? "Google" : string.Empty;

        BtnPriority.Content = res.Success && shortName.Length > 0 ? $"★ {shortName}" : "Ưu tiên";
        BtnPriority.ToolTip = $"Thứ tự ưu tiên: {string.Join(" → ", _orchestrator.GetPriorityChain())}" +
                              (res.Success && shortName.Length > 0
                                  ? $"\nĐã dùng: {shortName}{(res.UsedFallback ? " (dự phòng)" : string.Empty)}"
                                  : string.Empty) +
                              "\n(Ctrl+0)";
    }

    private async void CmbBilingual_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressComboEvent) return;
        if (CmbBilingual.SelectedItem is not ComboBoxItem item || item.Tag is not string mode) return;

        var s = _settings.Current;
        s.BilingualMode = BilingualFormatter.Normalize(mode);
        _settings.Save(s);

        if (_isWriteMode || string.IsNullOrWhiteSpace(_currentSourceText)) return;

        // If the bilingual pair implies another target language, translate again; otherwise just re-format.
        string newTarget = ApplyBilingualTarget(_currentTargetLang);
        if (!string.Equals(newTarget, _currentTargetLang, StringComparison.OrdinalIgnoreCase))
        {
            _currentTargetLang = newTarget;
            SetTargetLangCombo(_currentTargetLang);
            await ExecuteTranslationAsync();
        }
        else if (_lastLayer1Result != null)
        {
            ApplyResult(_lastLayer1Result);
            RepositionAfterContentUpdate();
            await FetchCompanionAsync(1);
        }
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
            _activeLayer2Cts?.Cancel();
            _currentEngine = "Write";
            _currentWriteTargetLang = "auto";
            SetWriteLangCombo(_currentWriteTargetLang);
            UpdateModeUi();
            SetSecondLayerVisibility(false);
            await ExecuteRewriteAsync();
        }
        else
        {
            _isWriteMode = false;
            _currentEngine = engine;
            UpdateModeUi();
            SetSecondLayerVisibility(IsSecondLayerActive);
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

    private async void CmbTargetLang_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        await HandleLayer1TargetChangedAsync(CmbTargetLang);

    private async void CmbLayer1TargetLang_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        await HandleLayer1TargetChangedAsync(CmbLayer1TargetLang);

    private async Task HandleLayer1TargetChangedAsync(System.Windows.Controls.ComboBox combo)
    {
        if (_suppressComboEvent) return;
        if (combo.SelectedItem is ComboBoxItem item && item.Tag is string lang)
        {
            _manualTargetLangOverride = true;
            _currentTargetLang = lang;
            SetTargetLangCombo(_currentTargetLang);
            if (!_manualLayer2LangOverride)
            {
                _currentLayer2TargetLang = ResolveLayer2Target(
                    _currentSourceText,
                    _currentTargetLang,
                    _settings.Current.SecondLayerTargetLanguage);
                SetLayer2TargetLangCombo(_currentLayer2TargetLang);
            }
            await ExecuteTranslationAsync();
        }
    }

    private async void CmbLayer2TargetLang_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressComboEvent) return;
        if (CmbLayer2TargetLang.SelectedItem is ComboBoxItem item && item.Tag is string lang)
        {
            _manualLayer2LangOverride = true;
            _currentLayer2TargetLang = lang;
            if (IsSecondLayerActive && !string.IsNullOrWhiteSpace(_currentSourceText))
                await ExecuteLayer2TranslationAsync();
        }
    }

    private async void BtnSwapLang_Click(object sender, RoutedEventArgs e)
    {
        _manualTargetLangOverride = true;
        _currentTargetLang = string.Equals(_currentTargetLang, _settings.Current.PrimaryTargetLanguage, StringComparison.OrdinalIgnoreCase)
            ? _settings.Current.SecondaryTargetLanguage
            : _settings.Current.PrimaryTargetLanguage;
        SetTargetLangCombo(_currentTargetLang);
        if (!_manualLayer2LangOverride)
        {
            _currentLayer2TargetLang = ResolveLayer2Target(
                _currentSourceText,
                _currentTargetLang,
                _settings.Current.SecondLayerTargetLanguage);
            SetLayer2TargetLangCombo(_currentLayer2TargetLang);
        }
        await ExecuteTranslationAsync();
    }

    public bool IsPinned => _isPinned;

    private void BtnPin_Click(object sender, RoutedEventArgs e) => TogglePin();

    private void TogglePin()
    {
        _isPinned = !_isPinned;
        if (_isPinned)
            _userDraggedWindow = true; // freeze the current position while pinned
        BtnPin.Opacity = _isPinned ? 1.0 : 0.45;
        BtnPin.Background = _isPinned ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 37, 99, 235)) : System.Windows.Media.Brushes.Transparent;
        BtnPin.ToolTip = _isPinned
            ? "Đang ghim: cửa sổ giữ nguyên vị trí, dịch đoạn mới vẫn hiện tại đây. Bấm để bỏ ghim (Alt+P)"
            : "Ghim cửa sổ (Alt+P)";
    }

    /// <summary>
    /// While pinned the window never moves; if new content would make it run past the bottom of the
    /// screen, cap its height instead (the text area scrolls).
    /// </summary>
    private void FitPinnedWindowOnScreen()
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            var workArea = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
            double scaleY = VisualTreeHelper.GetDpi(this).DpiScaleY;
            if (scaleY <= 0) scaleY = 1.0;
            double available = workArea.Bottom / scaleY - Top - 6;
            if (available >= MinHeight && (double.IsInfinity(MaxHeight) || double.IsNaN(MaxHeight) || MaxHeight > available))
                MaxHeight = available;
        }
        catch
        {
            // Best effort only; never break translation display because of a screen query.
        }
    }

    private string GetLayer1RawText() =>
        _lastResultSuccess && !string.IsNullOrWhiteSpace(_lastCleanResultText)
            ? _lastCleanResultText
            : TxtResult.Text;

    private string GetLayer2RawText() =>
        _lastLayer2Success && !string.IsNullOrWhiteSpace(_lastCleanLayer2Text)
            ? _lastCleanLayer2Text
            : TxtResultLayer2.Text;

    // Copy / Replace use the layout chosen with the ↕ / ≡ button (or the right-click menu).
    // Excel source: paste back cell by cell (each value — bilingual or not — stays inside its own cell).
    private bool Layer1HasCells => !_isWriteMode && _lastResultSuccess && SpreadsheetOutput.HasCells(_lastLayer1Result);
    private bool Layer2HasCells => _lastLayer2Success && SpreadsheetOutput.HasCells(_lastLayer2Result);

    // Spreadsheet text → its HTML-table twin, so copy/paste into Google Sheets / Excel for the web keeps cells intact.
    private readonly Dictionary<string, string> _htmlTwin = new();

    private string WithHtmlTwin(string text, string html)
    {
        if (_htmlTwin.Count > 8) _htmlTwin.Clear();
        _htmlTwin[text] = html;
        return text;
    }

    private string? HtmlTwinFor(string text) => _htmlTwin.TryGetValue(text, out var html) ? html : null;

    private string GetLayer1CopyableText(string? layout = null) =>
        Layer1HasCells
            ? WithHtmlTwin(
                SpreadsheetOutput.BuildClipboard(Layer1Out, _settings.Current.BilingualMode),
                SpreadsheetOutput.BuildClipboardHtml(Layer1Out, _settings.Current.BilingualMode, _sourceSheetHtml))
            : BilingualFormatter.ApplyLayout(GetLayer1RawText(), layout ?? _settings.Current.CopyLayout);

    private string GetLayer2CopyableText(string? layout = null) =>
        Layer2HasCells
            ? WithHtmlTwin(
                SpreadsheetOutput.BuildClipboard(Layer2Out, _settings.Current.BilingualModeLayer2),
                SpreadsheetOutput.BuildClipboardHtml(Layer2Out, _settings.Current.BilingualModeLayer2, _sourceSheetHtml))
            : BilingualFormatter.ApplyLayout(GetLayer2RawText(), layout ?? _settings.Current.CopyLayout);

    private string GetBothLayersCopyableText(string? layout = null)
    {
        if (Layer1HasCells && Layer2HasCells)
            return WithHtmlTwin(
                SpreadsheetOutput.BuildClipboardBoth(
                    Layer1Out, _settings.Current.BilingualMode,
                    Layer2Out, _settings.Current.BilingualModeLayer2),
                SpreadsheetOutput.BuildClipboardBothHtml(
                    Layer1Out, _settings.Current.BilingualMode,
                    Layer2Out, _settings.Current.BilingualModeLayer2,
                    _sourceSheetHtml));

        string t1 = GetLayer1RawText();
        string t2 = GetLayer2RawText();
        bool ok1 = !string.IsNullOrWhiteSpace(t1) && !t1.StartsWith("⚠");
        bool ok2 = !string.IsNullOrWhiteSpace(t2) && !t2.StartsWith("⚠");

        string combined = (ok1, ok2) switch
        {
            (true, true) => $"{t1}{Environment.NewLine}{Environment.NewLine}{t2}",
            (true, false) => t1,
            (false, true) => t2,
            _ => string.Empty
        };
        return BilingualFormatter.ApplyLayout(combined, layout ?? _settings.Current.CopyLayout);
    }

    private void BtnCopyLayout_Click(object sender, RoutedEventArgs e)
    {
        var s = _settings.Current;
        s.CopyLayout = BilingualFormatter.IsCompact(s.CopyLayout)
            ? BilingualFormatter.LayoutSpaced
            : BilingualFormatter.LayoutCompact;
        _settings.Save(s);
        UpdateCopyLayoutButton();
    }

    private void UpdateCopyLayoutButton()
    {
        bool compact = BilingualFormatter.IsCompact(_settings.Current.CopyLayout);
        BtnCopyLayout.Content = compact ? "≡" : "↕";
        BtnCopyLayout.ToolTip = compact
            ? "Kiểu sao chép / thay thế: LIỀN (không cách dòng giữa các đoạn). Bấm để đổi sang CÓ cách dòng.\nMẹo: chuột phải nút ⧉ hoặc ⇄ để chọn kiểu cho 1 lần."
            : "Kiểu sao chép / thay thế: CÓ cách dòng giữa các đoạn. Bấm để đổi sang LIỀN (không cách dòng).\nMẹo: chuột phải nút ⧉ hoặc ⇄ để chọn kiểu cho 1 lần.";
    }

    /// <summary>Right-click on any copy / replace button: choose "liền" or "cách dòng" for that one action.</summary>
    private void AttachCopyLayoutMenus()
    {
        void Attach(System.Windows.Controls.Button btn, bool replace, Func<string?, string> getText, string glyph, Func<string?, Task>? replaceAction = null)
        {
            var menu = new ContextMenu();
            foreach (var (label, layout) in new[]
                     {
                         (replace ? "Thay thế — liền (không cách dòng)" : "Sao chép — liền (không cách dòng)", BilingualFormatter.LayoutCompact),
                         (replace ? "Thay thế — có cách dòng giữa các đoạn" : "Sao chép — có cách dòng giữa các đoạn", BilingualFormatter.LayoutSpaced)
                     })
            {
                var item = new MenuItem { Header = label };
                item.Click += async (_, _) =>
                {
                    if (replace) await (replaceAction != null ? replaceAction(layout) : ReplaceWithTextAsync(getText(layout)));
                    else await CopyTextWithFeedbackAsync(btn, getText(layout), glyph);
                };
                menu.Items.Add(item);
            }
            btn.ContextMenu = menu;
        }

        Attach(BtnCopy, false, l => GetLayer1CopyableText(l), "⧉");
        Attach(BtnCopyLayer1, false, l => GetLayer1CopyableText(l), "⧉");
        Attach(BtnCopyLayer2, false, l => GetLayer2CopyableText(l), "⧉");
        Attach(BtnCopyBoth, false, l => GetBothLayersCopyableText(l), "⧉2");
        Attach(BtnReplace, true, l => GetLayer1CopyableText(l), "⇄", l => ReplaceLayer1Async(l));
        Attach(BtnReplaceLayer1, true, l => GetLayer1CopyableText(l), "⇄", l => ReplaceLayer1Async(l));
        Attach(BtnReplaceLayer2, true, l => GetLayer2CopyableText(l), "⇄", l => ReplaceLayer2Async(l));
    }

    private async Task CopyTextWithFeedbackAsync(System.Windows.Controls.Button btn, string text, string restoreGlyph)
    {
        if (string.IsNullOrWhiteSpace(text) || text.StartsWith("⚠"))
            return;

        string? html = HtmlTwinFor(text);
        if (html != null) await _clipboard.SetClipboardTextAndHtmlAsync(text, html);
        else await _clipboard.SetClipboardTextAsync(text);
        btn.Content = "✓";
        await Task.Delay(900);
        btn.Content = restoreGlyph;
    }

    private async Task ReplaceWithTextAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.StartsWith("⚠")) return;

        bool keepPinned = _isPinned;
        Hide(); // gives focus back to the document so the paste lands there
        await Task.Delay(80);
        await _clipboard.ReplaceSelectionAsync(text, HtmlTwinFor(text));

        if (keepPinned)
        {
            // Pinned: come back at the same place without stealing focus from the document.
            ShowActivated = false;
            Show();
            ShowActivated = true;
        }
    }

    private async void BtnCopy_Click(object sender, RoutedEventArgs e) =>
        await CopyTextWithFeedbackAsync(BtnCopy, GetLayer1CopyableText(), "⧉");

    private async void BtnCopyLayer1_Click(object sender, RoutedEventArgs e) =>
        await CopyTextWithFeedbackAsync(BtnCopyLayer1, GetLayer1CopyableText(), "⧉");

    private async void BtnCopyLayer2_Click(object sender, RoutedEventArgs e) =>
        await CopyTextWithFeedbackAsync(BtnCopyLayer2, GetLayer2CopyableText(), "⧉");

    private async void BtnCopyBoth_Click(object sender, RoutedEventArgs e) =>
        await CopyTextWithFeedbackAsync(BtnCopyBoth, GetBothLayersCopyableText(), "⧉2");

    private async void BtnReplace_Click(object sender, RoutedEventArgs e) =>
        await ReplaceLayer1Async();

    private async void BtnReplaceLayer1_Click(object sender, RoutedEventArgs e) =>
        await ReplaceLayer1Async();

    private async void BtnReplaceLayer2_Click(object sender, RoutedEventArgs e) =>
        await ReplaceLayer2Async();

    private TranslationResult Layer1Out => OutputResult(_lastLayer1Result!, _layer1Companion, _settings.Current.BilingualMode);
    private TranslationResult Layer2Out => OutputResult(_lastLayer2Result!, _layer2Companion, _settings.Current.BilingualModeLayer2);

    /// <summary>
    /// "Dịch/EN" / "Dịch/VN": use the English / Vietnamese version as the line under the translation.
    /// Other modes (or no companion yet): the result as it is (original text underneath).
    /// </summary>
    private static TranslationResult OutputResult(TranslationResult res, TranslationResult? companion, string? mode)
    {
        string? companionLang = BilingualFormatter.CompanionLanguage(mode);
        if (companionLang == null || companion is not { Success: true } ||
            !string.Equals(companion.TargetLanguage, companionLang, StringComparison.OrdinalIgnoreCase))
            return res;

        return new TranslationResult
        {
            Success = res.Success,
            TranslatedText = res.TranslatedText,
            TargetLanguage = res.TargetLanguage,
            EngineUsed = res.EngineUsed,
            ErrorMessage = res.ErrorMessage,
            UsedFallback = res.UsedFallback,
            MatchedGlossary = res.MatchedGlossary,
            TranslatedCells = res.TranslatedCells,
            // the companion (English / Vietnamese) version takes the place of the original underneath
            ExtractedSourceText = companion.TranslatedText,
            DetectedSourceLanguage = companion.TargetLanguage,
            SourceCells = res.SourceCells != null ? (companion.TranslatedCells ?? res.SourceCells) : null
        };
    }

    /// <summary>
    /// For "Dịch/EN" / "Dịch/VN": when neither the original nor the translation is already English / Vietnamese,
    /// translate the original once more into that language, then refresh the layer.
    /// </summary>
    private async Task FetchCompanionAsync(int layer)
    {
        var res = layer == 1 ? _lastLayer1Result : _lastLayer2Result;
        string mode = layer == 1 ? _settings.Current.BilingualMode : _settings.Current.BilingualModeLayer2;
        if (_isWriteMode || res is not { Success: true }) return;
        if ((layer == 1 ? _layer1Companion : _layer2Companion) is { Success: true } existing &&
            string.Equals(existing.TargetLanguage, BilingualFormatter.CompanionLanguage(mode), StringComparison.OrdinalIgnoreCase))
            return;

        string source = !string.IsNullOrWhiteSpace(res.ExtractedSourceText) ? res.ExtractedSourceText! : _currentSourceText;
        if (string.IsNullOrWhiteSpace(source) || source is "[OCR]" or "[AI Vision OCR]") return;

        string srcLang = LanguageDetector.Detect(source);
        if (!BilingualFormatter.NeedsCompanionTranslation(mode, srcLang, res.TargetLanguage)) return;
        string companionLang = BilingualFormatter.CompanionLanguage(mode)!;

        int version = ++_companionVersion[layer];
        int layerVer = layer == 1 ? _layer1RequestVersion : _layer2RequestVersion;
        try
        {
            var companion = _isSpreadsheetSource && res.SourceCells != null
                ? await _orchestrator.TranslateCellsAsync(source, _currentEngine, companionLang)
                : await _orchestrator.TranslateAsync(source, explicitEngine: _currentEngine, explicitTargetLang: companionLang);

            // Ignore if something newer happened meanwhile
            if (version != _companionVersion[layer] ||
                layerVer != (layer == 1 ? _layer1RequestVersion : _layer2RequestVersion)) return;
            if (!companion.Success) return;

            if (layer == 1 && ReferenceEquals(res, _lastLayer1Result))
            {
                _layer1Companion = companion;
                ApplyResult(_lastLayer1Result);
            }
            else if (layer == 2 && ReferenceEquals(res, _lastLayer2Result))
            {
                _layer2Companion = companion;
                ApplyLayer2Result(_lastLayer2Result);
            }
            RepositionAfterContentUpdate();
        }
        catch
        {
            // Companion line is optional; keep the original underneath when it can't be fetched.
        }
    }

    private Task ReplaceLayer1Async(string? layout = null) =>
        Layer1HasCells && TryWriteExcelCells(Layer1Out, _settings.Current.BilingualMode)
            ? Task.CompletedTask
            : ReplaceWithTextAsync(GetLayer1CopyableText(layout));

    private Task ReplaceLayer2Async(string? layout = null) =>
        Layer2HasCells && TryWriteExcelCells(Layer2Out, _settings.Current.BilingualModeLayer2)
            ? Task.CompletedTask
            : ReplaceWithTextAsync(GetLayer2CopyableText(layout));

    /// <summary>
    /// Excel: write each translation straight into its own cell (top-left of a merged block), so bilingual
    /// text stays inside ONE cell and merges/formatting are kept. Returns false to fall back to a normal paste.
    /// </summary>
    private bool TryWriteExcelCells(TranslationResult res, string? bilingualMode)
    {
        if (_excelSelection is not { } sel || res.SourceCells == null) return false;
        if (!ExcelComBridge.MatchesGrid(sel, res.SourceCells)) return false;
        int written = ExcelComBridge.WriteCells(sel, (r, c) => SpreadsheetOutput.CellValueAt(res, bilingualMode, r, c));
        if (written < 0) return false;
        if (!_isPinned) Hide();
        return true;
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

    private void Layer2Splitter_DragStarted(object sender, DragStartedEventArgs e)
    {
        EnsureManualResizeMode();
        _manuallyResizedSplitter = true;
        if (SourcePreviewBorder.Visibility == Visibility.Visible)
        {
            SourceRow.MaxHeight = double.PositiveInfinity;
            double curSourceH = Math.Max(SourceRow.MinHeight, SourcePreviewBorder.ActualHeight);
            SourceRow.Height = new GridLength(curSourceH, GridUnitType.Pixel);
        }
        double curLayer1H = Math.Max(ResultRow.MinHeight, ResultPanel.ActualHeight);
        ResultRow.Height = new GridLength(curLayer1H, GridUnitType.Pixel);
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
        if (e.Delta == 0) return;

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            AdjustBaseFontSize(e.Delta > 0 ? 1.0 : -1.0);
            return;
        }

        // Pinned: the plain wheel only scrolls the text; zooming needs Ctrl + wheel (handled above).
        if (_isPinned)
            return;

        if (!_settings.Current.EnableWheelZoomOnPopup || Keyboard.Modifiers != ModifierKeys.None)
            return;

        var origin = e.OriginalSource as DependencyObject;
        if (IsDescendantOf(origin, HeaderBorder))
        {
            e.Handled = true;
            ApplyTemporaryWheelZoom(e.Delta);
            return;
        }

        if (IsDescendantOf(origin, ResultPanel))
        {
            var sv = DiffScrollViewer.Visibility == Visibility.Visible
                ? DiffScrollViewer
                : FindVisualChild<ScrollViewer>(TxtResult);
            if (sv == null || sv.ScrollableHeight <= 0.5)
            {
                e.Handled = true;
                ApplyTemporaryWheelZoom(e.Delta);
            }
            return;
        }

        if (Layer2Panel.Visibility == Visibility.Visible && IsDescendantOf(origin, Layer2Panel))
        {
            var sv = FindVisualChild<ScrollViewer>(TxtResultLayer2);
            if (sv == null || sv.ScrollableHeight <= 0.5)
            {
                e.Handled = true;
                ApplyTemporaryWheelZoom(e.Delta);
            }
        }
    }

    private void ApplyTemporaryWheelZoom(int wheelDelta)
    {
        var mon = MonitorDpiHelper.GetMonitorAtPhysicalPoint(_anchorPoint.X, _anchorPoint.Y);
        double workW = mon.WorkArea.Width / mon.DpiScale;
        double maxZoomW = Math.Max(480, workW * 0.88);
        MaxWidth = maxZoomW;

        var (nextFont, nextWidth) = ResponsiveTypography.ComputeWheelZoomStep(
            _sessionFontSize,
            Width,
            wheelDelta,
            MinWidth,
            maxZoomW);

        _isTemporaryWheelZoomed = true;
        _sessionFontSize = nextFont;
        _manuallyResizedWidth = true;
        Width = nextWidth;

        ApplyResponsiveTypography();
        RepositionAfterContentUpdate();
    }

    private static bool IsDescendantOf(DependencyObject? node, DependencyObject ancestor)
    {
        while (node != null)
        {
            if (ReferenceEquals(node, ancestor))
                return true;

            node = node is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node)
                : (node is ContentElement ce ? ContentOperations.GetParent(ce) : LogicalTreeHelper.GetParent(node));
        }
        return false;
    }

    private static T? FindVisualChild<T>(DependencyObject? parent) where T : DependencyObject
    {
        if (parent == null) return null;
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
                return match;
            var nested = FindVisualChild<T>(child);
            if (nested != null)
                return nested;
        }
        return null;
    }

    private void AdjustBaseFontSize(double step)
    {
        _isTemporaryWheelZoomed = false;
        _settings.Current.PopupFontSize = Math.Clamp(
            Math.Round(_settings.Current.PopupFontSize + step, 1),
            11.0,
            26.0);
        _sessionFontSize = _settings.Current.PopupFontSize;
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
                if (!_manualLayer2LangOverride)
                {
                    _currentLayer2TargetLang = ResolveLayer2Target(
                        _currentSourceText,
                        _currentTargetLang,
                        _settings.Current.SecondLayerTargetLanguage);
                    SetLayer2TargetLangCombo(_currentLayer2TargetLang);
                }
                await ExecuteTranslationAsync();
            }
        }
    }

    private async void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            HidePopup();
            return;
        }

        var mods = Keyboard.Modifiers;
        bool ctrl = (mods & ModifierKeys.Control) != 0;
        bool alt = (mods & ModifierKeys.Alt) != 0;
        bool shift = (mods & ModifierKeys.Shift) != 0;

        if (!ctrl && alt && key == Key.P)
        {
            e.Handled = true;
            BtnPin_Click(this, new RoutedEventArgs());
            return;
        }

        if (ctrl && alt)
        {
            if (IsSecondLayerActive && key == Key.C)
            {
                e.Handled = true;
                await CopyTextWithFeedbackAsync(BtnCopyLayer2, GetLayer2CopyableText(), "⧉");
                return;
            }

            if (IsSecondLayerActive && key == Key.Enter)
            {
                e.Handled = true;
                await ReplaceLayer2Async();
                return;
            }
        }

        if (ctrl && !alt)
        {
            if (key == Key.Enter)
            {
                e.Handled = true;
                await ReplaceLayer1Async();
                return;
            }

            if (shift && key == Key.C)
            {
                e.Handled = true;
                await CopyTextWithFeedbackAsync(BtnCopy, GetLayer1CopyableText(), "⧉");
                return;
            }

            if (key == Key.D0) { e.Handled = true; await SwitchEngineAsync("Priority"); return; }
            if (key == Key.D1) { e.Handled = true; await SwitchEngineAsync("Google"); return; }
            if (key == Key.D2) { e.Handled = true; await SwitchEngineAsync("Bing"); return; }
            if (key == Key.D3) { e.Handled = true; await SwitchEngineAsync("AI"); return; }
            if (key == Key.D4) { e.Handled = true; await SwitchEngineAsync("Write"); return; }

            if (key is Key.OemPlus or Key.Add)
            {
                e.Handled = true;
                AdjustBaseFontSize(1.0);
            }
            else if (key is Key.OemMinus or Key.Subtract)
            {
                e.Handled = true;
                AdjustBaseFontSize(-1.0);
            }
            else if (key is Key.D0 or Key.NumPad0)
            {
                e.Handled = true;
                _isTemporaryWheelZoomed = false;
                _settings.Current.PopupFontSize = ResponsiveTypography.DefaultBaseFontSize;
                _sessionFontSize = ResponsiveTypography.DefaultBaseFontSize;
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
        _activeLayer2Cts?.Cancel();
        _isPinned = false;
        BtnPin.Opacity = 0.45;
        BtnPin.Background = System.Windows.Media.Brushes.Transparent;
        if (IsVisible) Hide();
        PopupHidden?.Invoke(this, EventArgs.Empty);
    }
}
