using System.Text.RegularExpressions;

namespace Jarvis.Core;

public enum ClaudeProgram { None, Desktop, Terminal, TerminalCall }

/// <summary>
/// Which programs count as Claude. All detection rules live here, so an update
/// that moves a program is a one-file fix.
/// </summary>
public static partial class ClaudePrograms
{
    /// <summary>
    /// Tells the Store-packaged desktop app, whose voice calls use the mic and speakers,
    /// from Claude Code in a terminal or editor, whose dictation uses only the mic. A voice
    /// call there runs in a helper, the same program started with a flag of its own.
    /// </summary>
    public static ClaudeProgram Identify(string? programPath, string? commandLine = null)
    {
        if (programPath is null) return ClaudeProgram.None;
        if (DesktopPackage().IsMatch(programPath)) return ClaudeProgram.Desktop;
        if (!ClaudeFile().IsMatch(programPath)) return ClaudeProgram.None;
        return commandLine is not null && CallHelper().IsMatch(commandLine) ? ClaudeProgram.TerminalCall : ClaudeProgram.Terminal;
    }

    [GeneratedRegex(@"\\WindowsApps\\Claude_[^\\]+__pzs8sxrjxfjjc\\", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DesktopPackage();

    [GeneratedRegex(@"\\claude\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ClaudeFile();

    /// <summary>The flag must come first, so a prompt that mentions it does not count.</summary>
    [GeneratedRegex(@"^\s*(""[^""]*""|\S+)\s+--voice-call-helper(\s|$)", RegexOptions.CultureInvariant)]
    private static partial Regex CallHelper();
}
