using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public sealed class CallFolderTests
{
    [Theory]
    [InlineData(@"C:\work", true)]
    [InlineData(@"d:/work/app", true)]
    [InlineData(@"C:\", true)]
    [InlineData(@"\\server\files", false)] // Looking at it would sign in to that server.
    [InlineData(@"//server/files", false)]
    [InlineData(@"\\?\UNC\server\files", false)]
    [InlineData(@"\\.\pipe\name", false)]
    [InlineData(@"work", false)]
    [InlineData(@"C:work", false)]
    [InlineData(@"\work", false)]
    [InlineData("C:\\wo\0rk", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Takes_only_a_folder_on_a_drive(string? path, bool expected) =>
        Assert.Equal(expected, CallFolder.IsOnDrive(path));
}
