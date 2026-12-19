using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;
using Jarvis.Audio;
using Jarvis.Core;
using Activity = Jarvis.Core.Activity;
using Forms = System.Windows.Forms;

namespace Jarvis.App;

/// <summary>
/// The tray app: watches for calls and dictation, runs the overlay during them, and reads
/// the replies to dictated prompts aloud.
/// </summary>
public sealed class JarvisApp : System.Windows.Application
{
    private static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jarvis");

    private readonly Settings _settings = Settings.Load();
    private readonly AudioMonitor _monitor = new();
    private readonly TerminalVoice _terminal = new(() => Now, IsRunning);
    private LinkServer _link = null!;
    private VoiceLibrary _voices = null!;
    private SpeechEngine _engine = null!;
    private ReplyVoice _reply = null!;
    private readonly Stopwatch _demoClock = new();
    private readonly DispatcherTimer _demoTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _alertTimer = new() { Interval = TimeSpan.FromSeconds(1.5) }; // Time to answer at once, and not be told.
    private readonly DispatcherTimer _holdTimer = new() { Interval = TimeSpan.FromMilliseconds(30) }; // Looks whether the keys are still down.
    private Shortcut _heldKeys; // What is held down to talk.
    private Forms.NotifyIcon _tray = null!;
    private Action? _noticeClicked; // What a click on the notice shown last does.
    private HotKeys _hotKeys = null!;
    private ShortcutsWindow? _shortcuts;
    private VisualizationWindow? _visualization;
    private bool _isInCall;
    private uint _caller; // The Claude Code process in a call, or 0.
    private double _openingUntil; // While a call is being opened, the rings already show.
    private EventWaitHandle _quit = null!; // The setup program sets it.
    private bool? _manual; // Set by the shortcut; cleared when a call or dictation starts or ends.

    public OverlayWindow Overlay { get; private set; } = null!;

    public bool StartInDemo { get; init; }

    public bool IsSilent { get; init; }

    protected override void OnStartup(StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        string root = FindRoot();
        _voices = new VoiceLibrary(Path.Combine(root, "voice", "builtin"), Path.Combine(root, "voices"));
        _engine = new SpeechEngine(Path.Combine(root, "voice"), Path.Combine(DataFolder, "voice.log"));
        _engine.Failed += () => Dispatcher.BeginInvoke(() => Notify("Jarvis lost its voice",
            $"It will try again at your next dictated prompt. Details: {Path.Combine(DataFolder, "voice.log")}", Forms.ToolTipIcon.Warning));
        _reply = new ReplyVoice(_engine, IsSilent);
        _reply.SpeakingChanged += isSpeaking =>
        {
            _terminal.SetSpeaking(isSpeaking);
            Dispatcher.BeginInvoke(Update);
        };
        Overlay = new OverlayWindow(_settings, Source);
        Overlay.MuteClicked += ToggleMute;
        Overlay.AnswerClicked += GoToAnswer;
        _hotKeys = new HotKeys(action =>
        {
            switch (action)
            {
                case HotKeyAction.Talk: Talk(); break;
                case HotKeyAction.Mute: ToggleMute(); break;
                case HotKeyAction.Hold: HoldToTalk(); break;
                default: ToggleByHand(); break;
            }
        });
        List<Shortcut> taken = ShortcutsWindow.Apply(_settings, _hotKeys);
        _tray = BuildTray();
        if (taken.Count > 0)
            Notify("A shortcut is taken",
                $"Another program already uses {string.Join(" and ", taken)}. Choose another under Shortcuts in Jarvis's menu.", Forms.ToolTipIcon.Info);
        _monitor.CallChanged += isInCall => Dispatcher.BeginInvoke(() =>
        {
            (_isInCall, _manual, _openingUntil) = (isInCall, null, 0);
            Update();
        });
        _monitor.TerminalCallChanged += process =>
        {
            _terminal.SetCalling(process);
            Dispatcher.BeginInvoke(() => _caller = process);
            if (process != 0) _reply.Silence(); // The call has its own voice.
        };
        _monitor.DictationChanged += process =>
        {
            _terminal.SetDictating(process);
            if (process != 0) _reply.Silence(); // Talking interrupts it, as it would a person.
            Dispatcher.BeginInvoke(() =>
            {
                _manual = null;
                Update();
            });
        };
        _quit = new EventWaitHandle(false, EventResetMode.AutoReset, Installer.QuitSignal);
        ThreadPool.RegisterWaitForSingleObject(_quit, (_, _) => Dispatcher.BeginInvoke(Shutdown), null, Timeout.Infinite, executeOnlyOnce: true);
        _monitor.Start();
        _link = new LinkServer(Path.Combine(DataFolder, "link.json"), OnLink);
        LoadVoice();
        _demoTimer.Tick += (_, _) => Update(); // Wakes the hidden overlay for each pretend call.
        _alertTimer.Tick += (_, _) =>
        {
            _alertTimer.Stop();
            if (_settings.IsAlertOn && _terminal.Waiting is var process and not 0) Alert(process);
        };
        _holdTimer.Tick += (_, _) =>
        {
            if (_isInCall && HotKeys.IsDown(_heldKeys)) return;
            _holdTimer.Stop();
            if (_isInCall) _monitor.IsMuted = true;
            Update();
        };
        if (StartInDemo) SetDemo(true);
        base.OnStartup(e);
    }

