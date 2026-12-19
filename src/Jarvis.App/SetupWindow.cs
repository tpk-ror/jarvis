using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jarvis.Core;
using SkiaSharp.Views.WPF;

namespace Jarvis.App;

/// <summary>The window of the setup program, and of removing Jarvis again.</summary>
public sealed class SetupWindow : Window
{
    private static readonly string Log = Path.Combine(Path.GetTempPath(), "jarvis-setup.log");
    private static readonly SolidColorBrush Night = Fill(14, 20, 28), Cool = Fill(64, 206, 255), Soft = Fill(176, 190, 204);

    private readonly StackPanel _page = new() { Margin = new Thickness(8, 34, 34, 30), VerticalAlignment = VerticalAlignment.Center };
    private readonly ReactorRenderer _renderer = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private OverlayFrame _rings = new(OverlayState.Quiet, 1, 0, 0);
    private double _lastFrame;
    private bool _isRemoved;

    private SetupWindow()
    {
        Title = "Jarvis";
        (Width, Height) = (760, 460);
        ResizeMode = ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        (Background, Foreground, FontSize) = (Night, Brushes.White, 14);

        var rings = new SKElement { Width = 270, Height = 270, Margin = new Thickness(26, 0, 22, 0) };
        rings.PaintSurface += (_, e) =>
        {
            double now = _clock.Elapsed.TotalSeconds;
            _renderer.Draw(e.Surface.Canvas, e.Info.Width, _rings, Math.Min(now - _lastFrame, 0.1), isStill: !SystemParameters.ClientAreaAnimation);
            _lastFrame = now;
        };
        EventHandler draw = (_, _) => rings.InvalidateVisual();
        CompositionTarget.Rendering += draw;
        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= draw;
            _renderer.Dispose();
        };

