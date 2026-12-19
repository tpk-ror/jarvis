namespace Jarvis.Core;

/// <summary>Keys held down with a shortcut, numbered as Windows numbers them.</summary>
[Flags]
public enum Held { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

/// <summary>A key combination that works in every program.</summary>
/// <param name="Held">What is held down with the key.</param>
/// <param name="Key">The key's Windows code.</param>
public readonly record struct Shortcut(Held Held, int Key)
{
    private static readonly Held[] Order = [Held.Ctrl, Held.Alt, Held.Shift, Held.Win];

    private static readonly Dictionary<int, string> Names = new()
    {
        [0x13] = "Pause", [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End", [0x24] = "Home",
        [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down", [0x2D] = "Insert",
    };

    /// <summary>
    /// Whether it can be used: a key with a name, and held keys that keep it from being hit
    /// while typing. Shift alone does not.
    /// </summary>
    public bool IsUsable => NameOf(Key) is not null && (Held & (Held.Ctrl | Held.Alt | Held.Win)) != 0;

    /// <summary>Reads what ToString wrote. Anything that could not be used gives null.</summary>
    public static Shortcut? Parse(string? text)
    {
        var held = Held.None;
        int key = 0;
        foreach (string part in (text ?? "").Split('+', StringSplitOptions.TrimEntries))
        {
            if (Array.Find(Order, h => h.ToString().Equals(part, StringComparison.OrdinalIgnoreCase)) is var found and not Held.None) held |= found;
            else if (key == 0 && KeyOf(part) is { } code) key = code;
            else return null;
        }
        var shortcut = new Shortcut(held, key);
        return shortcut.IsUsable ? shortcut : null;
    }

    public override string ToString()
    {
        Held held = Held;
        return string.Join('+', [.. Order.Where(h => held.HasFlag(h)).Select(h => h.ToString()), NameOf(Key) ?? "?"]);
    }

    private static string? NameOf(int key) => key switch
    {
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)key).ToString(),
        >= 0x70 and <= 0x87 => $"F{key - 0x6F}",
        _ => Names.GetValueOrDefault(key),
    };

    private static int? KeyOf(string name)
    {
        for (int key = 1; key < 0xFF; key++)
            if (name.Equals(NameOf(key), StringComparison.OrdinalIgnoreCase)) return key;
        return null;
    }
}
