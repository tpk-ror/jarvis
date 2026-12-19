using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Jarvis.Audio;

namespace Jarvis.App;

/// <summary>Opens Claude Code in a window of its own, or brings one that is open to the front.</summary>
public static class ClaudeWindow
{
    /// <summary>Starts Claude Code in a folder with a first command, such as /voice call.</summary>
    public static Process Start(string folder, string command)
    {
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe");
        var info = new ProcessStartInfo(File.Exists(installed) ? installed : "claude") { WorkingDirectory = folder, UseShellExecute = false };
        info.ArgumentList.Add(command);
        // If Claude Code started Jarvis, the new one must not take itself for a part of that session.
        if (info.Environment.ContainsKey("CLAUDECODE"))
            foreach (string name in info.Environment.Keys.Where(n => n.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase) || n == "AI_AGENT").ToList())
                info.Environment.Remove(name);
        return Process.Start(info)!;
    }

    /// <summary>Brings the window a process runs in to the front: its own, or that of the terminal or editor around it.</summary>
    public static bool BringForward(uint process)
    {
        if (TerminalOf(process) is var terminal and not 0) return BringForward(terminal);
        for (int step = 0; step < 12 && process != 0 && process != Environment.ProcessId; step++)
        {
            if (ProcessInfo.Of(process) is not { } info) return false;
            if (Path.GetFileName(info.Path).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                using var found = Process.GetProcessById((int)process);
                nint window = found.MainWindowHandle;
                if (window != 0) return BringForward(window);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; } // It closed meanwhile.
            process = info.Parent;
        }
        return false;
    }

    private static bool BringForward(nint window)
    {
        if (IsIconic(window)) ShowWindow(window, Restore);
        return SetForegroundWindow(window);
    }

    /// <summary>
    /// The terminal window around a process, or 0 in an editor's terminal, which has none of its
    /// own. Windows tells only programs in that terminal, so this joins it for a moment.
    /// </summary>
    private static nint TerminalOf(uint process)
    {
        if (!AttachConsole(process)) return 0;
        nint window = GetAncestor(GetConsoleWindow(), OwnerOfAll);
        FreeConsole();
        return IsWindowVisible(window) ? window : 0;
    }

    private const int Restore = 9, OwnerOfAll = 3;

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(uint process);

    [DllImport("kernel32.dll")]
    private static extern bool FreeConsole();

    [DllImport("kernel32.dll")]
    private static extern nint GetConsoleWindow();

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint which);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint window, int how);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);
}
