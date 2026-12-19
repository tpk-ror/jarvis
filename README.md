# Jarvis

**Glowing rings and a voice for Claude Code on Windows.** They follow your voice calls and dictation,
and show when Claude listens, thinks, works and talks.

<p align="center">
  <img src="docs/jarvis.webp" width="880" alt="A pretend call. The rings light up cyan while you ask Claude to fix the tests, gain a yellow ring for each task, turn red when Claude needs an answer, glow amber while it talks, and fade away when you say: end call.">
</p>

<p align="center">
  <a href="#install"><b>Install</b></a> ·
  <a href="#using-it"><b>Using it</b></a> ·
  <a href="#without-the-app"><b>Without the app</b></a> ·
  <a href="#voices"><b>Voices</b></a> ·
  <a href="#privacy"><b>Privacy</b></a>
</p>

To try it, type these in Claude Code; the second one fetches the app:

    /plugin install jarvis --marketplace tpk-ror/jarvis
    /jarvis install
    /jarvis

## What you see

- **Dictating in a terminal** (`/voice hold` or `/voice tap`): rings follow your voice, show what
  Claude is doing, and the reply is read aloud in a voice you choose. Start dictating again to
  interrupt. Typed prompts stay silent.
- **On a call in a terminal** (`/voice call`): the rings stay up for the whole call and follow
  you, Claude's voice and the work going on in that terminal. The call keeps its own voice;
  Jarvis reads nothing aloud, so you never hear two.
- **In a session you open through Jarvis** (`/jarvis`, the shortcut or the tray icon): the rings
  come up at once and also show Claude working on what you type. Ctrl+Alt+J hides them in the
  meantime.
- **When the call ends**, because you say "end call", hang up or close the session, the rings go.
  Jarvis stays in the tray, ready for the next one.
