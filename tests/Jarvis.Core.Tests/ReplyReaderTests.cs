using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public class ReplyReaderTests
{
    private readonly List<(int Id, string Text)> _said = [];
    private readonly ReplyReader _reader;
    private int _stops;

    public ReplyReaderTests() => _reader = new ReplyReader((id, text) => _said.Add((id, text)), () => _stops++);

    [Fact]
    public void Reads_a_reply_in_order_and_knows_when_it_is_done()
    {
        _reader.Begin("a");
        _reader.Add("a", "One. Two");
        _reader.Add("a", " more. ");
        _reader.Finish("a", isAborted: false);
        Assert.Equal([(1, "One."), (2, "Two more.")], _said);

        _reader.Ended(1);
        Assert.True(_reader.IsPending);
        _reader.Ended(2);
        Assert.False(_reader.IsPending);
        Assert.Equal(0, _stops);
    }

    [Fact]
    public void Talking_over_it_drops_the_rest()
    {
        _reader.Begin("a");
        _reader.Add("a", "One. Two. ");
        _reader.Silence();
        _reader.Add("a", "Three. ");
        _reader.Finish("a", isAborted: false);

        Assert.Equal(2, _said.Count);
        Assert.Equal(1, _stops);
        Assert.False(_reader.IsWanted(2));
        Assert.False(_reader.IsPending);
    }

    [Fact]
    public void A_new_reply_replaces_the_old_one()
    {
        _reader.Begin("a");
        _reader.Add("a", "Old. ");
        _reader.Begin("b");
        _reader.Add("a", "Still old. ");
        _reader.Add("b", "New. ");
        Assert.Equal(["Old.", "New."], _said.Select(s => s.Text));
        Assert.False(_reader.IsWanted(1));
        Assert.True(_reader.IsWanted(2));
    }

    [Fact]
    public void An_interrupted_reply_is_not_read_to_its_end()
    {
        _reader.Begin("a");
        _reader.Add("a", "One. And then");
        _reader.Finish("a", isAborted: true);
        Assert.Equal(["One."], _said.Select(s => s.Text));
        Assert.Equal(1, _stops);
    }
}
