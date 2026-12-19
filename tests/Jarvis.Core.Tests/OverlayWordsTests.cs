using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public class OverlayWordsTests
{
    private static string Words(OverlayState state, int jobs = 0, bool? isMuted = false, bool isOpening = false) =>
        OverlayWords.For(new OverlayFrame(state, 1, 0, 0, jobs), new Scene(true, IsMuted: isMuted, IsOpening: isOpening));

    [Theory]
    [InlineData(OverlayState.Starting, "Starting")]
    [InlineData(OverlayState.Quiet, "Ready")]
    [InlineData(OverlayState.Listening, "Listening to you")]
    [InlineData(OverlayState.Thinking, "Thinking")]
    [InlineData(OverlayState.Speaking, "Talking")]
    [InlineData(OverlayState.Waiting, "Claude needs your answer")]
    public void Names_what_the_rings_show(OverlayState state, string words) => Assert.Equal(words, Words(state));

    [Fact]
    public void Says_what_the_yellow_rings_stand_for()
    {
        Assert.Equal("Thinking, 1 task running", Words(OverlayState.Thinking, jobs: 1));
        Assert.Equal("Talking, 3 tasks running", Words(OverlayState.Speaking, jobs: 3));
        Assert.Equal("Claude needs your answer", Words(OverlayState.Waiting, jobs: 2));
    }

    [Fact]
    public void Never_claims_to_listen_while_muted()
    {
        Assert.Equal("Muted", Words(OverlayState.Listening, isMuted: true));
        Assert.Equal("Muted, 2 tasks running", Words(OverlayState.Quiet, jobs: 2, isMuted: true));
        Assert.Equal("Thinking", Words(OverlayState.Thinking, isMuted: true));
    }

    [Fact]
    public void A_call_being_opened_is_not_called_thinking() =>
        Assert.Equal("Opening Claude", Words(OverlayState.Thinking, isOpening: true));
}
