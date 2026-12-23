using System.Text.Json.Serialization;
using System.Windows.Input;

namespace MonitorSwitch.Core;

[Flags]
internal enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>
/// 快捷键的 JSON 持久化形式，例如 { "modifiers": ["Win"], "key": "Right" }。
/// </summary>
internal sealed class HotkeyConfig
{
    [JsonPropertyName("modifiers")]
    public List<string> Modifiers { get; set; } = new();

    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;
}

/// <summary>
/// 一个快捷键绑定：修饰键集合 + 主键。
/// </summary>
internal sealed record HotkeyBinding(HotkeyModifiers Modifiers, Key Key)
{
    internal static readonly HotkeyBinding DefaultNext = new(HotkeyModifiers.Win, Key.Right);

    internal static readonly HotkeyBinding DefaultPrev = new(HotkeyModifiers.Win, Key.Left);

    private static readonly HashSet<Key> ModifierKeys = new()
    {
        Key.LeftCtrl,
        Key.RightCtrl,
        Key.LeftAlt,
        Key.RightAlt,
        Key.LeftShift,
        Key.RightShift,
        Key.LWin,
        Key.RWin,
        Key.System,
        Key.None,
    };

    /// <summary>主键对应的虚拟键码，用于键盘钩子匹配。</summary>
    internal int VirtualKey => KeyInterop.VirtualKeyFromKey(Key);

    internal bool IsValid => Modifiers != HotkeyModifiers.None && !ModifierKeys.Contains(Key);

    internal string DisplayName
    {
        get
        {
            var parts = new List<string>(4);

            if ((Modifiers & HotkeyModifiers.Control) != 0)
            {
                parts.Add("Ctrl");
            }

            if ((Modifiers & HotkeyModifiers.Alt) != 0)
            {
                parts.Add("Alt");
            }

            if ((Modifiers & HotkeyModifiers.Shift) != 0)
            {
                parts.Add("Shift");
            }

            if ((Modifiers & HotkeyModifiers.Win) != 0)
            {
                parts.Add("Win");
            }

            parts.Add(FriendlyKeyName(Key));
            return string.Join(" + ", parts);
        }
    }

    internal static bool TryFromConfig(HotkeyConfig? config, out HotkeyBinding? binding)
    {
        binding = null;

        if (config is null || config.Modifiers is null || string.IsNullOrWhiteSpace(config.Key))
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        foreach (string name in config.Modifiers)
        {
            if (!Enum.TryParse(name, ignoreCase: true, out HotkeyModifiers parsed) || parsed == HotkeyModifiers.None)
            {
                return false;
            }

            modifiers |= parsed;
        }

        if (!Enum.TryParse(config.Key, ignoreCase: true, out Key key))
        {
            return false;
        }

        var result = new HotkeyBinding(modifiers, key);
        if (!result.IsValid)
        {
            return false;
        }

        binding = result;
        return true;
    }

    internal HotkeyConfig ToConfig()
    {
        var modifiers = new List<string>(4);

        if ((Modifiers & HotkeyModifiers.Control) != 0)
        {
            modifiers.Add(nameof(HotkeyModifiers.Control));
        }

        if ((Modifiers & HotkeyModifiers.Alt) != 0)
        {
            modifiers.Add(nameof(HotkeyModifiers.Alt));
        }

        if ((Modifiers & HotkeyModifiers.Shift) != 0)
        {
            modifiers.Add(nameof(HotkeyModifiers.Shift));
        }

        if ((Modifiers & HotkeyModifiers.Win) != 0)
        {
            modifiers.Add(nameof(HotkeyModifiers.Win));
        }

        return new HotkeyConfig { Modifiers = modifiers, Key = Key.ToString() };
    }

    private static string FriendlyKeyName(Key key) => key switch
    {
        Key.Left => "←",
        Key.Right => "→",
        Key.Up => "↑",
        Key.Down => "↓",
        Key.Prior => "PageUp",
        Key.Next => "PageDown",
        Key.Escape => "Esc",
        _ => key.ToString(),
    };
}
