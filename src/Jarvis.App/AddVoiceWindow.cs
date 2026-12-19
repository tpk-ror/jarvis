using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Jarvis.Audio;
using Jarvis.Core;

namespace Jarvis.App;

/// <summary>Adds a voice, from your microphone or from a recording you already have.</summary>
public sealed class AddVoiceWindow : Window
{
    private const string Script =
        "Hi, this is how I sound when I talk normally. I am reading a few sentences so my computer can learn my voice. "
        + "The quick brown fox jumps over the lazy dog, and nobody seems surprised. "
        + "Is it going to rain tomorrow? I hope not, because I planned a long walk by the river!";

    private const double ShortestSeconds = 5, LongestSeconds = 30;

    private readonly VoiceLibrary _library;
    private readonly string _recording = Path.Combine(Path.GetTempPath(), $"jarvis-voice-{Guid.NewGuid():N}.wav");
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly TextBox _name = new() { Text = "Me", Padding = new Thickness(6) };
    private readonly TextBox _text = new()
    {
        Text = Script, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, FontSize = 16, MinHeight = 120, Padding = new Thickness(10),
    };
    private readonly Button _record = new() { Content = "Record", Padding = new Thickness(16, 8, 16, 8) };
    private readonly Button _choose = new() { Content = "Use a file…", Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(8, 0, 0, 0) };
    private readonly Button _save = new() { Content = "Save", Padding = new Thickness(24, 8, 24, 8), IsEnabled = false, IsDefault = true };
    private readonly ProgressBar _level = new() { Maximum = 1, Height = 6, Margin = new Thickness(0, 12, 0, 0) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

    private VoiceRecorder? _recorder;
    private DateTime _started;
    private string? _source;

    /// <summary>The voice that was added, once the window closes.</summary>
    public Voice? Added { get; private set; }

    /// <param name="library">Where the voice is kept.</param>
    /// <param name="isInCall">You are on a call with Claude now.</param>
    public AddVoiceWindow(VoiceLibrary library, bool isInCall)
    {
        _library = library;
        // A call makes Windows hand out a quieter and duller sound, and Claude answers what you read.
        if (isInCall) _status.Text = "You are on a call with Claude. Hang up before you record: during a call the recording comes out quiet and dull, and the voice will not sound like you.";
        Title = "Add a voice";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), Children = { _record, _choose } };
        var finish = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), Children = { _save } };
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                Label("Name"), _name,
                Label("Read this aloud in a quiet room, at your normal pace. If you use a file instead, replace this with what it says, or clear it."),
                _text, buttons, _level, _status,
                Label("Add only your own voice, or one you have permission to use. Samples stay on this PC."),
                finish,
            },
        };

        _record.Click += (_, _) => ToggleRecording();
        _choose.Click += (_, _) => ChooseFile();
        _save.Click += (_, _) => Save();
        _timer.Tick += (_, _) => ShowProgress();
    }

    private static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 4) };

    private void ToggleRecording()
    {
        if (_recorder is not null)
        {
            StopRecording();
            return;
        }
        try { _recorder = new VoiceRecorder(_recording); }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            _status.Text = "The microphone did not start. Check that it is plugged in and that Windows allows desktop apps to use it.";
            return;
        }
        (_started, _source) = (DateTime.UtcNow, null);
        (_record.Content, _save.IsEnabled, _choose.IsEnabled) = ("Stop", false, false);
        _timer.Start();
    }

    private void StopRecording()
    {
        _timer.Stop();
        _recorder?.Dispose();
        _recorder = null;
        _level.Value = 0;
        (_record.Content, _choose.IsEnabled) = ("Record again", true);

        double seconds = (DateTime.UtcNow - _started).TotalSeconds;
        bool isLongEnough = seconds >= ShortestSeconds;
        _source = isLongEnough ? _recording : null;
        _save.IsEnabled = isLongEnough;
        _status.Text = isLongEnough ? $"Recorded {seconds:0} seconds." : "That was too short. Read the whole text.";
    }

    private void ShowProgress()
    {
        double seconds = (DateTime.UtcNow - _started).TotalSeconds;
        _level.Value = LevelSmoother.Normalize(_recorder?.Peak ?? 0);
        _status.Text = $"Recording… {seconds:0} s";
        if (seconds >= LongestSeconds) StopRecording();
    }

    private void ChooseFile()
    {
        var dialog = new OpenFileDialog { Title = "Choose a recording of one voice, 5 to 30 seconds long", Filter = "Sound|*.wav;*.mp3;*.flac" };
        if (dialog.ShowDialog(this) != true) return;
        _source = dialog.FileName;
        if (_text.Text == Script) _text.Clear();
        _save.IsEnabled = true;
        _status.Text = $"Using {Path.GetFileName(_source)}. Typing exactly what it says makes the copy closer.";
    }

    private void Save()
    {
        if (_source is null) return;
        try
        {
            Added = _library.Add(_name.Text, _source, _text.Text);
            DialogResult = true;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            _status.Text = e.Message;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _recorder?.Dispose();
        File.Delete(_recording);
        base.OnClosed(e);
    }
}
