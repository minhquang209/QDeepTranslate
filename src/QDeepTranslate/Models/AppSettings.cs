namespace QDeepTranslate.Models;

public sealed class AppSettings
{
    // Primary trigger: Ctrl+C+C by default
    public bool EnableDoubleCtrlC { get; set; } = true;
    public string DoubleTapHotkey { get; set; } = "Ctrl+C+C";
    public int DoubleCtrlCThresholdMs { get; set; } = 150;

    // Customizable standard hotkeys
    public string TranslateHotkey { get; set; } = "Ctrl+M";
    public string ReplaceHotkey { get; set; } = "Ctrl+Shift+M";
    public string OcrHotkey { get; set; } = "Alt+M";
    public string RewriteHotkey { get; set; } = "Alt+W";

    // Write / Rewrite defaults
    public string DefaultRewriteStyle { get; set; } = "Standard";
    public bool ShowRewriteDiffByDefault { get; set; } = false;

    // Mouse selection icon
    public bool EnableMouseSelectionIcon { get; set; } = true;
    public int MouseIconAutoHideMs { get; set; } = 2500;
    public List<string> ExcludedProcesses { get; set; } = new() { "mstsc", "Taskmgr", "acad", "Revit", "Roamer", "EXCEL" };

    // Language routing (auto-flip: non-VI -> VI, VI -> EN)
    public string PrimaryTargetLanguage { get; set; } = "vi";
    public string SecondaryTargetLanguage { get; set; } = "en";
    public bool EnableSecondTranslationLayer { get; set; } = false;
    public string SecondLayerTargetLanguage { get; set; } = "ja";
    public bool SecondLayerAutoSwap { get; set; } = false; // true = auto-switch Layer 2 language when it equals source/Layer 1

    // Translation engines
    public string ActiveEngine { get; set; } = "Priority"; // Priority, Google, Bing, AI

    // Engine priority chain (used when ActiveEngine = "Priority"). Values: Claude, Gemini, OpenAI, Google, Bing or "" (none).
    // Engines without an API key are skipped automatically; Google is always tried last as a safety net.
    public List<string> EnginePriority { get; set; } = new() { "Claude", "Gemini", "OpenAI", "Google", "Bing" };

    // Bilingual output in the popup: Off | EN/VI | VI/EN | SRC/TGT | TGT/SRC (first one shown on top of each pair)
    public string BilingualMode { get; set; } = "Off";        // Layer 1
    public string BilingualModeLayer2 { get; set; } = "Off";  // Layer 2

    // Copy / Replace layout: "Spaced" keeps blank lines between paragraphs, "Compact" removes them
    public string CopyLayout { get; set; } = "Spaced";
    public string DeepLApiKeyEnc { get; set; } = string.Empty;
    public string GeminiApiKeyEnc { get; set; } = string.Empty;
    public string GeminiModel { get; set; } = "auto";
    public string OpenAIApiKeyEnc { get; set; } = string.Empty;
    public string OpenAIBaseUrl { get; set; } = "https://api.openai.com/v1";
    public string OpenAIModel { get; set; } = "gpt-4o-mini";
    public string ClaudeApiKeyEnc { get; set; } = string.Empty;
    public string ClaudeModel { get; set; } = "claude-haiku-5-5";
    public string AiProvider { get; set; } = "Gemini"; // Gemini | OpenAI | Claude (used when popup selects "AI")

    // OCR
    public string DefaultOcrMode { get; set; } = "Windows"; // Windows | AiVision
    public string WindowsOcrLanguage { get; set; } = "auto"; // auto | en-US | ja

    // UI & Glossary
    public string Theme { get; set; } = "Light"; // Light | Dark
    public bool ShowSourcePreview { get; set; } = true;
    public bool EnableWheelZoomOnPopup { get; set; } = false;
    public double PopupFontSize { get; set; } = 13.5;
    public double PopupWidth { get; set; } = 460;
    public string CloseButtonAction { get; set; } = "HideToTray"; // HideToTray | ExitApp
    public string GlossaryFileName { get; set; } = "glossary.xlsx";

    // Updates (GitHub Releases)
    public bool AutoCheckUpdates { get; set; } = true;
    public string UpdateGitHubRepo { get; set; } = string.Empty;
}
