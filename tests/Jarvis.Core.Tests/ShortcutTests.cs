using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public class ShortcutTests
{
    [Theory]
    [InlineData("Ctrl+Alt+J", Held.Ctrl | Held.Alt, 'J')]
    [InlineData("Win+F9", Held.Win, 0x78)]
    [InlineData("Ctrl+Shift+Space", Held.Ctrl | Held.Shift, 0x20)]
    [InlineData("Alt+7", Held.Alt, '7')]
    public void Is_written_and_read_the_same(string text, Held held, int key)
    {
        Assert.Equal(new Shortcut(held, key), Shortcut.Parse(text));
        Assert.Equal(text, new Shortcut(held, key).ToString());
    }

    [Fact]
    public void Reading_forgives_order_case_and_spaces() =>
        Assert.Equal("Ctrl+Alt+M", Shortcut.Parse("alt + CTRL + m").ToString());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("J")]            // would be hit while typing
    [InlineData("Shift+J")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+J+K")]
    [InlineData("Ctrl+None")]
    [InlineData("Ctrl+Banana")]
    public void Refuses_what_could_not_be_used(string? text) => Assert.Null(Shortcut.Parse(text));
}
