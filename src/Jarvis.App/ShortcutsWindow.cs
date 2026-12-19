using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Jarvis.Core;

namespace Jarvis.App;

/// <summary>Lets you choose the shortcuts. Each choice works and is saved at once.</summary>
public sealed class ShortcutsWindow : Window
{
    private static readonly (HotKeyAction Action, string Name)[] Rows =
    [
        (HotKeyAction.Talk, "Talk to Claude"),
        (HotKeyAction.Mute, "Mute or unmute on a call"),
        (HotKeyAction.Hold, "Hold to talk on a call, muted otherwise"),
        (HotKeyAction.Show, "Show or hide the rings"),
    ];

    private readonly Settings _settings;
    private readonly HotKeys _hotKeys;
    private readonly Dictionary<HotKeyAction, Button> _buttons = [];
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0), MinHeight = 34 };
    private HotKeyAction? _choosing;

    public ShortcutsWindow(Settings settings, HotKeys hotKeys)
    {
        (_settings, _hotKeys) = (settings, hotKeys);
        Title = "Jarvis's shortcuts";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var rows = new StackPanel { Margin = new Thickness(20) };
        rows.Children.Add(new TextBlock
        {
            Text = "Click a shortcut, then press the keys you want. They work in every program.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
        });
        foreach ((HotKeyAction action, string name) in Rows)
        {
            var choose = new Button { Width = 170, Padding = new Thickness(8, 6, 8, 6) };
            var off = new Button { Content = "Off", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(6, 0, 0, 0) };
            choose.Click += (_, _) => Choose(action);
            off.Click += (_, _) => TurnOff(action, name);
            _buttons[action] = choose;

            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(off, Dock.Right);
            DockPanel.SetDock(choose, Dock.Right);
            row.Children.Add(off);
            row.Children.Add(choose);
            row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            rows.Children.Add(row);
        }
        rows.Children.Add(_status);
        Content = rows;

        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => Stop("");
        Closed += (_, _) => Stop("");
        ShowAll();
    }

    /// <summary>Puts the saved shortcuts to work and returns those that another program has.</summary>
    public static List<Shortcut> Apply(Settings settings, HotKeys hotKeys)
    {
        var taken = new List<Shortcut>();
        foreach ((HotKeyAction action, _) in Rows)
            if (Shortcut.Parse(settings.KeysFor(action)) is { } shortcut && !hotKeys.Set(action, shortcut)) taken.Add(shortcut);
        return taken;
    }

    private void Choose(HotKeyAction action)
    {
        Stop("");
        // While you choose, the old shortcuts must reach this window instead of doing something.
        foreach ((HotKeyAction each, _) in Rows) _hotKeys.Set(each, null);
        _choosing = action;
        _buttons[action].Content = "Press the keys…";
        _status.Text = "Use Ctrl, Alt or the Windows key together with a letter, digit or function key. Esc keeps the old one.";
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_choosing is not { } action) return;
        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        if (key == Key.Escape)
        {
            Stop("");
            return;
        }

        // WPF numbers the held keys as Windows does.
        var wanted = new Shortcut((Held)(int)Keyboard.Modifiers, KeyInterop.VirtualKeyFromKey(key));
        if (!wanted.IsUsable)
        {
            _status.Text = "That cannot be used. Press Ctrl, Alt or the Windows key together with a letter, digit or function key.";
            return;
        }
        foreach ((HotKeyAction other, string name) in Rows)
            if (other != action && Shortcut.Parse(_settings.KeysFor(other)) == wanted)
            {
                _status.Text = $"{wanted} is already used for \"{name}\". Press something else.";
                return;
            }
        if (!_hotKeys.Set(action, wanted))
        {
            _status.Text = $"Another program already uses {wanted}. Press something else.";
            return;
        }
        _settings.SetKeys(action, wanted.ToString());
        _settings.Save();
        Stop($"{wanted} is set.");
    }

    private void TurnOff(HotKeyAction action, string name)
    {
        Stop("");
        _hotKeys.Set(action, null);
        _settings.SetKeys(action, "");
        _settings.Save();
        ShowAll();
        _status.Text = $"\"{name}\" has no shortcut now.";
    }

    private void Stop(string status)
    {
        if (_choosing is null) return;
        _choosing = null;
        Apply(_settings, _hotKeys);
        ShowAll();
        _status.Text = status;
    }

    private void ShowAll()
    {
        foreach ((HotKeyAction action, _) in Rows)
            _buttons[action].Content = Shortcut.Parse(_settings.KeysFor(action)) is not { } shortcut ? "Off"
                : _hotKeys[action] is null ? $"{shortcut} (in use elsewhere)"
                : shortcut.ToString();
    }
}
