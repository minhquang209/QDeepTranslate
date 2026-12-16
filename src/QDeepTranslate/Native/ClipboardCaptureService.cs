using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Wpf = System.Windows;

namespace QDeepTranslate.Native;

public sealed class ClipboardCaptureService
{
    private const ushort VkC = 0x43;
    private const ushort VkV = 0x56;

    private CancellationTokenSource? _restoreCts;

    private sealed class ClipboardSnapshot
    {
        public string? UnicodeText { get; init; }
        public string? Rtf { get; init; }
        public string? Html { get; init; }
        public StringCollection? FileDropList { get; init; }
        public BitmapSource? Image { get; init; }

        public bool HasContent =>
            UnicodeText != null ||
            Rtf != null ||
            Html != null ||
            (FileDropList != null && FileDropList.Count > 0) ||
            Image != null;
    }

    /// <summary>
    /// Reads the current clipboard text directly (ideal for Ctrl+C+C where the OS/app already copied).
    /// </summary>
    /// <summary>True when the text last read/captured was copied from spreadsheet cells (Excel).</summary>
    public bool LastCaptureWasSpreadsheet { get; private set; }

    /// <summary>HTML that came with the last spreadsheet copy (holds merged-cell colspan/rowspan for web sheets).</summary>
    public string? LastCapturedHtml { get; private set; }

