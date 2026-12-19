using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public class SpeechTextTests
{
    private static string[] Speak(string reply)
    {
        var speech = new SpeechText();
        return [.. speech.Add(reply), .. speech.Flush()];
    }

    [Fact]
    public void A_sentence_is_ready_before_the_next_one_arrives()
    {
        var speech = new SpeechText();
        Assert.Empty(speech.Add("All tests pass"));
        Assert.Empty(speech.Add("."));
        Assert.Equal(["All tests pass."], speech.Add(" Next"));
        Assert.Equal(["Next."], speech.Flush());
    }

    [Theory]
    [InlineData("It took 3.5 seconds.", "It took 3.5 seconds.")]
    [InlineData("Use a tool, e.g. the linter.", "Use a tool, e.g. the linter.")]
    [InlineData("**Done.**", "Done.")]
    [InlineData("## What changed", "What changed.")]
    [InlineData("- [x] Fix the `parser`", "Fix the parser.")]
    [InlineData("1. Open the app", "Open the app.")]
    [InlineData("See [the docs. They help](https://example.com/a.b).", "See the docs. They help.")]
    [InlineData("It is at https://example.com/a?b=1.", "It is at a link.")]
    [InlineData(@"I edited C:\Users\me\app\main.cs:42 for you.", "I edited main.cs for you.")]
    [InlineData("I edited src/app/main.cs and scripts/run.ps1.", "I edited main.cs and run.ps1.")]
    [InlineData("Logs are in /var/log/app now.", "Logs are in app now.")]
    [InlineData("Choose yes and/or no, 24/7.", "Choose yes and/or no, 24/7.")]
    [InlineData("Set max_size to 5 ✅", "Set max size to 5.")]
    [InlineData("It is 21° outside 🌤️ today", "It is 21° outside today.")]
    public void Reads_like_speech(string reply, string expected) =>
        Assert.Equal(expected, string.Join(" ", Speak(reply)));

    [Fact]
    public void Code_and_tables_are_only_mentioned()
    {
        Assert.Equal(
            ["Try this:", "There's some code on screen.", "Then compare.", "There's a table on screen.", "Good?"],
            Speak("Try this:\n\n```cs\nvar a = 1. ;\n\nFoo(); \n```\nThen compare.\n\n| a | b |\n| - | - |\n| 1. | 2 |\n\n---\nGood?"));
    }

    [Fact]
    public void Small_pieces_give_the_same_result_as_one()
    {
        const string reply = "## Result\n\nI fixed it. See `a.b` in [notes](x.md). \n\n```\ncode. here\n```\n- One\n- Two! Yes.\n\n| t |\n| - |\nEnd";
        var speech = new SpeechText();
        var spoken = new List<string>();
        foreach (char c in reply) spoken.AddRange(speech.Add(c.ToString()));
        spoken.AddRange(speech.Flush());
        Assert.Equal(Speak(reply), spoken);
    }

    [Fact]
    public void A_very_long_sentence_is_split_at_a_comma()
    {
        string reply = string.Concat(Enumerable.Repeat("and then another part of the list, ", 20)) + "the end.";
        string[] spoken = Speak(reply);
        Assert.True(spoken.Length > 1);
        Assert.All(spoken, sentence => Assert.InRange(sentence.Length, 1, 300));
    }
}