    private Scene Source()
    {
        if (_demoClock.IsRunning) return DemoCall.At(_demoClock.Elapsed.TotalSeconds);
        AudioReading reading = _monitor.Latest;
        (bool isSpokenTo, Activity activity) = _terminal.Look();
        bool? isMuted = _isInCall ? _monitor.IsMuted : null;
        bool isOpening = Now < _openingUntil;
        if (isOpening) activity = Activity.Thinking;
        return new Scene(
            isMuted == true || (_manual ?? ((_isInCall || isSpokenTo || isOpening) && _settings.IsOverlayOn)), // Never muted out of sight.
            Math.Max(reading.MicPeak, reading.DictationPeak),
            Math.Max(reading.ClaudePeak, _reply.Peak),
            activity,
            _terminal.Jobs,
            isMuted,
            isOpening);
    }

    private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <summary>Starts a call with Claude in a new window, or brings the one you are in to the front.</summary>
    private void Talk()
    {
        if (_caller != 0) ClaudeWindow.BringForward(_caller);
        if (!IsCalling) OpenClaude();
    }

    /// <summary>Tells you that Claude needs an answer: a notice you can click, or a sound if you are in that window already.</summary>
    private void Alert(uint process)
    {
        // Windows plays its own sound with a notice.
        if (!ClaudeWindow.IsInFront(process))
            Notify("Claude needs your answer", "Click here to go to it.", Forms.ToolTipIcon.None, () => ClaudeWindow.BringForward(process));
        else if (!IsSilent) System.Media.SystemSounds.Asterisk.Play();
    }

    private void Notify(string title, string text, Forms.ToolTipIcon icon, Action? clicked = null)
    {
        _noticeClicked = clicked;
        _tray.ShowBalloonTip(8000, title, text, icon);
    }

    private bool IsCalling => _isInCall || Now < _openingUntil;

    private string Folder => Directory.Exists(_settings.CallFolder) ? _settings.CallFolder
        : Installer.IsInstalled ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        : FindRoot();

    private async Task ConnectAsync()
    {
        string? problem = await Task.Run(Installer.ConnectToClaude);
        Notify(problem is null ? "Jarvis is connected to Claude Code" : "Jarvis is not connected",
            problem ?? "Type /jarvis in Claude Code to start a call. Windows that are open already need /reload-plugins once.",
            problem is null ? Forms.ToolTipIcon.Info : Forms.ToolTipIcon.Warning);
    }

    /// <summary>Opens Claude Code in a new window and starts a call there, unless you are in one already.</summary>
    private void OpenClaude()
    {
        bool isCalling = IsCalling; // Two calls would both hear you.
        try
        {
            using Process claude = ClaudeWindow.Start(Folder, isCalling ? null : "/voice call");
            _terminal.Keep((uint)claude.Id);
            _manual = null;
            if (!isCalling) _openingUntil = Now + 20;
            Update();
        }
        catch (Win32Exception)
        {
            Notify("Jarvis could not open Claude", "Check that Claude Code is installed.", Forms.ToolTipIcon.Warning);
        }
    }