    private static string? ReadClipboardHtml()
    {
        try
        {
            return Wpf.Clipboard.ContainsData(Wpf.DataFormats.Html)
                ? Wpf.Clipboard.GetData(Wpf.DataFormats.Html) as string
                : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool ClipboardHasSpreadsheetCells(string? html)
    {
        try
        {
            if (Wpf.Clipboard.ContainsData("XML Spreadsheet") ||
                Wpf.Clipboard.ContainsData("Biff12") ||
                Wpf.Clipboard.ContainsData("Biff8"))
                return true;

            // Web spreadsheets (Google Sheets, Excel for the web in SharePoint/OneDrive) copy an HTML table
            if (html != null)
            {
                if (QDeepTranslate.Services.SpreadsheetText.LooksLikeSpreadsheetHtml(html))
                    return true;
                // Any table cells copied from a browser (e.g. Excel for the web without a known marker)
                if (html.IndexOf("<td", StringComparison.OrdinalIgnoreCase) >= 0 && IsBrowserForeground())
                    return true;
            }
        }
        catch
        {
        }
        return false;
    }

    private static readonly HashSet<string> BrowserProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "browser" /* Cốc Cốc */, "coccoc", "iexplore"
    };

    private static bool IsBrowserForeground()
    {
        try
        {
            var hwnd = Win32Api.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return false;
            Win32Api.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return false;
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return BrowserProcesses.Contains(p.ProcessName);
        }
        catch
        {
            return false;
        }
    }

    public async Task<string?> ReadCurrentClipboardTextAsync(int initialWaitMs = 35)
    {
        if (initialWaitMs > 0)
            await Task.Delay(initialWaitMs);

        LastCaptureWasSpreadsheet = false;
        LastCapturedHtml = null;
        return await RunOnStaRetryAsync(() =>
        {
            LastCapturedHtml = ReadClipboardHtml();
            LastCaptureWasSpreadsheet = ClipboardHasSpreadsheetCells(LastCapturedHtml);
            if (!LastCaptureWasSpreadsheet) LastCapturedHtml = null;
            return Wpf.Clipboard.ContainsText() ? Wpf.Clipboard.GetText() : null;
        });
    }

    /// <summary>
    /// Captures selected text from the active application via Ctrl+C, then restores previous clipboard contents safely.
    /// Returns null when nothing is selected (clipboard sequence unchanged).
    /// </summary>
    public async Task<string?> CaptureSelectionAsync()
    {
        CancelPendingRestore();
        var backup = await CaptureSnapshotAsync();

        uint seqBefore = Win32Api.GetClipboardSequenceNumber();
        SendCtrlKeyCombo(VkC);

        // Wait for clipboard sequence number to advance (up to 225ms)
        bool seqChanged = false;
        for (int i = 0; i < 15; i++)
        {
            await Task.Delay(15);
            if (Win32Api.GetClipboardSequenceNumber() != seqBefore)
            {
                seqChanged = true;
                break;
            }
        }

        LastCaptureWasSpreadsheet = false;
        LastCapturedHtml = null;
        if (!seqChanged)
            return null;

        string? captured = await RunOnStaRetryAsync(() =>
        {
            LastCapturedHtml = ReadClipboardHtml();
            LastCaptureWasSpreadsheet = ClipboardHasSpreadsheetCells(LastCapturedHtml);
            if (!LastCaptureWasSpreadsheet) LastCapturedHtml = null;
            return Wpf.Clipboard.ContainsText() ? Wpf.Clipboard.GetText() : null;
        });

        if (backup != null && backup.HasContent)
        {
            ScheduleRestoreSnapshot(backup);
        }

        return string.IsNullOrWhiteSpace(captured) ? null : captured;
    }

    /// <summary>
    /// Replaces currently selected text in the active application with translatedText via Ctrl+V.
    /// </summary>
    public async Task<bool> ReplaceSelectionAsync(string translatedText)
    {
        if (string.IsNullOrEmpty(translatedText)) return false;

        CancelPendingRestore();
        var backup = await CaptureSnapshotAsync();

        bool copied = await SetClipboardTextInternalAsync(translatedText);
        if (!copied) return false;

        await Task.Delay(35);
        SendCtrlKeyCombo(VkV);
        await Task.Delay(140);

        if (backup != null && backup.HasContent)
            ScheduleRestoreSnapshot(backup);

        return true;
    }

    public async Task<bool> SetClipboardTextAsync(string text)
    {
        CancelPendingRestore();
        return await SetClipboardTextInternalAsync(text);
    }

    /// <summary>Puts plain text plus an HTML version (CF_HTML) on the clipboard — used for spreadsheet cells.</summary>
    public async Task<bool> SetClipboardTextAndHtmlAsync(string text, string cfHtml)
    {
        CancelPendingRestore();
        return await SetClipboardTextAndHtmlInternalAsync(text, cfHtml);
    }

    /// <summary>Replaces the selection with text + HTML (spreadsheets read the HTML table, keeping line breaks in cells).</summary>
    public async Task<bool> ReplaceSelectionAsync(string text, string? cfHtml)
    {
        if (string.IsNullOrEmpty(cfHtml)) return await ReplaceSelectionAsync(text);
        if (string.IsNullOrEmpty(text)) return false;

        CancelPendingRestore();
        var backup = await CaptureSnapshotAsync();

        bool copied = await SetClipboardTextAndHtmlInternalAsync(text, cfHtml);
        if (!copied) return false;

        await Task.Delay(35);
        SendCtrlKeyCombo(VkV);
        await Task.Delay(400); // web apps read the clipboard asynchronously — give them time before restoring

        if (backup != null && backup.HasContent)
            ScheduleRestoreSnapshot(backup);

        return true;
    }

    private static async Task<bool> SetClipboardTextAndHtmlInternalAsync(string text, string cfHtml)
    {
        for (int i = 0; i < 6; i++)
        {
            try
            {
                var data = new Wpf.DataObject();
                data.SetData(Wpf.DataFormats.UnicodeText, text);
                data.SetData(Wpf.DataFormats.Text, text);
                data.SetData(Wpf.DataFormats.Html, cfHtml);
                Wpf.Clipboard.SetDataObject(data, true);
                return true;
            }
            catch (COMException)
            {
                await Task.Delay(25);
            }
        }
        return false;
    }

    private void CancelPendingRestore()
    {
        try
        {
            _restoreCts?.Cancel();
            _restoreCts?.Dispose();
        }
        catch { }
        _restoreCts = null;
    }

    private void ScheduleRestoreSnapshot(ClipboardSnapshot snapshot)
    {
        CancelPendingRestore();
        var cts = new CancellationTokenSource();
        _restoreCts = cts;
        _ = RestoreSnapshotLaterAsync(snapshot, cts.Token);
    }

    private static async Task<bool> SetClipboardTextInternalAsync(string text)
    {
        for (int i = 0; i < 6; i++)
        {
            try
            {
                Wpf.Clipboard.SetText(text);
                return true;
            }
            catch (COMException)
            {
                await Task.Delay(25);
            }
        }
        return false;
    }

    private async Task RestoreSnapshotLaterAsync(ClipboardSnapshot snapshot, CancellationToken ct)
    {
        try
        {
            await Task.Delay(260, ct);
            if (ct.IsCancellationRequested) return;

            for (int i = 0; i < 6; i++)
            {
                if (ct.IsCancellationRequested) return;
                try
                {
                    if (snapshot.FileDropList is { Count: > 0 } && snapshot.UnicodeText == null && snapshot.Image == null)
                    {
                        Wpf.Clipboard.SetFileDropList(snapshot.FileDropList);
                        return;
                    }

                    if (snapshot.Image != null && snapshot.UnicodeText == null && snapshot.FileDropList == null)
                    {
                        Wpf.Clipboard.SetImage(snapshot.Image);
                        return;
                    }

                    var data = new Wpf.DataObject();
                    if (snapshot.UnicodeText != null)
                        data.SetData(Wpf.DataFormats.UnicodeText, snapshot.UnicodeText);
                    if (snapshot.Rtf != null)
                        data.SetData(Wpf.DataFormats.Rtf, snapshot.Rtf);
                    if (snapshot.Html != null)
                        data.SetData(Wpf.DataFormats.Html, snapshot.Html);
                    if (snapshot.FileDropList is { Count: > 0 })
                        data.SetFileDropList(snapshot.FileDropList);
                    if (snapshot.Image != null)
                        data.SetImage(snapshot.Image);

                    Wpf.Clipboard.SetDataObject(data, true);
                    return;
                }
                catch (COMException)
                {
                    await Task.Delay(30, ct);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled cleanly by newer copy or capture action
        }
        catch
        {
            // Non-fatal clipboard restore guard
        }
    }

    private static async Task<ClipboardSnapshot?> CaptureSnapshotAsync()
    {
        for (int i = 0; i < 5; i++)
        {
            try
            {
                string? unicode = Wpf.Clipboard.ContainsText() ? Wpf.Clipboard.GetText() : null;
                string? rtf = Wpf.Clipboard.ContainsData(Wpf.DataFormats.Rtf)
                    ? Wpf.Clipboard.GetData(Wpf.DataFormats.Rtf) as string
                    : null;
                string? html = Wpf.Clipboard.ContainsData(Wpf.DataFormats.Html)
                    ? Wpf.Clipboard.GetData(Wpf.DataFormats.Html) as string
                    : null;
                StringCollection? files = Wpf.Clipboard.ContainsFileDropList()
                    ? Wpf.Clipboard.GetFileDropList()
                    : null;
                BitmapSource? img = null;
                if (Wpf.Clipboard.ContainsImage())
                {
                    img = Wpf.Clipboard.GetImage();
                    if (img != null && img.CanFreeze) img.Freeze();
                }

                return new ClipboardSnapshot
                {
                    UnicodeText = unicode,
                    Rtf = rtf,
                    Html = html,
                    FileDropList = files,
                    Image = img
                };
            }
            catch (COMException)
            {
                await Task.Delay(20);
            }
            catch
            {
                return null;
            }
        }
        return null;
    }

    private static async Task<string?> RunOnStaRetryAsync(Func<string?> action)
    {
        for (int i = 0; i < 6; i++)
        {
            try
            {
                return action();
            }
            catch (COMException)
            {
                await Task.Delay(25);
            }
        }
        return null;
    }

    private static void SendCtrlKeyCombo(ushort vkKey)
    {
        var inputs = new List<Win32Api.INPUT>();

        // Release Shift and Alt if physically held (e.g. during Ctrl+Shift+Q)
        ReleaseIfPressed(inputs, Win32Api.VK_LSHIFT);
        ReleaseIfPressed(inputs, Win32Api.VK_RSHIFT);
        ReleaseIfPressed(inputs, Win32Api.VK_LMENU);
        ReleaseIfPressed(inputs, Win32Api.VK_RMENU);

        bool ctrlHeld = Win32Api.IsKeyPressed(Win32Api.VK_LCONTROL) || Win32Api.IsKeyPressed(Win32Api.VK_RCONTROL);
        if (!ctrlHeld)
        {
            inputs.Add(CreateKeyInput(Win32Api.VK_LCONTROL, keyUp: false));
        }

        inputs.Add(CreateKeyInput(vkKey, keyUp: false));
        inputs.Add(CreateKeyInput(vkKey, keyUp: true));

        if (!ctrlHeld)
        {
            inputs.Add(CreateKeyInput(Win32Api.VK_LCONTROL, keyUp: true));
        }

        Win32Api.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Win32Api.INPUT>());
    }

    private static void ReleaseIfPressed(List<Win32Api.INPUT> inputs, ushort vk)
    {
        if (Win32Api.IsKeyPressed(vk))
            inputs.Add(CreateKeyInput(vk, keyUp: true));
    }

    private static Win32Api.INPUT CreateKeyInput(ushort vk, bool keyUp)
    {
        return new Win32Api.INPUT
        {
            type = Win32Api.INPUT_KEYBOARD,
            u = new Win32Api.InputUnion
            {
                ki = new Win32Api.KEYBDINPUT
                {
                    wVk = vk,
                    dwFlags = keyUp ? Win32Api.KEYEVENTF_KEYUP : 0,
                    dwExtraInfo = Win32Api.OwnInjectedInputTag
                }
            }
        };
    }
}
