# Jarvis

Glowing rings and a voice for Claude Code on Windows. They follow your voice calls and dictation,
and show when Claude listens, thinks, works and talks.

- **Dictating in a terminal** (`/voice hold` or `/voice tap`): rings follow your voice, show what
  Claude is doing, and the reply is read aloud in a voice you choose. Start dictating again to
  interrupt. Typed prompts stay silent.
- **On a call in a terminal** (`/voice call`): the rings stay up for the whole call and follow
  you, Claude's voice and the work going on in that terminal. The call keeps its own voice;
  Jarvis reads nothing aloud, so you never hear two.
- **In the Claude desktop app:** the rings appear during voice calls. This is not confirmed on
  a real call yet, and Claude keeps its own voice there.

| Rings | Meaning |
|---|---|
| Cyan bars pointing inward | You are talking |
| Two arcs chasing each other | Claude is thinking |
| Closed red ring, standing still | Claude needs your answer in the terminal |
| Amber bars pointing outward | Claude is talking |
| Yellow rings around the outside | One for each thing Claude is working on, up to four |

A yellow ring stands for a request you made, a step running beside others, or a command or agent
left running in the background. They stay while anyone talks, so you can see that work goes on.

## Using it

| | Shortcut | With the mouse |
|---|---|---|
| Talk to Claude, or show the call you are in | Ctrl+Alt+T | Jarvis's menu in the tray |
| Talk to Claude in the terminal you are in | type `/jarvis` | |
| Mute a call, and unmute it | Ctrl+Alt+M | Click the middle of the rings |
| Move and resize the rings | | Hold the middle of the rings |
| Show or hide the rings | Ctrl+Alt+J | Jarvis's menu in the tray |

Choose other shortcuts, or turn them off, under **Shortcuts** in the menu.

- **Talking** opens Claude Code in a new window, in the folder of your last call, and starts a call.
- **`/jarvis`** starts the call in the Claude Code session you type it in, and Jarvis too if it is
  not running. `/jarvis hangup` ends the call.
- **Muting** works on calls in a terminal and in the desktop app. Claude then hears silence, goes on
  working and can still talk to you; other programs still hear the microphone. The rings show
  "Muted" until you unmute or hang up.
- **Moving and resizing** puts a box around the rings. Drag a corner or side to resize, drag the
  middle to move, then press **Done**.
- The button in the middle appears when the mouse is over the rings. Clicks anywhere else on them
  go to the window underneath.

**Ask Claude to look at your screen** and it takes one picture of the monitor your mouse is on,
answers, and deletes the picture.

## Set up

    pwsh scripts/publish.ps1        # builds dist\Jarvis.App.exe; needs the .NET 10 SDK
    pwsh scripts/setup-voice.ps1    # the voice: about 10 GB with its Python packages, needs an NVIDIA GPU
    claude plugin install jarvis --marketplace "$PWD\claude-code"   # the add-on, for every terminal
    dist\Jarvis.App.exe

Sessions that were already open need `/reload-plugins` to pick up the add-on. Without it the
rings still follow voices, but not what Claude is doing, and nothing is read aloud.

Jarvis lives in the system tray. Right-click it to choose or add a voice, turn reading aloud
off, or start it with Windows.

The voice takes about half a minute to load and then keeps roughly 3 GB of graphics memory.
Turning off "Read replies aloud" gives it back.

## Voices

Choose **Voice > Add a voice** and read a short text, or use a recording of 5 to 30 seconds.
Add only your own voice, or one you have permission to use. Samples stay in `voices/`, which
git ignores. The built-in voice, Butler, was made from a written description, not from a person.

## Privacy

- The rings read Windows' level meters and record nothing. Jarvis records only while you add a voice.
- Voices are made on this PC. Nothing is sent to a speech service by Jarvis.
- The Claude Code add-on talks to Jarvis over a local address that needs a secret from
  `%APPDATA%\Jarvis\link.json`. It sends reply text only for dictated prompts; for calls it
  reports only whether Claude is busy, waiting or done, and how many things it is working on.
- Muting uses Windows' own volume setting for Claude. If Jarvis is ended by force while you are
  muted, Claude stays muted until Jarvis runs again.
- The folder of your last call is kept in `%APPDATA%\Jarvis\settings.json`, for starting the next.
- Claude takes a picture of your screen only when you ask it to look. Everything on that screen
  is then sent to Claude as part of the conversation, so close anything private first.
- For dictated prompts the add-on also tells Claude that the reply will be heard, so it answers
  in short plain sentences. This note is not shown in the conversation.

## License

[MIT](LICENSE). The voice engine and its models are downloaded by the setup scripts and have
licenses of their own. This is a personal project, not connected with Anthropic, Marvel or Disney.
Ideas for later are in the [backlog](BACKLOG.md).

## Check

    dotnet test --project tests/Jarvis.Core.Tests
    claude plugin test claude-code/jarvis            # the add-on
    pwsh scripts/check-overlay.ps1                  # the real window: click-through, focus, hotkey
    pwsh scripts/check-voice.ps1                    # a dictated exchange and a call, at no volume
    dist\Jarvis.App.exe --snapshot shots             # a picture of every state
    dist\Jarvis.App.exe --measure timing.txt 30      # frame rate

## Where things are

- `src/Jarvis.Core`: call detection, the spoken exchange, reply text to sentences, overlay states
- `src/Jarvis.Audio`: Windows audio sessions, playback, recording
- `src/Jarvis.App`: the overlay, tray, shortcuts and voice engine control
- `voice/speech.py`: the voice engine, [Qwen3-TTS](https://github.com/QwenLM/Qwen3-TTS) run by
  [faster-qwen3-tts](https://github.com/andimarafioti/faster-qwen3-tts)
- `claude-code/jarvis`: the Claude Code add-on. Claude Code reads it from here, so edits apply
  after `/reload-plugins`
- `tools/AudioProbe`: logs what Windows reports, for tuning detection
- `scripts/setup-calls.ps1`: installs [RVC](https://github.com/RVC-Project/Retrieval-based-Voice-Conversion-WebUI)
  for changing Claude's voice in desktop calls. It is not connected to Jarvis yet.

What counts as Claude is decided in `src/Jarvis.Core/ClaudePrograms.cs`.
