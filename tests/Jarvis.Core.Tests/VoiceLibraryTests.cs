using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public sealed class VoiceLibraryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("jarvis-voices-").FullName;
    private readonly VoiceLibrary _library;

    public VoiceLibraryTests()
    {
        string builtIn = Path.Combine(_root, "builtin");
        Directory.CreateDirectory(Path.Combine(builtIn, "Butler"));
        File.WriteAllText(Path.Combine(builtIn, "Butler", "sample.wav"), "");
        File.WriteAllText(Path.Combine(builtIn, "Butler", "voice.json"), """{ "text": "Good evening." }""");
        Directory.CreateDirectory(Path.Combine(builtIn, "Empty"));
        _library = new VoiceLibrary(builtIn, Path.Combine(_root, "own"));
    }

    private string Recording(string name)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, "");
        return path;
    }

    [Fact]
    public void Lists_yours_first_and_skips_folders_without_a_sample()
    {
        Assert.Equal(["Butler"], _library.List().Select(v => v.Name));
        Voice me = _library.Add(" Me ", Recording("take.mp3"), "  ");
        Assert.Equal(("Me", null), (me.Name, me.Text));
        Assert.EndsWith("sample.mp3", me.Sample);
        Assert.Equal(["Me", "Butler"], _library.List().Select(v => v.Name));
        Assert.Equal("Good evening.", _library.Find("butler")!.Text);
    }

    [Fact]
    public void Adding_again_replaces_the_sample()
    {
        _library.Add("Me", Recording("a.mp3"), "One");
        Voice me = _library.Add("Me", Recording("b.wav"), "Two");
        Assert.EndsWith("sample.wav", me.Sample);
        Assert.Equal("Two", me.Text);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(me.Sample)!, "sample.*"));
    }

    [Theory]
    [InlineData("", "a.wav")]
    [InlineData("..", "a.wav")]
    [InlineData(@"..\Butler", "a.wav")]
    [InlineData("Me", "a.exe")]
    public void Refuses_a_bad_name_or_file(string name, string file) =>
        Assert.Throws<ArgumentException>(() => _library.Add(name, Recording(file), null));

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