    private void OpenClaudeElsewhere()
    {
        using var choice = new Forms.FolderBrowserDialog
        {
            Description = "Where should Claude work?", UseDescriptionForTitle = true, InitialDirectory = Folder,
        };
        if (choice.ShowDialog() != Forms.DialogResult.OK) return;
        RememberFolder(choice.SelectedPath);
        OpenClaude();
    }

    private void ToggleMute()
    {
        if (!_isInCall) return;
        _monitor.IsMuted = !_monitor.IsMuted;
        Update();
    }

    /// <summary>Lets the call hear you for as long as the shortcut is held down, and mutes it when you let go.</summary>
    private void HoldToTalk()
    {
        if (!_isInCall || _hotKeys[HotKeyAction.Hold] is not { } keys) return;
        _heldKeys = keys;
        _monitor.IsMuted = false;
        _holdTimer.Start();
        Update();
    }

    /// <summary>Brings the window forward where Claude waits for your answer.</summary>
    private void GoToAnswer()
    {
        if (_terminal.Waiting is var process and not 0) ClaudeWindow.BringForward(process);
    }

    private void ChooseShortcuts()
    {
        if (_shortcuts is null)
        {
            _shortcuts = new ShortcutsWindow(_settings, _hotKeys);
            _shortcuts.Closed += (_, _) => _shortcuts = null;
            _shortcuts.Show();
        }
        _shortcuts.Activate();
    }

    private void ChooseVisualization()
    {
        if (_visualization is null)
        {
            _visualization = new VisualizationWindow(_settings, Overlay.ApplyVisual);
            _visualization.Closed += (_, _) => _visualization = null;
            _visualization.Show();
        }
        _visualization.Activate();
    }

    private void RememberFolder(string? folder)
    {
        if (folder is null || folder == _settings.CallFolder) return;
        _settings.CallFolder = folder;
        _settings.Save();
    }

    /// <summary>The folder that holds voice/: this program's own, or one above wherever it was built to.</summary>
    private static string FindRoot()
    {
        var own = new DirectoryInfo(AppContext.BaseDirectory);
        for (DirectoryInfo? folder = own; folder is not null; folder = folder.Parent)
        {
            string voice = Path.Combine(folder.FullName, "voice");
            // Programs are run from there. Higher up, such as at the top of a drive, someone else who uses this PC may have put one.
            if (File.Exists(Path.Combine(voice, "speech.py")) && (folder == own || IsYours(voice))) return folder.FullName;
        }
        return AppContext.BaseDirectory;
    }

    /// <summary>Whether a folder was made by you or by an administrator.</summary>
    private static bool IsYours(string folder)
    {
        try
        {
            var owner = (SecurityIdentifier?)new DirectoryInfo(folder).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier));
            return owner is not null && (owner == WindowsIdentity.GetCurrent().User
                || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || owner.IsWellKnown(WellKnownSidType.LocalSystemSid));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private bool IsReadAloud => _settings.IsVoiceOn && _engine.IsInstalled;

    /// <summary>Gets the chosen voice ready, which takes a while, before it is needed.</summary>
    private void LoadVoice()
    {
        if (IsReadAloud && _voices.Find(_settings.Voice) is { } voice) _engine.Use(voice);
    }

    private void ChooseVoice(string name)
    {
        _settings.Voice = name;
        _settings.Save();
        LoadVoice();
        if (IsReadAloud) _reply.Say("This is how I sound.");
        if (_isInCall) Notify("The call keeps its own voice", $"{name} will read the replies to dictated prompts aloud.", Forms.ToolTipIcon.Info);
    }

    private void AddVoice()
    {
        var window = new AddVoiceWindow(_voices, _isInCall);
        if (window.ShowDialog() == true && window.Added is { } voice) ChooseVoice(voice.Name);
    }

