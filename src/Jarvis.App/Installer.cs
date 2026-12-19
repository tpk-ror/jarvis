using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using Microsoft.Win32;

namespace Jarvis.App;

/// <summary>
/// Puts Jarvis on a PC and takes it off again, for one person and without admin rights. The
/// setup program is Jarvis itself, with the rest of its files packed inside.
/// </summary>
public static class Installer
{
    /// <summary>Asks a running Jarvis to quit.</summary>
    public const string QuitSignal = @"Local\Jarvis.App.Quit";

    private const string Payload = "payload.zip";
    private const string RemoveKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Jarvis";

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Jarvis");

    /// <summary>The installed program.</summary>
    public static string App { get; } = Path.Combine(Folder, "Jarvis.App.exe");

    private static string Shortcut { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Jarvis.lnk");

    /// <summary>This is the installed Jarvis, not the setup program or one built from source.</summary>
    public static bool IsInstalled => IsInside(Environment.ProcessPath);

    /// <summary>This is the setup program.</summary>
    public static bool IsSetup => !IsInstalled && Assembly.GetExecutingAssembly().GetManifestResourceInfo(Payload) is not null;

    /// <summary>The voice that reads replies aloud needs an NVIDIA card; its driver brings this file.</summary>
    public static bool CanReadAloud => File.Exists(Path.Combine(Environment.SystemDirectory, "nvcuda.dll"));

    private static bool IsInside(string? path) =>
        path is not null && Path.GetFullPath(path).StartsWith(Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Installs Jarvis, or updates the one that is there. Voices and settings are kept.</summary>
    public static void Install(bool startsWithWindows)
    {
        CloseRunning();
        Directory.CreateDirectory(Folder);
        // The add-on is replaced as a whole, so that nothing of an older one stays behind.
        DeleteFolder(Path.Combine(Folder, "claude-code"));
        using (Stream packed = Assembly.GetExecutingAssembly().GetManifestResourceStream(Payload)!)
        using (var files = new ZipArchive(packed))
            files.ExtractToDirectory(Folder, overwriteFiles: true);
        using (FileStream from = File.OpenRead(Environment.ProcessPath!))
        using (FileStream to = File.Create(App))
            from.CopyTo(to);

        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic link = shell.CreateShortcut(Shortcut);
        link.TargetPath = App;
        link.WorkingDirectory = Folder;
        link.Description = "Glowing rings and a voice for Claude Code";
        link.Save();

        if (startsWithWindows) StartWithWindows.Use(App);
        else if (IsInside(StartWithWindows.Program)) StartWithWindows.Use(null);

        using RegistryKey entry = Registry.CurrentUser.CreateSubKey(RemoveKey);
        entry.SetValue("DisplayName", "Jarvis");
        entry.SetValue("DisplayVersion", Assembly.GetExecutingAssembly().GetName().Version!.ToString(3));
        entry.SetValue("DisplayIcon", App);
        entry.SetValue("Publisher", "tpk-ror");
        entry.SetValue("URLInfoAbout", "https://github.com/tpk-ror/jarvis");
        entry.SetValue("InstallLocation", Folder);
        entry.SetValue("UninstallString", $"\"{App}\" --uninstall");
        entry.SetValue("QuietUninstallString", $"\"{App}\" --uninstall --quiet");
        entry.SetValue("EstimatedSize", (int)(new FileInfo(App).Length / 1024));
        entry.SetValue("NoModify", 1);
        entry.SetValue("NoRepair", 1);
    }

    /// <summary>Adds the add-on to Claude Code. Returns what to tell the person if that failed.</summary>
    public static string? ConnectToClaude()
    {
        if (ClaudeCommand.Find() is null)
            return "Claude Code was not found on this PC. Once it is installed, choose \"Connect to Claude Code\" in Jarvis's menu.";

        string[] install = ["plugin", "install", "jarvis", "--marketplace", Path.Combine(Folder, "claude-code"), "--scope", "user"];
        if (ClaudeCommand.Run(install)) return null;
        // One from another folder, such as a copy of the source, has to go first.
        ClaudeCommand.Run("plugin", "marketplace", "remove", "jarvis");
        return ClaudeCommand.Run(install) ? null
            : "Claude Code did not take the add-on. Update Claude Code, then choose \"Connect to Claude Code\" in Jarvis's menu.";
    }

    /// <summary>Opens a window that downloads the voice for reading replies aloud, which takes a while.</summary>
    public static void SetUpVoice(string root)
    {
        var info = new ProcessStartInfo("powershell.exe") { UseShellExecute = true };
        foreach (string part in (string[])["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(root, "scripts", "setup-voice.ps1"), "-Wait"])
            info.ArgumentList.Add(part);
        using Process? started = Process.Start(info);
    }

    /// <summary>Removes Jarvis, except for this program itself; RemoveSelf does that.</summary>
    /// <param name="isEverything">Also delete added voices and settings.</param>
    public static void Remove(bool isEverything)
    {
        if (!IsInstalled) throw new InvalidOperationException("This Jarvis was not installed by the setup program.");
        CloseRunning();
        if (IsInside(AddOnFolder())) ClaudeCommand.Run("plugin", "marketplace", "remove", "jarvis");
        if (IsInside(StartWithWindows.Program)) StartWithWindows.Use(null);
        File.Delete(Shortcut);
        Registry.CurrentUser.DeleteSubKeyTree(RemoveKey, throwOnMissingSubKey: false);

        foreach (string folder in Directory.GetDirectories(Folder))
            if (isEverything || Path.GetFileName(folder) != "voices") DeleteFolder(folder);
        foreach (string file in Directory.GetFiles(Folder))
            if (!file.Equals(App, StringComparison.OrdinalIgnoreCase)) File.Delete(file);
        if (isEverything) DeleteFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jarvis"));
    }

    /// <summary>
    /// Deletes this program, which it cannot do while it runs, so call this last. Its folder
    /// goes too if nothing is left in it.
    /// </summary>
    public static void RemoveSelf()
    {
        if (!IsInstalled) return;
        const string pause = "ping -n 2 127.0.0.1 >nul";
        // Once the program is gone it must not be deleted again: it may be a new one, installed right after.
        string removeFolder = $"for /l %j in (1,1,5) do (rmdir \"{Folder}\" 2>nul & (if not exist \"{Folder}\" exit) & {pause})";
        string removeProgram = $"for /l %i in (1,1,30) do (del /f /q \"{App}\" 2>nul & (if not exist \"{App}\" ({removeFolder} & exit)) & {pause})";
        Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c {removeProgram}")
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath(),
        })?.Dispose();
    }

    /// <summary>Where Claude Code reads the add-on from, or null if it does not have it.</summary>
    private static string? AddOnFolder()
    {
        string config = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        try
        {
            using JsonDocument settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(config, "settings.json")));
            return settings.RootElement.GetProperty("extraKnownMarketplaces").GetProperty("jarvis").GetProperty("source").GetProperty("path").GetString();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private static void CloseRunning()
    {
        if (EventWaitHandle.TryOpenExisting(QuitSignal, out EventWaitHandle? quit))
            using (quit) quit.Set();
        foreach (Process other in Process.GetProcessesByName("Jarvis.App"))
            using (other)
            {
                if (other.Id == Environment.ProcessId || other.WaitForExit(6000)) continue;
                other.Kill();
                other.WaitForExit(5000);
            }
    }

    /// <summary>The voice engine, or a virus scanner, may hold on to a file for a moment.</summary>
    private static void DeleteFolder(string folder)
    {
        for (int attempt = 1; Directory.Exists(folder); attempt++)
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 20) { Thread.Sleep(250); }
        }
    }
}
