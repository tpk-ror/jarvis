using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Jarvis.App;

/// <summary>Finds and runs the claude command.</summary>
public static class ClaudeCommand
{
    /// <summary>Where Claude Code is, or null if it is not installed.</summary>
    public static string? Find()
    {
        // Its own installer puts it here, and a program that was already running does not see the new PATH.
        string usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe");
        if (File.Exists(usual)) return usual;
        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(folder => (string[])[Path.Combine(folder, "claude.exe"), Path.Combine(folder, "claude.cmd")])
            .FirstOrDefault(File.Exists);
    }

    /// <summary>How to start it with these arguments.</summary>
    public static ProcessStartInfo Describe(params string[] arguments)
    {
        string program = Find() ?? throw new Win32Exception(2, "Claude Code was not found.");
        bool isScript = program.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
        var info = new ProcessStartInfo(isScript ? "cmd.exe" : program) { UseShellExecute = false };
        if (isScript)
        {
            info.ArgumentList.Add("/c");
            info.ArgumentList.Add(program);
        }
        foreach (string argument in arguments) info.ArgumentList.Add(argument);

        // If Claude Code started Jarvis, the new one must not take itself for a part of that session.
        if (info.Environment.ContainsKey("CLAUDECODE"))
            foreach (string name in info.Environment.Keys.Where(IsOfSession).ToList()) info.Environment.Remove(name);
        return info;
    }

    private static bool IsOfSession(string name) =>
        name == "AI_AGENT" || (name.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase) && name != "CLAUDE_CONFIG_DIR");

    /// <summary>Runs it out of sight and returns whether it succeeded.</summary>
    public static bool Run(params string[] arguments)
    {
        try
        {
            ProcessStartInfo info = Describe(arguments);
            (info.CreateNoWindow, info.RedirectStandardOutput, info.RedirectStandardError, info.RedirectStandardInput) = (true, true, true, true);
            using Process claude = Process.Start(info)!;
            claude.StandardInput.Close();
            claude.OutputDataReceived += (_, _) => { }; // Read, so that it never waits for us.
            claude.ErrorDataReceived += (_, _) => { };
            claude.BeginOutputReadLine();
            claude.BeginErrorReadLine();
            if (claude.WaitForExit(120_000)) return claude.ExitCode == 0;
            claude.Kill(entireProcessTree: true);
            return false;
        }
        catch (Win32Exception) { return false; }
    }
}
