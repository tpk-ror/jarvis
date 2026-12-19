using System.IO;
using System.Text.Json;

namespace Jarvis.App;

/// <summary>What Jarvis remembers between runs.</summary>
public sealed class Settings
{
    public const double MinSize = 160, MaxSize = 900;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jarvis", "settings.json");
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    public bool IsOverlayOn { get; set; } = true;
    public bool IsVoiceOn { get; set; } = true;

    /// <summary>Whether to tell you when Claude has been waiting for your answer.</summary>
    public bool IsAlertOn { get; set; } = true;
    public string Voice { get; set; } = "Butler";
    public double Size { get; set; } = 380;

    /// <summary>How the overlay looks.</summary>
    public Visual Visual { get; set; } = new();

    /// <summary>The shortcuts, as Shortcut writes them; empty when turned off.</summary>
    public string ShowKeys { get; set; } = "Ctrl+Alt+J";
    public string TalkKeys { get; set; } = "Ctrl+Alt+T";
    public string MuteKeys { get; set; } = "Ctrl+Alt+M";
    public string HoldKeys { get; set; } = "Ctrl+Alt+H";

    /// <summary>Where you last called Claude in a terminal, or chose to work; new windows open there. Null before either.</summary>
    public string? CallFolder { get; set; }

    /// <summary>Window position across all monitors; null until it is first moved.</summary>
    public double? Left { get; set; }
    public double? Top { get; set; }

    public string KeysFor(HotKeyAction action) => action switch
    {
        HotKeyAction.Talk => TalkKeys,
        HotKeyAction.Mute => MuteKeys,
        HotKeyAction.Hold => HoldKeys,
        _ => ShowKeys,
    };

    public void SetKeys(HotKeyAction action, string keys)
    {
        switch (action)
        {
            case HotKeyAction.Talk: TalkKeys = keys; break;
            case HotKeyAction.Mute: MuteKeys = keys; break;
            case HotKeyAction.Hold: HoldKeys = keys; break;
            default: ShowKeys = keys; break;
        }
    }

    public static Settings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
            settings.Size = Math.Clamp(settings.Size, MinSize, MaxSize);
            settings.Visual ??= new Visual();
            return settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Settings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Format));
    }
}
