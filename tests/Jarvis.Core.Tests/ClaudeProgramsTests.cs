using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public class ClaudeProgramsTests
{
    [Theory]
    [InlineData(@"C:\Program Files\WindowsApps\Claude_19.39161.1.0_x64__pzs8sxrjxfjjc\app\claude.exe", ClaudeProgram.Desktop)]
    [InlineData(@"C:\Program Files\WindowsApps\Claude_20.1.0.0_arm64__pzs8sxrjxfjjc\app\claude.exe", ClaudeProgram.Desktop)]
    [InlineData(@"C:\Users\someone\.local\bin\claude.exe", ClaudeProgram.Terminal)]
    [InlineData(@"C:\Users\someone\.local\bin\notclaude.exe", ClaudeProgram.None)]
    [InlineData(@"C:\Windows\System32\svchost.exe", ClaudeProgram.None)]
    [InlineData(null, ClaudeProgram.None)]
    public void Tells_the_programs_apart(string? path, ClaudeProgram expected) =>
        Assert.Equal(expected, ClaudePrograms.Identify(path));

    [Theory]
    [InlineData(@"C:\Users\someone\.local\bin\claude.exe --voice-call-helper", ClaudeProgram.TerminalCall)]
    [InlineData(@"""C:\Users\some one\.local\bin\claude.exe"" --voice-call-helper", ClaudeProgram.TerminalCall)]
    [InlineData(@"""C:\Users\someone\.local\bin\claude.exe"" --dangerously-skip-permissions", ClaudeProgram.Terminal)]
    [InlineData(@"claude -p ""what is --voice-call-helper for""", ClaudeProgram.Terminal)]
    [InlineData("claude", ClaudeProgram.Terminal)]
    public void Tells_a_voice_call_in_a_terminal_from_dictation(string commandLine, ClaudeProgram expected) =>
        Assert.Equal(expected, ClaudePrograms.Identify(@"C:\Users\someone\.local\bin\claude.exe", commandLine));
}
