using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public class CallTrackerTests
{
    /// <summary>Feeds steady 50 ms readings and returns whether a call was ever seen.</summary>
    private static bool Run(CallTracker tracker, ref double now, double seconds, bool mic, bool speaker)
    {
        bool seen = false;
        for (double end = now + seconds; now < end; now += 0.05)
            seen |= tracker.Update(new AudioReading(now, mic, speaker, 0, 0));
        return seen;
    }

    [Fact]
    public void Call_starts_and_ends()
    {
        var tracker = new CallTracker();
        double now = 0;
        Run(tracker, ref now, 2, mic: true, speaker: true);
        Assert.True(tracker.InCall);
        Run(tracker, ref now, 3, mic: false, speaker: false);
        Assert.False(tracker.InCall);
    }

    [Theory]
    [InlineData(true, false)]  // dictation
    [InlineData(false, true)]  // read-aloud or an app sound
    public void One_stream_alone_is_not_a_call(bool mic, bool speaker)
    {
        double now = 0;
        Assert.False(Run(new CallTracker(), ref now, 30, mic, speaker));
    }

    [Fact]
    public void Brief_overlap_is_not_a_call()
    {
        double now = 0;
        Assert.False(Run(new CallTracker(), ref now, 0.2, mic: true, speaker: true));
    }

    [Fact]
    public void Muting_or_a_dropout_does_not_end_the_call()
    {
        var tracker = new CallTracker();
        double now = 0;
        Run(tracker, ref now, 2, mic: true, speaker: true);
        Run(tracker, ref now, 20, mic: false, speaker: true);
        Assert.True(tracker.InCall);
        Run(tracker, ref now, 0.5, mic: false, speaker: false);
        Assert.True(tracker.InCall);
    }
}
