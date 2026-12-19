# Backlog

## Listen only to the person who is calling

On a call, Claude also hears the television, the family and the room. Learn one person's voice from
a short sample, and let only that voice through.

- **Privacy comes first, because a voice print identifies someone.** It must be off until switched
  on, made only from the voice of a person who agrees, kept on this PC and deleted with one click.
  Other people's voices are only to be left out, never recognized or stored.
- **What makes it hard:** Claude Code takes the sound straight from the microphone, and Jarvis only
  sees how loud it is. The filtered sound would have to reach Claude through a virtual microphone,
  chosen as the input in Windows, and add so little delay that talking still feels natural.
- **Others have done it:** [jarvis-plugin](https://github.com/civitas-cerebrum/jarvis-plugin) checks
  each piece of speech against one enrolled voice and removes noise, all on the PC. It listens by
  itself instead of using Claude Code's own calls.
- **Try first:** Windows' own Voice Focus, where the PC has it, or a headset. Both cut background
  noise without learning anyone's voice. Muting between sentences works today.
