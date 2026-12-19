namespace Jarvis.Core;

/// <summary>Which folders Jarvis takes from the add-on as the place for new sessions and calls.</summary>
public static class CallFolder
{
    /// <summary>
    /// Whether a path names a folder under a drive letter, such as C:\work. A share such as
    /// \\server\files does not count: merely looking at one signs you in to that server.
    /// </summary>
    public static bool IsOnDrive(string? path) =>
        path is [var drive, ':', '\\' or '/', ..] && char.IsAsciiLetter(drive) && path.IndexOfAny(Path.GetInvalidPathChars()) < 0;
}
