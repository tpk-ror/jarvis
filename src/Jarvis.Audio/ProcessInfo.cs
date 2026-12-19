using System.Runtime.InteropServices;

namespace Jarvis.Audio;

/// <summary>What Windows says about a running program.</summary>
/// <param name="Path">The program file.</param>
/// <param name="CommandLine">How it was started, or null if Windows does not say.</param>
/// <param name="Parent">The process that started it, or 0 if Windows does not say.</param>
public readonly record struct ProcessInfo(string Path, string? CommandLine, uint Parent)
{
    private const uint QueryLimitedInformation = 0x1000;
    private const int BasicInformation = 0, CommandLineInformation = 60;

    /// <summary>The program behind a process id, or null if it is gone or off limits.</summary>
    public static ProcessInfo? Of(uint processId)
    {
        if (processId == 0) return null;
        nint process = OpenProcess(QueryLimitedInformation, false, processId);
        if (process == 0) return null;
        try
        {
            var buffer = new char[1024];
            uint length = (uint)buffer.Length;
            if (!QueryFullProcessImageNameW(process, 0, buffer, ref length)) return null;
            return new ProcessInfo(new string(buffer, 0, (int)length), CommandLineOf(process), ParentOf(process));
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static string? CommandLineOf(nint process)
    {
        _ = NtQueryInformationProcess(process, CommandLineInformation, 0, 0, out int size);
        if (size <= 0) return null;
        nint buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (NtQueryInformationProcess(process, CommandLineInformation, buffer, size, out _) != 0) return null;
            var text = Marshal.PtrToStructure<UnicodeString>(buffer);
            return text.Buffer == 0 ? null : Marshal.PtrToStringUni(text.Buffer, text.Length / sizeof(char));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static uint ParentOf(nint process)
    {
        int size = Marshal.SizeOf<BasicProcessInformation>();
        nint buffer = Marshal.AllocHGlobal(size);
        try
        {
            return NtQueryInformationProcess(process, BasicInformation, buffer, size, out _) == 0
                ? (uint)Marshal.PtrToStructure<BasicProcessInformation>(buffer).Parent
                : 0;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString
    {
        public ushort Length, MaximumLength;
        public nint Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicProcessInformation
    {
        public nint ExitStatus, Environment, Affinity, Priority, Id, Parent;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(nint process, int kind, nint buffer, int size, out int needed);

    [DllImport("kernel32.dll")]
    private static extern nint OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageNameW(nint process, uint flags, [Out] char[] name, ref uint length);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
