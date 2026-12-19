using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Jarvis.Audio;

namespace Jarvis.App;

/// <summary>Opens Claude Code in a window of its own, or brings one that is open to the front.</summary>
public static class ClaudeWindow
{
    /// <summary>Starts Claude Code in a folder, perhaps with a first command, such as /voice call.</summary>
    public static Process Start(string folder, string? command = null)
    {
        ProcessStartInfo info = command is null ? ClaudeCommand.Describe() : ClaudeCommand.Describe(command);
        info.WorkingDirectory = folder;
        return Process.Start(info)!;
    }

    /// <summary>Brings the window a process runs in to the front.</summary>
    public static bool BringForward(uint process)
    {
        nint window = Find(process);
        if (window == 0) return false;
        if (IsIconic(window)) ShowWindow(window, Restore);
        return SetForegroundWindow(window);
    }

    /// <summary>Whether you are in the window a process runs in. It may be showing another tab.</summary>
    public static bool IsInFront(uint process) => Find(process) is var window and not 0 && window == GetForegroundWindow();

    /// <summary>The window a process runs in: its own, or that of the terminal or editor around it. 0 if there is none.</summary>
    private static nint Find(uint process)
    {
        if (TerminalOf(process) is var terminal and not 0) return terminal;
        for (int step = 0; step < 12 && process != 0 && process != Environment.ProcessId; step++)
        {
            if (ProcessInfo.Of(process) is not { } info) return 0;
            if (Path.GetFileName(info.Path).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return 0;
            try
            {
                using var found = Process.GetProcessById((int)process);
                nint window = found.MainWindowHandle;
                if (window != 0) return window;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return 0; } // It closed meanwhile.
            process = info.Parent;
        }
        return 0;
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
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);
}