        var layout = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition() } };
        layout.Children.Add(rings);
        layout.Children.Add(_page);
        Grid.SetColumn(_page, 1);
        Content = layout;
    }

    /// <summary>Installs with a window, or with the usual choices and none.</summary>
    public static int Install(bool isQuiet)
    {
        if (isQuiet)
            return Quietly(() =>
            {
                Installer.Install(startsWithWindows: true);
                if (Installer.ConnectToClaude() is { } problem) File.AppendAllText(Log, problem + Environment.NewLine);
                OpenJarvis();
            });
        var window = new SetupWindow();
        window.AskToInstall();
        return new System.Windows.Application().Run(window);
    }

    public static int Remove(bool isQuiet)
    {
        if (isQuiet)
            return Quietly(() =>
            {
                Installer.Remove(isEverything: false);
                Installer.RemoveSelf();
            });
        var window = new SetupWindow();
        window.AskToRemove();
        int result = new System.Windows.Application().Run(window);
        if (window._isRemoved) Installer.RemoveSelf(); // Only now, because the last page may stay open for long.
        return result;
    }

    private static int Quietly(Action work)
    {
        try
        {
            work();
            return 0;
        }
        catch (Exception e)
        {
            File.AppendAllText(Log, e + Environment.NewLine);
            return 1;
        }
    }

    private void AskToInstall()
    {
        bool hasClaude = ClaudeCommand.Find() is not null;
        CheckBox startup = Choice("Start Jarvis when I sign in to Windows", null, isOn: true);
        CheckBox connect = Choice("Connect it to Claude Code",
            hasClaude ? null : "Claude Code was not found. You can connect it later from Jarvis's menu.", isOn: hasClaude, isPossible: hasClaude);
        CheckBox voice = Choice("Read replies aloud when I dictate",
            Installer.CanReadAloud ? "Downloads about 10 GB afterwards. You can also do this later." : "Needs an NVIDIA graphics card.",
            isOn: false, isPossible: Installer.CanReadAloud);
        Show("Jarvis", "Glowing rings for Claude Code. They follow your voice calls and show when Claude listens, works and talks.",
            startup, connect, voice,
            Small("Installs for you only, so no admin rights are needed."),
            Buttons(("Install", () => _ = InstallAsync(startup.IsChecked == true, connect.IsChecked == true, voice.IsChecked == true))));
    }

    private async Task InstallAsync(bool startup, bool connect, bool voice)
    {
        ShowWorking("Installing…");
        string? problem = null;
        try
        {
            await Task.Run(() => Installer.Install(startup));
            if (connect)
            {
                ShowWorking("Connecting to Claude Code…");
                problem = await Task.Run(Installer.ConnectToClaude);
            }
            OpenJarvis();
        }
        catch (Exception e)
        {
            File.AppendAllText(Log, e + Environment.NewLine);
            ShowFailure("Jarvis was not installed", e.Message, AskToInstall);
            return;
        }
        if (voice) Installer.SetUpVoice(Installer.Folder);

        _rings = _rings with { State = OverlayState.Quiet, Jobs = 0 };
        var notes = new List<UIElement>
        {
            Line("In Claude Code, type /jarvis to start a call."),
            Line("Anywhere else, press Ctrl+Alt+T."),
            Line("Its icon is by the clock, perhaps behind the small arrow. Right-click it for everything else."),
        };
        if (problem is not null) notes.Add(Line(problem, isWarning: true));
        else if (connect) notes.Add(Small("Claude Code windows that are open already need /reload-plugins once."));
        if (voice) notes.Add(Small("The voice is downloading in the other window. Jarvis works meanwhile."));
        notes.Add(Buttons(("Done", Close)));
        Show("Jarvis is ready", null, [.. notes]);
    }

    private void AskToRemove()
    {
        CheckBox everything = Choice("Also delete the voices I added and my settings", null, isOn: false);
        Show("Remove Jarvis?", "This takes it off this PC and out of Claude Code.", everything,
            Buttons(("Remove", () => _ = RemoveAsync(everything.IsChecked == true)), ("Cancel", Close)));
    }

    private async Task RemoveAsync(bool isEverything)
    {
        ShowWorking("Removing…");
        try
        {
            await Task.Run(() => Installer.Remove(isEverything));
            _isRemoved = true;
            Show("Jarvis is removed", "Thank you for trying it.", Buttons(("Close", Close)));
        }
        catch (Exception e)
        {
            File.AppendAllText(Log, e + Environment.NewLine);
            ShowFailure("Jarvis was not removed completely", e.Message, AskToRemove);
        }
    }

    private static void OpenJarvis()
    {
        using Process? jarvis = Process.Start(new ProcessStartInfo(Installer.App) { WorkingDirectory = Installer.Folder });
    }

    private void ShowWorking(string what)
    {
        _rings = _rings with { State = OverlayState.Thinking, Jobs = 1 };
        Show(what, "This takes a moment.");
    }

    private void ShowFailure(string title, string reason, Action again)
    {
        _rings = _rings with { State = OverlayState.Waiting, Jobs = 0 };
        Show(title, null, Line(reason, isWarning: true), Small($"Details are in {Log}"),
            Buttons(("Try again", () => { _rings = _rings with { State = OverlayState.Quiet }; again(); }), ("Close", Close)));
    }

    private void Show(string title, string? text, params UIElement[] rest)
    {
        _page.Children.Clear();
        _page.Children.Add(new TextBlock { Text = title, FontSize = 30, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (text is not null) _page.Children.Add(Line(text));
        foreach (UIElement part in rest) _page.Children.Add(part);
    }

    private static TextBlock Line(string text, bool isWarning = false) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Foreground = isWarning ? Fill(255, 206, 120) : Brushes.White,
    };

    private static TextBlock Small(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0), FontSize = 12, Foreground = Soft,
    };

    private static CheckBox Choice(string text, string? note, bool isOn, bool isPossible = true)
    {
        var words = new StackPanel { Margin = new Thickness(4, -3, 0, 0) };
        words.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = isPossible ? Brushes.White : Soft });
        if (note is not null) words.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Soft });
        return new CheckBox { Content = words, IsChecked = isOn, IsEnabled = isPossible, Margin = new Thickness(0, 16, 0, 0) };
    }

    private static StackPanel Buttons(params (string Text, Action Press)[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 22, 0, 0) };
        foreach ((string text, Action press) in buttons)
        {
            bool isFirst = row.Children.Count == 0;
            var button = new Button
            {
                Content = text, Padding = new Thickness(26, 8, 26, 8), Margin = new Thickness(0, 0, 10, 0), FontWeight = FontWeights.SemiBold,
                Background = isFirst ? Cool : Soft, Foreground = Night, BorderThickness = new Thickness(0), IsDefault = isFirst,
            };
            button.Click += (_, _) => press();
            row.Children.Add(button);
        }
        return row;
    }

    private static SolidColorBrush Fill(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
