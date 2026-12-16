using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using QDeepTranslate.Models;

namespace QDeepTranslate.Native;

public sealed class GlobalHookService : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Win32Api.LowLevelHookProc _keyboardProc;
    private readonly Win32Api.LowLevelHookProc _mouseProc;

    private IntPtr _keyboardHookId = IntPtr.Zero;
    private IntPtr _mouseHookId = IntPtr.Zero;

    private HotkeySpec _doubleTapSpec = new(true, false, false, 0x43, true);
    private HotkeySpec _translateSpec = new(true, false, false, 0x51, false);
    private HotkeySpec _replaceSpec = new(true, false, true, 0x51, false);
    private HotkeySpec _ocrSpec = new(false, true, false, 0x51, false);
    private HotkeySpec _rewriteSpec = new(false, true, false, 0x57, false);
    private bool _enableDoubleTap = true;
    private int _doubleTapThresholdMs = 150;
    private bool _enableMouseSelectionIcon = true;
    private HashSet<string> _excludedProcesses = new(StringComparer.OrdinalIgnoreCase);

    // Keyboard double-tap state
    private bool _doubleTapKeyCurrentlyDown;
    private long _lastDoubleTapTickMs;

    // Mouse selection state
    private bool _leftButtonDown;
    private Win32Api.POINT _mouseDownPoint;
    private long _lastClickUpTickMs;
    private Win32Api.POINT _lastClickUpPoint;

    private readonly int _ownProcessId = Environment.ProcessId;
    private readonly Dictionary<uint, (string Name, long ExpireTick)> _processNameCache = new();

    public static IntPtr OwnInjectedInputTag => Win32Api.OwnInjectedInputTag;

    public static bool ShouldProcessKeyboardInput(uint flags, IntPtr extraInfo) =>
        extraInfo != Win32Api.OwnInjectedInputTag;

    public static bool ShouldProcessMouseInput(uint flags, IntPtr extraInfo) =>
        extraInfo != Win32Api.OwnInjectedInputTag;

    public bool SuspendHotkeys { get; set; }

    public event EventHandler? DoubleTapTriggered;
    public event EventHandler? TranslateHotkeyTriggered;
    public event EventHandler? ReplaceHotkeyTriggered;
    public event EventHandler? OcrHotkeyTriggered;
    public event EventHandler? RewriteHotkeyTriggered;
    public event EventHandler<PhysicalPoint>? MouseTextSelected;
    public event EventHandler<PhysicalPoint>? MouseActivityOutside;

    public GlobalHookService(Dispatcher dispatcher, AppSettings settings)
    {
        _dispatcher = dispatcher;
        _keyboardProc = KeyboardHookCallback;
        _mouseProc = MouseHookCallback;
        UpdateSettings(settings);
    }

    public void UpdateSettings(AppSettings settings)
    {
        _enableDoubleTap = settings.EnableDoubleCtrlC;
        _doubleTapThresholdMs = Math.Clamp(settings.DoubleCtrlCThresholdMs, 150, 1200);
        _enableMouseSelectionIcon = settings.EnableMouseSelectionIcon;

        HotkeySpec.TryParse(settings.DoubleTapHotkey, out _doubleTapSpec);
        if (!_doubleTapSpec.IsValid)
            HotkeySpec.TryParse("Ctrl+C+C", out _doubleTapSpec);

        HotkeySpec.TryParse(settings.TranslateHotkey, out _translateSpec);
        HotkeySpec.TryParse(settings.ReplaceHotkey, out _replaceSpec);
        HotkeySpec.TryParse(settings.OcrHotkey, out _ocrSpec);
        HotkeySpec.TryParse(settings.RewriteHotkey, out _rewriteSpec);

        _excludedProcesses = new HashSet<string>(
            settings.ExcludedProcesses.Select(p => p.Trim()).Where(p => p.Length > 0),
            StringComparer.OrdinalIgnoreCase);
    }

    public void Start()
    {
        if (_keyboardHookId != IntPtr.Zero) return;
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        IntPtr hMod = Win32Api.GetModuleHandle(curModule?.ModuleName);

        _keyboardHookId = Win32Api.SetWindowsHookEx(Win32Api.WH_KEYBOARD_LL, _keyboardProc, hMod, 0);
        _mouseHookId = Win32Api.SetWindowsHookEx(Win32Api.WH_MOUSE_LL, _mouseProc, hMod, 0);
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var kb = Marshal.PtrToStructure<Win32Api.KBDLLHOOKSTRUCT>(lParam);
            if (ShouldProcessKeyboardInput(kb.flags, kb.dwExtraInfo))
            {
                int msg = wParam.ToInt32();
                int vk = (int)kb.vkCode;
                bool isKeyDown = msg == Win32Api.WM_KEYDOWN || msg == Win32Api.WM_SYSKEYDOWN;
                bool isKeyUp = msg == Win32Api.WM_KEYUP || msg == Win32Api.WM_SYSKEYUP;

                bool ctrl = Win32Api.IsKeyPressed(Win32Api.VK_CONTROL);
                bool alt = Win32Api.IsKeyPressed(Win32Api.VK_MENU);
                bool shift = Win32Api.IsKeyPressed(Win32Api.VK_SHIFT);

                // Track release for double-tap key so holding key down doesn't auto-repeat trigger
                if (isKeyUp && _doubleTapSpec.IsValid && vk == _doubleTapSpec.VirtualKeyCode)
                {
                    _doubleTapKeyCurrentlyDown = false;
                }

                if (isKeyDown)
                {
                    // 1. Primary double-tap trigger (default Ctrl+C+C)
                    if (_enableDoubleTap && _doubleTapSpec.IsValid && vk == _doubleTapSpec.VirtualKeyCode)
                    {
                        if (_doubleTapSpec.MatchesModifiers(ctrl, alt, shift))
                        {
                            if (!_doubleTapKeyCurrentlyDown)
                            {
                                _doubleTapKeyCurrentlyDown = true;
                                long now = Environment.TickCount64;
                                if (now - _lastDoubleTapTickMs <= _doubleTapThresholdMs)
                                {
                                    _lastDoubleTapTickMs = 0;
                                    if (!IsForegroundProcessExcluded())
                                        _dispatcher.BeginInvoke(() => DoubleTapTriggered?.Invoke(this, EventArgs.Empty));
                                }
                                else
                                {
                                    _lastDoubleTapTickMs = now;
                                }
                            }
                        }
                        else
                        {
                            _lastDoubleTapTickMs = 0;
                        }
                    }
                    else if (!IsModifierKey(vk))
                    {
                        _lastDoubleTapTickMs = 0;
                    }

                    // 2. Standard customizable hotkeys (suspended while recording hotkeys in Settings)
                    if (!SuspendHotkeys)
                    {
                        if (_ocrSpec.IsValid && vk == _ocrSpec.VirtualKeyCode && _ocrSpec.MatchesModifiers(ctrl, alt, shift))
                        {
                            _dispatcher.BeginInvoke(() => OcrHotkeyTriggered?.Invoke(this, EventArgs.Empty));
                            return new IntPtr(1);
                        }

                        if (_rewriteSpec.IsValid && vk == _rewriteSpec.VirtualKeyCode && _rewriteSpec.MatchesModifiers(ctrl, alt, shift))
                        {
                            // Explicit hotkeys work in every app (incl. Excel); the exclusion list only
                            // silences the passive triggers (floating icon, double Ctrl+C).
                            _dispatcher.BeginInvoke(() => RewriteHotkeyTriggered?.Invoke(this, EventArgs.Empty));
                            return new IntPtr(1);
                        }

                        if (_replaceSpec.IsValid && vk == _replaceSpec.VirtualKeyCode && _replaceSpec.MatchesModifiers(ctrl, alt, shift))
                        {
                            // Explicit hotkeys work in every app (incl. Excel); the exclusion list only
                            // silences the passive triggers (floating icon, double Ctrl+C).
                            _dispatcher.BeginInvoke(() => ReplaceHotkeyTriggered?.Invoke(this, EventArgs.Empty));
                            return new IntPtr(1);
                        }

                        if (_translateSpec.IsValid && vk == _translateSpec.VirtualKeyCode && _translateSpec.MatchesModifiers(ctrl, alt, shift))
                        {
                            // Explicit hotkeys work in every app (incl. Excel); the exclusion list only
                            // silences the passive triggers (floating icon, double Ctrl+C).
                            _dispatcher.BeginInvoke(() => TranslateHotkeyTriggered?.Invoke(this, EventArgs.Empty));
                            return new IntPtr(1);
                        }
                    }
                }
            }
        }

        return Win32Api.CallNextHookEx(_keyboardHookId, nCode, wParam, lParam);
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var ms = Marshal.PtrToStructure<Win32Api.MSLLHOOKSTRUCT>(lParam);
            if (ShouldProcessMouseInput(ms.flags, ms.dwExtraInfo))
            {
                int msg = wParam.ToInt32();
                if (msg == Win32Api.WM_LBUTTONDOWN)
                {
                    _leftButtonDown = true;
                    _mouseDownPoint = ms.pt;
                    var pt = new PhysicalPoint(ms.pt.X, ms.pt.Y);
                    _dispatcher.BeginInvoke(() => MouseActivityOutside?.Invoke(this, pt));
                }
                else if (msg == Win32Api.WM_LBUTTONUP && _leftButtonDown)
                {
                    _leftButtonDown = false;
                    if (_enableMouseSelectionIcon)
                    {
                        int dx = Math.Abs(ms.pt.X - _mouseDownPoint.X);
                        int dy = Math.Abs(ms.pt.Y - _mouseDownPoint.Y);
                        bool isDragSelection = dx >= 8 || dy >= 4;

                        long now = Environment.TickCount64;
                        uint dblTime = Win32Api.GetDoubleClickTime();
                        bool isDoubleClick = (now - _lastClickUpTickMs) <= dblTime &&
                                             Math.Abs(ms.pt.X - _lastClickUpPoint.X) <= 5 &&
                                             Math.Abs(ms.pt.Y - _lastClickUpPoint.Y) <= 5;

                        _lastClickUpTickMs = now;
                        _lastClickUpPoint = ms.pt;

                        if ((isDragSelection || isDoubleClick) && !IsForegroundProcessExcludedOrSelf())
                        {
                            var pt = new PhysicalPoint(ms.pt.X, ms.pt.Y);
                            _dispatcher.BeginInvoke(() => MouseTextSelected?.Invoke(this, pt));
                        }
                    }
                }
                else if (msg == Win32Api.WM_RBUTTONDOWN || msg == Win32Api.WM_MOUSEWHEEL)
                {
                    var pt = new PhysicalPoint(ms.pt.X, ms.pt.Y);
                    _dispatcher.BeginInvoke(() => MouseActivityOutside?.Invoke(this, pt));
                }
            }
        }

        return Win32Api.CallNextHookEx(_mouseHookId, nCode, wParam, lParam);
    }

    private static bool IsModifierKey(int vk) =>
        vk is Win32Api.VK_CONTROL or Win32Api.VK_LCONTROL or Win32Api.VK_RCONTROL
            or Win32Api.VK_SHIFT or Win32Api.VK_LSHIFT or Win32Api.VK_RSHIFT
            or Win32Api.VK_MENU or Win32Api.VK_LMENU or Win32Api.VK_RMENU;

    private bool IsForegroundProcessExcluded()
    {
        if (SuspendHotkeys) return true;
        if (_excludedProcesses.Count == 0) return false;
        try
        {
            var hwnd = Win32Api.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return false;
            Win32Api.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || (int)pid == _ownProcessId) return false;
            return _excludedProcesses.Contains(ResolveProcessNameFast(pid));
        }
        catch
        {
            return false;
        }
    }

    private bool IsForegroundProcessExcludedOrSelf()
    {
        try
        {
            var hwnd = Win32Api.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return false;
            Win32Api.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || (int)pid == _ownProcessId) return true;
            if (_excludedProcesses.Count == 0) return false;
            return _excludedProcesses.Contains(ResolveProcessNameFast(pid));
        }
        catch
        {
            return false;
        }
    }

    private string ResolveProcessNameFast(uint pid)
    {
        long now = Environment.TickCount64;
        if (_processNameCache.TryGetValue(pid, out var cached) && now < cached.ExpireTick)
            return cached.Name;

        using var proc = Process.GetProcessById((int)pid);
        string name = proc.ProcessName;
        if (_processNameCache.Count > 128) _processNameCache.Clear();
        _processNameCache[pid] = (name, now + 10_000);
        return name;
    }

    public void Dispose()
    {
        if (_keyboardHookId != IntPtr.Zero)
        {
            Win32Api.UnhookWindowsHookEx(_keyboardHookId);
            _keyboardHookId = IntPtr.Zero;
        }
        if (_mouseHookId != IntPtr.Zero)
        {
            Win32Api.UnhookWindowsHookEx(_mouseHookId);
            _mouseHookId = IntPtr.Zero;
        }
    }
}
