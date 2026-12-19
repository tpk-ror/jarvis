using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public class TerminalVoiceTests
{
    private const uint Terminal = 42, OtherTerminal = 43;

    private double _now = 100;
    private bool _isRunning = true;
    private readonly TerminalVoice _voice;

    public TerminalVoiceTests() => _voice = new TerminalVoice(() => _now, _ => _isRunning);

    private void Dictate(uint process = Terminal, double seconds = 3)
    {
        _voice.SetDictating(process);
        _now += seconds;
        _voice.SetDictating(0);
    }

    [Fact]
    public void Follows_a_spoken_exchange()
    {
        Assert.False(_voice.Look().IsShown);

        _voice.SetDictating(Terminal);
        Assert.Equal((true, Activity.None), _voice.Look());
        _now += 3;
        _voice.SetDictating(0);
        Assert.True(_voice.Look().IsShown);

        Assert.True(_voice.Prompt("a", Terminal));
        Assert.Equal((true, Activity.Thinking), _voice.Look());
        _voice.SetActivity("a", Activity.Waiting);
        Assert.Equal((true, Activity.Waiting), _voice.Look());

        _voice.SetSpeaking(true);
        _voice.Finish("a");
        _now += 30;
        Assert.Equal((true, Activity.None), _voice.Look());
        _voice.SetSpeaking(false);
        Assert.True(_voice.Look().IsShown);
        _now += 2;
        Assert.False(_voice.Look().IsShown);
    }

    [Fact]
    public void Typed_prompts_are_left_alone()
    {
        Assert.False(_voice.Prompt("a", Terminal));
        Assert.False(_voice.Look().IsShown);

        // The next prompt after a spoken one is typed, so it is silent again.
        Dictate();
        Assert.True(_voice.Prompt("a", Terminal));
        _voice.Finish("a");
        Assert.False(_voice.Prompt("a", Terminal));
    }

    [Fact]
    public void Dictating_in_one_terminal_does_not_make_another_talk()
    {
        Dictate(Terminal);
        Assert.False(_voice.Prompt("b", OtherTerminal));
        Assert.True(_voice.Prompt("a", Terminal));
    }

    [Fact]
    public void Dictation_that_is_never_sent_fades_and_expires()
    {
        Dictate();
        _now += 11;
        Assert.False(_voice.Look().IsShown);
        _now += 120;
        Assert.False(_voice.Prompt("a", Terminal));
    }

    [Fact]
    public void Another_session_cannot_change_the_one_being_followed()
    {
        Dictate();
        _voice.Prompt("a", Terminal);
        _voice.SetActivity("b", Activity.Waiting);
        _voice.Finish("b");
        Assert.Equal((true, Activity.Thinking), _voice.Look());
    }

    [Fact]
    public void Tells_once_that_an_answer_is_needed_and_where()
    {
        Dictate();
        _voice.Prompt("a", Terminal);
        Assert.Equal(0u, _voice.Waiting);
        Assert.True(_voice.SetActivity("a", Activity.Waiting));
        Assert.False(_voice.SetActivity("a", Activity.Waiting));
        Assert.Equal(Terminal, _voice.Waiting);

        Assert.False(_voice.SetActivity("a", Activity.Thinking)); // You answered.
        Assert.Equal(0u, _voice.Waiting);
        Assert.True(_voice.SetActivity("a", Activity.Waiting)); // The next question.
        _voice.Finish("a");
        Assert.Equal(0u, _voice.Waiting);
    }

    [Fact]
    public void Nobody_waits_in_a_terminal_that_closed_or_is_not_followed()
    {
        Assert.False(_voice.SetActivity("a", Activity.Waiting));
        Dictate();
        _voice.Prompt("a", Terminal);
        _voice.SetActivity("a", Activity.Waiting);
        _isRunning = false;
        Assert.Equal(0u, _voice.Waiting);
    }

    [Fact]
    public void A_prompt_that_waited_behind_another_turn_is_still_followed()
    {
        Dictate();
        _voice.Prompt("a", Terminal);
        _voice.Finish("a");
        _voice.Start("a");
        _now += 30;
        Assert.Equal((true, Activity.Thinking), _voice.Look());
    }

    [Fact]
    public void Closing_the_terminal_hides_the_rings()
    {
        Dictate();
        _voice.Prompt("a", Terminal);
        Assert.True(_voice.Look().IsShown);
        _isRunning = false;
        _now += 2;
        Assert.False(_voice.Look().IsShown);
    }

    [Fact]
    public void Every_turn_of_a_call_is_followed()
    {
        _voice.SetCalling(Terminal);
        foreach (string session in (string[])["a", "a"])
        {
            Assert.True(_voice.Turn(session, Terminal));
            Assert.Equal(Activity.Thinking, _voice.Look().Activity);
            _voice.SetActivity(session, Activity.Waiting);
            Assert.Equal(Activity.Waiting, _voice.Look().Activity);
            _voice.Finish(session);
            Assert.Equal(Activity.None, _voice.Look().Activity);
        }
    }

    [Fact]
    public void Turns_outside_the_call_are_left_alone()
    {
        Assert.False(_voice.Turn("a", Terminal));
        _voice.SetCalling(Terminal);
        Assert.False(_voice.Turn("b", OtherTerminal));
        Assert.False(_voice.Turn("b", 0));
        Assert.False(_voice.Look().IsShown);
    }

    [Fact]
    public void Hanging_up_ends_what_the_call_was_following()
    {
        _voice.SetCalling(Terminal);
        _voice.Turn("a", Terminal);
        _voice.SetCalling(0);
        Assert.False(_voice.Look().IsShown);
        Assert.False(_voice.Turn("a", Terminal));
    }

    [Fact]
    public void Nothing_is_read_aloud_during_a_call()
    {
        Dictate();
        _voice.SetCalling(Terminal);
        Assert.False(_voice.Prompt("a", Terminal));
        Assert.True(_voice.Turn("a", Terminal));
    }

    [Fact]
    public void A_call_elsewhere_does_not_drop_a_dictated_exchange()
    {
        Dictate();
        _voice.Prompt("a", Terminal);
        _voice.SetCalling(OtherTerminal);
        _voice.SetCalling(0);
        Assert.Equal((true, Activity.Thinking), _voice.Look());
    }

    [Fact]
    public void Counts_the_jobs_of_the_conversation_being_followed()
    {
        Assert.Equal(0, _voice.Jobs);
        _voice.SetCalling(Terminal);
        _voice.Turn("a", Terminal);
        Assert.Equal(1, _voice.Jobs);
        _voice.SetJobs("a", 3);
        _voice.SetJobs("b", 9);
        Assert.Equal(3, _voice.Jobs);

        // What was left running goes on being worked on, also into the next turn.
        _voice.Finish("a", jobsLeft: 1);
        Assert.Equal(1, _voice.Jobs);
        _voice.Turn("a", Terminal, jobs: 2);
        Assert.Equal(2, _voice.Jobs);
        _voice.SetCalling(0);
        Assert.Equal(0, _voice.Jobs);
    }

    [Fact]
    public void A_kept_terminal_keeps_the_rings_up_until_it_closes()
    {
        _voice.Keep(Terminal);
        _now += 3600;
        Assert.Equal((true, Activity.None), _voice.Look());

        // Typed prompts are followed there, but not read aloud.
        Assert.False(_voice.Prompt("a", Terminal));
        Assert.True(_voice.Turn("a", Terminal));
        Assert.Equal((true, Activity.Thinking), _voice.Look());
        _voice.Finish("a");
        _now += 3600;
        Assert.Equal((true, Activity.None), _voice.Look());

        _isRunning = false;
        _now += 2;
        Assert.False(_voice.Look().IsShown);
        Assert.False(_voice.IsKept(Terminal));
    }

    [Fact]
    public void Hanging_up_in_a_kept_terminal_hides_the_rings()
    {
        _voice.Keep(Terminal);
        _voice.Turn("a", Terminal); // Under way before the call.
        _voice.SetCalling(Terminal);
        Assert.Equal((true, Activity.Thinking), _voice.Look());
        _voice.SetCalling(0);
        Assert.False(_voice.Look().IsShown);

        // The add-on may not know yet that the call is over.
        _voice.Keep(Terminal, isReminder: true);
        Assert.False(_voice.IsKept(Terminal));
        Assert.False(_voice.Turn("a", Terminal));
        Assert.False(_voice.Look().IsShown);

        // Asking for Jarvis again brings them back.
        _voice.Keep(Terminal);
        Assert.True(_voice.Look().IsShown);
        Assert.True(_voice.Turn("a", Terminal));
    }

    [Fact]
    public void A_restarted_Jarvis_is_reminded_of_a_kept_terminal()
    {
        _voice.Keep(Terminal, isReminder: true);
        Assert.True(_voice.IsKept(Terminal));
        Assert.True(_voice.Look().IsShown);
    }

    [Fact]
    public void Hanging_up_hides_the_rings_of_another_kept_terminal_too()
    {
        _voice.SetCalling(Terminal);
        _voice.Keep(OtherTerminal); // Opened during the call.
        _voice.Turn("b", OtherTerminal);
        _voice.SetCalling(0);
        Assert.False(_voice.IsKept(OtherTerminal));
        Assert.False(_voice.Look().IsShown);
    }

    [Fact]
    public void Keeping_one_terminal_does_not_follow_another()
    {
        _voice.Keep(Terminal);
        Assert.False(_voice.Turn("b", OtherTerminal));
        _voice.Keep(0);
        Assert.False(_voice.Turn("b", 0));
    }
}