    /// <summary>An event from the Claude Code add-on, on a background thread.</summary>
    private LinkReply OnLink(LinkEvent e)
    {
        var reply = new LinkReply();
        switch (e.Type)
        {
            case "prompt" when _terminal.Prompt(e.Session, e.Process):
                reply = new LinkReply(IsSpoken: true, IsReadAloud);
                if (!IsReadAloud) break;
                if (!_engine.IsRunning) LoadVoice();
                _reply.Begin(e.Session);
                break;
            case "text" when e.Text is not null:
                _reply.Add(e.Session, e.Text);
                break;
            case "keep":
                _terminal.Keep(e.Process);
                Dispatcher.BeginInvoke(() => _manual = null);
                break;
            case "turn":
                if (e.IsKept) _terminal.Keep(e.Process, isReminder: true);
                if (!_terminal.Turn(e.Session, e.Process, e.Jobs)) break;
                // Never a share: whoever sent this would choose a server for Windows to sign in to.
                if (CallFolder.IsOnDrive(e.Folder) && Directory.Exists(e.Folder)) Dispatcher.BeginInvoke(() => RememberFolder(e.Folder));
                // Followed, but not read: a call speaks for itself, and typed prompts are answered in writing.
                reply = new LinkReply(IsSpoken: true, IsKept: _terminal.IsKept(e.Process));
                break;
            case "start":
                _terminal.Start(e.Session);
                _terminal.SetJobs(e.Session, e.Jobs);
                break;
            case "jobs":
                _terminal.SetJobs(e.Session, e.Jobs);
                break;
            case "status":
                if (!_terminal.SetActivity(e.Session, e.Status == "waiting" ? Activity.Waiting : Activity.Thinking)) break;
                Dispatcher.BeginInvoke(() =>
                {
                    _alertTimer.Stop(); // A new question gets the whole time again.
                    _alertTimer.Start();
                });
                break;
            case "done" or "end":
                _reply.Finish(e.Session, e.IsAborted || e.Type == "end");
                _terminal.Finish(e.Session, e.Jobs);
                break;
        }
        Dispatcher.BeginInvoke(Update);
        return reply with { State = Overlay.State.ToString() };
    }

    private static bool IsRunning(uint process)
    {
        try
        {
            using var found = Process.GetProcessById((int)process);
            return !found.HasExited;
        }
        catch (ArgumentException) { return false; }
        catch (Win32Exception) { return true; } // It exists but is off limits.
    }

    /// <summary>Starts the overlay if it is needed. It stops by itself when it is not.</summary>
    private void Update()
    {
        if (Source().IsShown) Overlay.Run();
    }

    private void ToggleByHand()
    {
        _manual = !Source().IsShown;
        Update();
    }

    private void SetDemo(bool isOn)
    {
        if (isOn) _demoClock.Restart();
        else _demoClock.Reset();
        _demoTimer.IsEnabled = isOn;
        Update();
    }

