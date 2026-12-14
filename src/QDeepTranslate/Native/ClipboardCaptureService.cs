using System.Runtime.InteropServices;
using System.Windows;
using Wpf = System.Windows;

namespace QDeepTranslate.Native;

public sealed class ClipboardCaptureService
{
    private const ushort VkC = 0x43;
    private const ushort VkV = 0x56;

    /// <summary>
    /// Reads the current clipboard text directly (ideal for Ctrl+C+C where the OS/app already copied).
    /// </summary>
    public async Task<string?> ReadCurrentClipboardTextAsync(int initialWaitMs = 35)
    {
        if (initialWaitMs > 0)
            await Task.Delay(initialWaitMs);

        return await RunOnStaRetryAsync(() =>
            Wpf.Clipboard.ContainsText() ? Wpf.Clipboard.GetText() : null);
    }

    /// <summary>
    /// Captures selected text from the active application via Ctrl+C, then restores previous clipboard text.
    /// </summary>
    public async Task<string?> CaptureSelectionAsync()
    {
        string? backupText = await RunOnStaRetryAsync(() =>
            Wpf.Clipboard.ContainsText() ? Wpf.Clipboard.GetText() : null);

        uint seqBefore = Win32Api.GetClipboardSequenceNumber();

        SendCtrlKeyCombo(VkC);

        // Wait for clipboard sequence number to advance (up to 220ms)
        for (int i = 0; i < 15; i++)
        {
            await Task.Delay(15);
            if (Win32Api.GetClipboardSequenceNumber() != seqBefore)
                break;
        }

        string? captured = await RunOnStaRetryAsync(() =>
            Wpf.Clipboard.ContainsText() ? Wpf.Clipboard.GetText() : null);

        // Restore previous clipboard if we captured something new
        if (backupText != null && Win32Api.GetClipboardSequenceNumber() != seqBefore)
        {
            _ = RestoreClipboardLaterAsync(backupText);
        }

        return string.IsNullOrWhiteSpace(captured) ? null : captured;
    }

    /// <summary>
    /// Replaces currently selected text in the active application with translatedText via Ctrl+V.
    /// </summary>
    public async Task<bool> ReplaceSelectionAsync(string translatedText)
    {
        if (string.IsNullOrEmpty(translatedText)) return false;

        string? backupText = await RunOnStaRetryAsync(() =>
            Wpf.Clipboard.ContainsText() ? Wpf.Clipboard.GetText() : null);

        bool copied = await SetClipboardTextAsync(translatedText);
        if (!copied) return false;

        await Task.Delay(25);
        SendCtrlKeyCombo(VkV);
        await Task.Delay(120);

        if (backupText != null)
            _ = RestoreClipboardLaterAsync(backupText);

        return true;
    }

    public async Task<bool> SetClipboardTextAsync(string text)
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

    private async Task RestoreClipboardLaterAsync(string previousText)
    {
        await Task.Delay(200);
        await SetClipboardTextAsync(previousText);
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
                    dwFlags = keyUp ? Win32Api.KEYEVENTF_KEYUP : 0
                }
            }
        };
    }
}