- **Without the Jarvis app**, or outside Windows: `/jarvis` shows simpler rings in a panel inside
  Claude Code. See [Without the app](#without-the-app).
- **In the Claude desktop app:** the rings appear during voice calls. This is not confirmed on
  a real call yet, and Claude keeps its own voice there.

| | Rings | Meaning |
|:-:|---|---|
| <img src="docs/listening.png" width="120" alt=""> | Cyan bars pointing inward | You are talking |
| <img src="docs/thinking.png" width="120" alt=""> | Two arcs chasing each other | Claude is thinking |
| <img src="docs/waiting.png" width="120" alt=""> | Closed red ring, standing still | Claude needs your answer in the terminal |
| <img src="docs/talking.png" width="120" alt=""> | Amber bars pointing outward | Claude is talking |
| <img src="docs/working.png" width="120" alt=""> | Yellow rings around the outside | One for each thing Claude is working on, up to four |

A yellow ring stands for a request you made, a step running beside others, or a command or agent
left running in the background. They stay while anyone talks, so you can see that work goes on.

Put the mouse over the rings to read what they show, such as "Thinking, 2 tasks running".

When Claude has needed your answer for a moment, Jarvis tells you: with a notification that takes you
to that window when you click it, or with a sound if you are in that window already. This works in
the sessions the rings follow. Turn it off with **Tell me when Claude needs an answer** in the menu.

### Choose how it looks

There are eight styles. They all show the same things, each in its own way: your voice, Claude's
voice, thinking, a question for you and each task. Choose one under **Visualization** in Jarvis's menu.

<p align="center">
  <img src="docs/styles.webp" width="880" alt="The eight styles side by side, in step with one pretend call: cyan while you talk, yellow marks for each task while Claude thinks, red when Claude needs your answer, and amber while Claude talks.">
</p>

| Style | What it looks like |
|---|---|
| **Reactor** | The original rings |
| **Dashboard** | Lines from left to right |
| **Globe** | A turning sphere of lights |
| **Helix** | Your strand and Claude's, wound together |
| **Hive** | A honeycomb that lights up |
| **Matrix** | Glyph rain, read like a terminal |
| **Mind map** | Ideas branching from one center |
| **Aperture** | An iris that opens to listen |

Version 1.2.0 has Reactor and Dashboard. The other six come with the next release.

## Using it

| | Shortcut | With the mouse |
|---|---|---|
| Open a new Claude session and talk to it | | Double-click the tray icon, or use its menu |
| Talk to Claude, or show the call you are in | Ctrl+Alt+T | Jarvis's menu in the tray |
| Talk to Claude in the terminal you are in | type `/jarvis` | |
| Show the rings in a panel in the terminal, or close it | type `/jarvis panel` | |
| Choose what Claude calls you | say "call me Sam", or type `/jarvis name Sam` | |
| Mute a call, and unmute it | Ctrl+Alt+M | Click the middle of the rings |
| Talk on a call that is muted otherwise | Hold Ctrl+Alt+H | |
| Go to the window where Claude needs your answer | | Click the middle of the red ring |
| Move and resize the rings | | Hold the middle of the rings |
| Show or hide the rings | Ctrl+Alt+J | Jarvis's menu in the tray |
| Change how Jarvis looks | | **Visualization** in Jarvis's menu |

Choose other shortcuts, or turn them off, under **Shortcuts** in the menu.

- **New sessions** open in the folder of your last call and start a call. If you are in a call
  already, the new one opens without; type `/jarvis` there once you have hung up. **New Claude
  session in…** asks for another folder first, which is then used from there on.
- **Talking** opens Claude Code in a new window, in that same folder, and starts a call.
- **`/jarvis`** starts the call in the Claude Code session you type it in, and Jarvis too if it is
  not running. `/jarvis hangup` ends the call, and `/jarvis install` fetches the app.
- **Your name:** Claude uses the one you choose in every session, until you change it. `/jarvis name`
  shows it and `/jarvis name reset` forgets it. The voice on a call is a separate assistant that
  Jarvis cannot instruct, so it may start with the name on your Claude account and pick up the new
  one from Claude's first reply. To change it there too, edit your name in your settings on claude.ai.
- **Muting** works on calls in a terminal and in the desktop app. Claude then hears silence, goes on
  working and can still talk to you; other programs still hear the microphone. The rings show
  "Muted" until you unmute or hang up.
- **Holding to talk** is for a room with other voices in it. Claude hears you while you hold the
  shortcut down, and the call is muted from the moment you let go. Ctrl+Alt+M ends that.
- **When Claude needs your answer**, the button in the middle takes you to its window. While you
  are muted it unmutes instead, as always.
- **Moving and resizing** puts a box around the rings. Drag a corner or side to resize, drag the
  middle to move, then press **Done**.
- **Visualization** opens a window where you choose how Jarvis looks: one of the
  [styles](#choose-how-it-looks), the four colors, the bar length, the speed, the glow and how dark
  the background is. A pretend call shows each choice at once, and **Back to the original** undoes
  them all.
- The button in the middle appears when the mouse is over the rings. Clicks anywhere else on them
  go to the window underneath.

**Ask Claude to look at your screen** and it takes one picture of the monitor your mouse is on,
answers, and deletes the picture.

## Install

You need 64-bit Windows 10 or 11 and [Claude Code](https://code.claude.com/docs/en/overview). No
admin rights are needed.

### From Claude Code

1. In a terminal, start Claude Code and type

       /plugin install jarvis --marketplace tpk-ror/jarvis

   Answer `y` to add the marketplace, and choose to install it for yourself. If `/jarvis` is not
   known afterwards, type `/reload-plugins`.
2. Type `/jarvis install`. Your browser fetches the Jarvis app; open it and press **Install**.
3. Type `/jarvis` to start a call, with the rings.

### Without the app

Step 1 and `/jarvis` are enough if you cannot or do not want to install a program. The rings then
appear in a panel: beside the conversation in Claude Code's fullscreen layout, and above the prompt
otherwise. They show when Claude thinks, answers, waits for you and works on several things, and the
panel closes when the call ends.

The panel cannot hear, so its rings do not follow anyone's voice, and Claude may still be talking
when it says "Ready". Above the prompt, a question from Claude takes its place until you answer.
Reading aloud, muting, the shortcuts and the tray icon need the app.

### Or with the setup program

1. Download **[Jarvis-Setup.exe](https://github.com/tpk-ror/jarvis/releases/latest/download/Jarvis-Setup.exe)**,
   open it and press **Install**. It connects itself to Claude Code, so step 1 above is not needed.
2. In Claude Code, type `/jarvis`, or press Ctrl+Alt+T anywhere. Claude Code windows that were
   already open need `/reload-plugins` first.

### If Windows warns you

Windows may say it protected your PC, because the program is new and not signed. Choose **More
info**, then **Run anyway**. To be sure of the file first, compare its SHA-256 with the one on the
[release page](https://github.com/tpk-ror/jarvis/releases/latest):

    Get-FileHash Jarvis-Setup.exe

If Windows offers no way to run it, Smart App Control or your organization blocks programs that are
not signed. Use Jarvis [without the app](#without-the-app) there.

Run a newer setup program to update. Remove Jarvis under **Settings > Apps**.

### Or build it yourself

    pwsh scripts/publish.ps1        # builds dist\Jarvis.App.exe; needs the .NET 10 SDK
    pwsh scripts/setup-voice.ps1    # optional: the voice, about 10 GB, needs an NVIDIA GPU
    claude plugin install jarvis --marketplace "$PWD\claude-code"   # the add-on, for every terminal
    dist\Jarvis.App.exe

`pwsh scripts/make-installer.ps1` makes the setup program.

## The tray icon

Jarvis lives in the system tray. Right-click it to choose or add a voice, turn reading aloud
off, or start it with Windows.

Reading replies aloud is optional. Tick it in the setup program, or choose **Set up reading aloud**
in the menu later. The voice takes about half a minute to load and then keeps roughly 3 GB of graphics memory.
Turning off "Read replies aloud" gives it back.

## Voices

Choose **Voice > Add a voice** and read a short text, or use a recording of 5 to 30 seconds.
Add only your own voice, or one you have permission to use. Samples stay in `voices/`, which
git ignores. The built-in voice, Butler, was made from a written description, not from a person.

## Privacy

- The rings read Windows' level meters and record nothing. Jarvis records only while you add a voice.
- Voices are made on this PC. Nothing is sent to a speech service by Jarvis.
- The Claude Code add-on talks to Jarvis over an address that only this PC can reach, and that
  needs a secret from `%APPDATA%\Jarvis\link.json`, a file only your account can open. It sends
  reply text only for dictated prompts; for calls it reports only whether Claude is busy, waiting
  or done, how many things it is working on, and in which folder.
- Muting uses Windows' own volume setting for Claude. If Jarvis is ended by force while you are
  muted, Claude stays muted until Jarvis runs again.
- The name you choose is kept on this PC by the add-on, and is sent to Claude as part of its instructions.
- The folder for new sessions and calls is kept in `%APPDATA%\Jarvis\settings.json`.
- Claude takes a picture of your screen only when you ask it to look. Everything on that screen
  is then sent to Claude as part of the conversation, so close anything private first.
- For dictated prompts the add-on also tells Claude that the reply will be heard, so it answers
  in short plain sentences. This note is not shown in the conversation.

## Security

Found a way to make Jarvis do something it should not? Please report it privately; see
[SECURITY.md](SECURITY.md). The voice engine's Python packages are installed from
[a list](voice/requirements.txt) with the hash of every file, and its model at one fixed state.

## License

[MIT](LICENSE). The voice engine and its models are downloaded by the setup scripts and have
licenses of their own. This is a personal project, not connected with Anthropic, Marvel or Disney.
Ideas for later are in the [backlog](BACKLOG.md).

## Check

    dotnet test --project tests/Jarvis.Core.Tests
    claude plugin test claude-code/jarvis            # the add-on
    pwsh scripts/check-overlay.ps1                  # the real window: click-through, focus, hotkey
    pwsh scripts/check-voice.ps1                    # a dictated exchange and a call, at no volume
    dist\Jarvis.App.exe --snapshot shots             # a picture of every state, in each style
    dist\Jarvis.App.exe --measure timing.txt 30      # frame rate
    dotnet run --project tools/ReadmePictures       # makes the pictures above again; needs ffmpeg

## Where things are

- `src/Jarvis.Core`: call detection, the spoken exchange, reply text to sentences, overlay states
- `src/Jarvis.Audio`: Windows audio sessions, playback, recording
- `src/Jarvis.App`: the overlay, tray, shortcuts and voice engine control
- `voice/speech.py`: the voice engine, [Qwen3-TTS](https://github.com/QwenLM/Qwen3-TTS) run by
  [faster-qwen3-tts](https://github.com/andimarafioti/faster-qwen3-tts)
- `claude-code/jarvis`: the Claude Code add-on. Claude Code reads it from here, so edits apply
  after `/reload-plugins`
- `tools/AudioProbe`: logs what Windows reports, for tuning detection
- `tools/ReadmePictures`: plays a pretend call through the real drawing code, for `docs/`
- `scripts/setup-calls.ps1`: installs [RVC](https://github.com/RVC-Project/Retrieval-based-Voice-Conversion-WebUI)
  for changing Claude's voice in desktop calls. It is not connected to Jarvis yet.

What counts as Claude is decided in `src/Jarvis.Core/ClaudePrograms.cs`.
