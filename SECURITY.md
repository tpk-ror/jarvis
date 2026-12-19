# Security

## Reporting a problem

Please do not open a public issue for something that could be used against people who run Jarvis.
Report it privately instead: on the repository's **Security** tab, choose **Report a vulnerability**.
Say what you did, what happened and which version you used. You will get an answer there.

Fixes go into the next release. Only the latest release of the app and of the add-on is kept up.

## What Jarvis relies on

- **The link between the add-on and the app** listens only on this PC's own address
  (`127.0.0.1` and `::1`), so other computers cannot reach it. Every request needs a secret, made
  anew each time Jarvis starts and kept in `%APPDATA%\Jarvis\link.json`, which only your Windows
  account can open. Requests from web pages are refused.
- **Other programs running under your own Windows account are trusted.** They could read that
  file, as they could read anything else of yours. Jarvis does not try to stop them.
- **The setup program is not signed.** Compare its SHA-256 with the one on the release page before
  you run it; the README says how.
- **The voice for reading aloud** is installed from `voice/requirements.txt`, which holds the hash
  of every file, and its model is fetched at one fixed state. PyTorch and the other packages in
  that list have known weaknesses of their own from time to time. The engine reads only that
  model and the voice samples on your PC, and is given no file from anyone else.
- **Looking at your screen** happens only when you ask Claude to, and the picture then goes to
  Claude as part of the conversation.
