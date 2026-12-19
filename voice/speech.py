"""Jarvis's voice. Reads requests from stdin and writes audio to stdout, one JSON object a line.

In:   {"voice": {"audio": "reference.wav", "text": "what it says, or null"}}
      {"say": "A sentence.", "id": 1}
      {"stop": true}                      forget everything not said yet
Out:  {"event": "ready"}                  a voice is loaded and warm
      {"event": "audio", "id": 1, "pcm": "..."}   base64, 24 kHz mono, 16-bit
      {"event": "end", "id": 1}
      {"event": "error", "message": "..."}

It ends when stdin closes, so it never outlives Jarvis.
"""
import base64
import json
import os
import queue
import sys
import threading

# Libraries print progress to stdout. Keep the real one for messages and send theirs to stderr.
messages = os.fdopen(os.dup(1), "w", encoding="utf-8", newline="\n")
os.dup2(2, 1)

# Read requests from a private copy of stdin and leave an empty one in its place. On Windows,
# loading a library can hang for good while another thread is waiting on the shared one.
incoming = os.fdopen(os.dup(0), "r", encoding="utf-8")
os.dup2(os.open(os.devnull, os.O_RDONLY), 0)

RATE = 24000
CHUNK = 4  # Steps of speech per piece: about a third of a second, so talk starts quickly.

requests = queue.Queue()
turn = 0  # Goes up at every stop; work from an earlier turn is dropped.


def send(event, **fields):
    messages.write(json.dumps({"event": event, **fields}) + "\n")
    messages.flush()


def listen():
    global turn
    for line in incoming:
        request = json.loads(line)
        if request.get("stop"):
            turn += 1
        else:
            requests.put((turn, request))
    os._exit(0)


# Listen before the slow imports, so closing Jarvis ends this even while it is loading.
threading.Thread(target=listen, daemon=True).start()

import numpy as np  # noqa: E402
import torch  # noqa: E402
from faster_qwen3_tts import FasterQwen3TTS  # noqa: E402


def speak(model, voice, text):
    """Yields 16-bit audio as it is generated."""
    has_text = bool(voice["text"])
    for audio, rate, _ in model.generate_voice_clone_streaming(
        text=text,
        language="English",
        ref_audio=voice["audio"],
        ref_text=voice["text"] or "",
        xvec_only=not has_text,  # Without the words of the sample, copy the sound of the voice alone.
        chunk_size=CHUNK,
    ):
        assert rate == RATE, rate
        samples = np.asarray(audio, dtype=np.float32).reshape(-1)
        yield (np.clip(samples, -1, 1) * 32767).astype("<i2").tobytes()


def main(model_folder):
    model = FasterQwen3TTS.from_pretrained(model_folder, device="cuda", dtype=torch.bfloat16)
    voice = None

    while True:
        asked_in, request = requests.get()
        try:
            if "voice" in request:
                candidate = request["voice"]
                # The first sentence with a voice is slow, so say it now, to nobody.
                for _ in speak(model, candidate, "Hello, I am ready when you are."):
                    pass
                voice = candidate
                send("ready")
            elif asked_in == turn and voice is not None:
                for pcm in speak(model, voice, request["say"]):
                    if asked_in != turn:
                        break
                    send("audio", id=request["id"], pcm=base64.b64encode(pcm).decode("ascii"))
                send("end", id=request["id"])
            elif "say" in request:
                send("end", id=request["id"])
        except Exception as error:  # One bad sentence or voice must not silence the rest.
            send("error", message=f"{type(error).__name__}: {error}")
            if "say" in request:
                send("end", id=request["id"])


if __name__ == "__main__":
    main(sys.argv[1])
