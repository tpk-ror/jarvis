using Microsoft.Win32;

namespace Jarvis.App;

/// <summary>The per-user Windows startup entry.</summary>
public static class StartWithWindows
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Jarvis";

    public static bool IsOn
    {
        get => Program is not null;
        set => Use(value ? Environment.ProcessPath : null);
    }

    /// <summary>The program that starts with Windows, or null.</summary>
    public static string? Program
    {
        get
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
            return (key?.GetValue(Name) as string)?.Trim('"');
        }
    }

    /// <summary>Starts this program with Windows, or none with null.</summary>
    public static void Use(string? program)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (program is null) key.DeleteValue(Name, throwOnMissingValue: false);
        else key.SetValue(Name, $"\"{program}\"");
    }
}