    private Forms.NotifyIcon BuildTray()
    {
        var overlay = Toggle("Show the rings", _settings.IsOverlayOn, isOn =>
        {
            _settings.IsOverlayOn = isOn;
            _settings.Save();
            Update();
        });
        var move = Toggle("Move and resize", false, isOn => Overlay.IsMovable = isOn);
        Overlay.MoveDone += () => move.Checked = false;
        Overlay.Held += () => move.Checked = true;
        var demo = Toggle("Demo", StartInDemo, SetDemo);
        var startup = Toggle("Start with Windows", StartWithWindows.IsOn, isOn => StartWithWindows.IsOn = isOn);
        var alert = Toggle("Tell me when Claude needs an answer", _settings.IsAlertOn, isOn =>
        {
            _settings.IsAlertOn = isOn;
            _settings.Save();
        });
        var aloud = Toggle("Read replies aloud", IsReadAloud, isOn =>
        {
            _settings.IsVoiceOn = isOn;
            _settings.Save();
            if (isOn) LoadVoice();
            else
            {
                _reply.Silence();
                _engine.Dispose(); // Gives the graphics memory back.
            }
        });
        var voice = new Forms.ToolStripMenuItem("Voice");
        voice.DropDownItems.Add(""); // Something to open; the list is filled in each time.
        voice.DropDownOpening += (_, _) => FillVoices(voice.DropDownItems);
        var setUpVoice = new Forms.ToolStripMenuItem("Set up reading aloud…", null, (_, _) => Installer.SetUpVoice(FindRoot()));
        var connect = new Forms.ToolStripMenuItem("Connect to Claude Code", null, (_, _) => _ = ConnectAsync()) { Visible = Installer.IsInstalled };
        var talk = new Forms.ToolStripMenuItem("Talk to Claude", null, (_, _) => Talk());
        var mute = new Forms.ToolStripMenuItem("Mute", null, (_, _) => ToggleMute());
        var show = new Forms.ToolStripMenuItem("Show or hide the rings now", null, (_, _) => ToggleByHand());

        var menu = new Forms.ContextMenuStrip();
        menu.Opening += (_, _) =>
        {
            string Keys(HotKeyAction action) => _hotKeys[action] is { } keys ? $" ({keys})" : "";
            talk.Text = (_isInCall ? "Show the call" : "Talk to Claude") + Keys(HotKeyAction.Talk);
            mute.Text = "Mute" + Keys(HotKeyAction.Mute);
            show.Text = "Show or hide the rings now" + Keys(HotKeyAction.Show);
            (mute.Enabled, mute.Checked) = (_isInCall, _monitor.IsMuted);
            // The voice can be set up while Jarvis is running.
            aloud.Visible = voice.Visible = _engine.IsInstalled;
            aloud.Checked = IsReadAloud;
            setUpVoice.Visible = !_engine.IsInstalled && Installer.CanReadAloud;
        };
        var open = new Forms.ToolStripMenuItem("New Claude session", null, (_, _) => OpenClaude());
        menu.Opening += (_, _) => open.ToolTipText = $"Opens in {Folder}";
        menu.Items.AddRange([
            open, new Forms.ToolStripMenuItem("New Claude session in…", null, (_, _) => OpenClaudeElsewhere()),
            new Forms.ToolStripSeparator(),
            talk, mute, show,
            new Forms.ToolStripSeparator(),
            overlay, alert, aloud, voice, setUpVoice,
            new Forms.ToolStripMenuItem("Visualization…", null, (_, _) => ChooseVisualization()),
            new Forms.ToolStripSeparator(),
            move, new Forms.ToolStripMenuItem("Shortcuts…", null, (_, _) => ChooseShortcuts()), connect, demo, startup,
            new Forms.ToolStripSeparator(),
            new Forms.ToolStripMenuItem("Quit", null, (_, _) => Shutdown()),
        ]);
        var icon = new Forms.NotifyIcon { Icon = TrayIcon.Create(), Text = "Jarvis", ContextMenuStrip = menu, Visible = true };
        icon.DoubleClick += (_, _) => OpenClaude();
        icon.BalloonTipClicked += (_, _) => _noticeClicked?.Invoke();
        return icon;
    }

    private void FillVoices(Forms.ToolStripItemCollection items)
    {
        string? current = _voices.Find(_settings.Voice)?.Name;
        items.Clear();
        foreach (Voice voice in _voices.List())
            items.Add(new Forms.ToolStripMenuItem(voice.Name, null, (_, _) => ChooseVoice(voice.Name)) { Checked = voice.Name == current });
        items.Add(new Forms.ToolStripSeparator());
        items.Add(new Forms.ToolStripMenuItem("Add a voice…", null, (_, _) => AddVoice()));
        items.Add(new Forms.ToolStripMenuItem("Open my voices folder", null, (_, _) =>
        {
            Directory.CreateDirectory(_voices.OwnFolder);
            Process.Start(new ProcessStartInfo(_voices.OwnFolder) { UseShellExecute = true });
        }));
    }

    private static Forms.ToolStripMenuItem Toggle(string text, bool isOn, Action<bool> changed)
    {
        var item = new Forms.ToolStripMenuItem(text) { CheckOnClick = true, Checked = isOn };
        item.CheckedChanged += (_, _) => changed(item.Checked);
        return item;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray.Visible = false;
        _tray.Dispose();
        _hotKeys.Dispose();
        _link.Dispose();
        _reply.Dispose();
        _monitor.Dispose();
        base.OnExit(e);
    }
}
