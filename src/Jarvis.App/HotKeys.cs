using System.Runtime.InteropServices;
using System.Windows.Interop;
using Jarvis.Core;

namespace Jarvis.App;

/// <summary>What a shortcut does.</summary>
public enum HotKeyAction { Show = 1, Talk = 2, Mute = 3, Hold = 4 }

/// <summary>The shortcuts that work whatever program is in front.</summary>
public sealed class HotKeys : IDisposable
{
    private const int Pressed = 0x0312, MessageOnly = -3;
    private const uint NoRepeat = 0x4000;
    private const int Shift = 0x10, Ctrl = 0x11, Alt = 0x12, LeftWin = 0x5B, RightWin = 0x5C;

    // Without a style of its own it would count as visible, and take the keyboard when Jarvis starts.
    private readonly HwndSource _window = new(new HwndSourceParameters("Jarvis hotkey") { ParentWindow = MessageOnly, WindowStyle = 0 });
    private readonly Dictionary<HotKeyAction, Shortcut> _active = [];
    private readonly Action<HotKeyAction> _onPressed;

    public HotKeys(Action<HotKeyAction> onPressed)
    {
        _onPressed = onPressed;
        _window.AddHook(OnMessage);
    }

    /// <summary>The shortcut that works for an action now, or null.</summary>
    public Shortcut? this[HotKeyAction action] => _active.TryGetValue(action, out Shortcut shortcut) ? shortcut : null;

    /// <summary>Changes an action's shortcut, or turns it off with null. Returns false if another program has it.</summary>
    public bool Set(HotKeyAction action, Shortcut? shortcut)
    {
        if (_active.Remove(action)) UnregisterHotKey(_window.Handle, (int)action);
        if (shortcut is not { } wanted) return true;
        if (!RegisterHotKey(_window.Handle, (int)action, (uint)wanted.Held | NoRepeat, (uint)wanted.Key)) return false;
        _active[action] = wanted;
        return true;
    }

    /// <summary>Whether every key of a shortcut is down now, whichever program has the keyboard.</summary>
    public static bool IsDown(Shortcut shortcut) =>
        IsDown(shortcut.Key)
        && (!shortcut.Held.HasFlag(Held.Ctrl) || IsDown(Ctrl))
        && (!shortcut.Held.HasFlag(Held.Alt) || IsDown(Alt))
        && (!shortcut.Held.HasFlag(Held.Shift) || IsDown(Shift))
        && (!shortcut.Held.HasFlag(Held.Win) || IsDown(LeftWin) || IsDown(RightWin));

    private static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == Pressed && Enum.IsDefined((HotKeyAction)wParam))
        {
            handled = true;
            _onPressed((HotKeyAction)wParam);
        }
        return 0;
    }

    public void Dispose()
    {
        foreach (HotKeyAction action in _active.Keys.ToList()) Set(action, null);
        _window.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
}
