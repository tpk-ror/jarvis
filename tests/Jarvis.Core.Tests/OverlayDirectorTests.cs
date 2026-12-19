using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public class OverlayDirectorTests
{
    private const double Tick = 1 / 60.0;

    private static OverlayFrame Run(OverlayDirector director, double seconds, bool inCall,
        float mic = 0, float claude = 0, Activity activity = Activity.None)
    {
        OverlayFrame frame = default;
        for (int i = 0; i < seconds / Tick; i++) frame = director.Update(new Scene(inCall, mic, claude, activity), Tick);
        return frame;
    }

    [Fact]
    public void Activity_shows_only_while_nobody_talks()
    {
        var director = new OverlayDirector();
        Assert.Equal(OverlayState.Thinking, Run(director, 3, inCall: true, activity: Activity.Thinking).State);
        Assert.Equal(OverlayState.Waiting, Run(director, 1, inCall: true, activity: Activity.Waiting).State);
        Assert.Equal(OverlayState.Speaking, Run(director, 1, inCall: true, claude: 0.3f, activity: Activity.Thinking).State);
        Assert.Equal(OverlayState.Thinking, Run(director, 2, inCall: true, activity: Activity.Thinking).State);
    }

    [Fact]
    public void Goes_through_a_whole_call()
    {
        var director = new OverlayDirector();
        Assert.Equal(OverlayState.Hidden, Run(director, 1, inCall: false).State);
        Assert.Equal(OverlayState.Starting, Run(director, 0.5, inCall: true).State);
        Assert.Equal(OverlayState.Quiet, Run(director, 2, inCall: true).State);
        Assert.Equal(OverlayState.Listening, Run(director, 1, inCall: true, mic: 0.3f).State);
        Assert.Equal(OverlayState.Speaking, Run(director, 1, inCall: true, claude: 0.3f).State);
        Assert.Equal(OverlayState.Ending, Run(director, 0.3, inCall: false).State);
        Assert.Equal(OverlayState.Hidden, Run(director, 2, inCall: false).State);
    }

    [Fact]
    public void Claude_wins_when_the_mic_hears_the_speaker()
    {
        var director = new OverlayDirector();
        Assert.Equal(OverlayState.Speaking, Run(director, 3, inCall: true, mic: 0.5f, claude: 0.3f).State);
    }

    [Fact]
    public void Hanging_up_during_the_intro_still_fades_out()
    {
        var director = new OverlayDirector();
        Run(director, 0.5, inCall: true);
        Assert.Equal(OverlayState.Ending, Run(director, 0.1, inCall: false).State);
        Assert.Equal(OverlayState.Hidden, Run(director, 2, inCall: false).State);
    }

    [Fact]
    public void A_pause_between_words_keeps_the_state()
    {
        var director = new OverlayDirector();
        Run(director, 3, inCall: true, claude: 0.3f);
        Assert.Equal(OverlayState.Speaking, Run(director, 0.4, inCall: true).State);
    }

    [Fact]
    public void Jobs_show_at_once_and_stay_long_enough_to_be_counted()
    {
        var director = new OverlayDirector();
        int Jobs(double seconds, int jobs, bool isShown = true)
        {
            OverlayFrame frame = default;
            for (int i = 0; i < seconds / Tick; i++) frame = director.Update(new Scene(isShown, Jobs: jobs), Tick);
            return frame.Jobs;
        }
        Assert.Equal(1, Jobs(0.1, 1));
        Assert.Equal(3, Jobs(0.1, 3));
        Assert.Equal(3, Jobs(1, 1));
        Assert.Equal(1, Jobs(0.4, 1));
        // A new job during the hold starts the count again.
        Jobs(0.1, 2);
        Jobs(1, 0);
        Assert.Equal(2, Jobs(0.1, 2));
        Assert.Equal(2, Jobs(1, 0));
        Assert.Equal(0, Jobs(0.4, 0));
    }
}
