using Forms = System.Windows.Forms;

namespace QDeepTranslate.Models;

/// <summary>
/// Represents a single hotkey chord (e.g. Ctrl+Shift+Q) or double-tap sequence (e.g. Ctrl+C+C).
/// </summary>
public sealed record HotkeySpec(
    bool Ctrl,
    bool Alt,
    bool Shift,
    int VirtualKeyCode,
    bool IsDoubleTap = false)
{
    public bool IsValid => VirtualKeyCode > 0;

    public bool MatchesModifiers(bool ctrl, bool alt, bool shift) =>
        Ctrl == ctrl && Alt == alt && Shift == shift;

    public override string ToString()
    {
        if (!IsValid) return string.Empty;
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        var keyName = FormatKeyName(VirtualKeyCode);
        parts.Add(keyName);
        if (IsDoubleTap) parts.Add(keyName);
        return string.Join("+", parts);
    }

    public static bool TryParse(string? text, out HotkeySpec spec)
    {
        spec = new HotkeySpec(false, false, false, 0, false);
        if (string.IsNullOrWhiteSpace(text)) return false;

        var tokens = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0) return false;

        bool ctrl = false, alt = false, shift = false;
        var keys = new List<int>();

        foreach (var raw in tokens)
        {
            var token = raw.ToUpperInvariant();
            switch (token)
            {
                case "CTRL":
                case "CONTROL":
                    ctrl = true;
                    break;
                case "ALT":
                case "MENU":
                    alt = true;
                    break;
                case "SHIFT":
                    shift = true;
                    break;
                default:
                    if (!TryParseVirtualKey(raw, out int vk))
                        return false;
                    keys.Add(vk);
                    break;
            }
        }

        if (keys.Count == 1)
        {
            spec = new HotkeySpec(ctrl, alt, shift, keys[0], IsDoubleTap: false);
            return true;
        }

        if (keys.Count == 2 && keys[0] == keys[1])
        {
            spec = new HotkeySpec(ctrl, alt, shift, keys[0], IsDoubleTap: true);
            return true;
        }

        return false;
    }

    public static string FormatKeyName(int vk)
    {
        if (vk >= (int)Forms.Keys.A && vk <= (int)Forms.Keys.Z)
            return ((char)vk).ToString();
        if (vk >= (int)Forms.Keys.D0 && vk <= (int)Forms.Keys.D9)
            return ((char)vk).ToString();
        return ((Forms.Keys)vk).ToString();
    }

    private static bool TryParseVirtualKey(string raw, out int vk)
    {
        vk = 0;
        var upper = raw.Trim().ToUpperInvariant();
        if (upper.Length == 1 && upper[0] >= 'A' && upper[0] <= 'Z')
        {
            vk = upper[0];
            return true;
        }
        if (upper.Length == 1 && upper[0] >= '0' && upper[0] <= '9')
        {
            vk = upper[0];
            return true;
        }
        if (Enum.TryParse<Forms.Keys>(raw.Trim(), ignoreCase: true, out var keyEnum) && keyEnum != Forms.Keys.None)
        {
            vk = (int)keyEnum;
            return true;
        }
        return false;
    }
}
