"""Cook the CC0 source subset described in Assets/Music/Village/README.md."""
import json
from pathlib import Path
import re
import subprocess
import sys
import wave

import numpy as np

RATE = 24000
SOURCE = Path(sys.argv[1])
DEST = Path(__file__).resolve().parents[1] / "TinyFarm/Assets/Music/Village"
DEST.mkdir(exist_ok=True, parents=True)
DRUMS = {"bdrum3_mp_1": 36, "HighBongo1": 60, "LowBongo1": 61,
         "tambourine_down_2": 54, "tambourine_down_3": 54, "shake1": 82, "shake2": 82}


def decode(path):
    data = subprocess.check_output(["ffmpeg", "-v", "error", "-i", str(path),
                                    "-ar", str(RATE), "-ac", "1", "-f", "f32le", "pipe:1"])
    signal = np.frombuffer(data, "<f4")
    onset = np.argmax(abs(signal) > .055 * max(abs(signal)))
    return signal[max(0, onset - 130):]


def synth(name, root):
    t = np.arange(RATE * 3) / RATE
    phase = 2 * np.pi * 440 * 2 ** ((root - 69) / 12) * t
    if name == "Accordion":
        # A pair of slightly detuned free reeds with a slow bellows swell.
        def rank(p):
            return sum(level * np.sin((i + 1) * p)
                       for i, level in enumerate([1, .53, .32, .27, .21, .1, .06, .04]))
        return (rank(phase) + .6 * rank(phase * 1.004)) * (1 - .38 * np.exp(-8 * t))
    if name == "Celesta":
        partials = [(1, 1, 1.8), (2.003, .26, 5), (5.43, .36, 15), (8.12, .12, 33)]
    else:
        partials = [(1, 1, 1.15), (2.01, .42, 2.7), (2.71, .23, 3), (4.16, .18, 11)]
    return sum(amp * np.sin(ratio * phase) * np.exp(-decay * t) for ratio, amp, decay in partials)


def samples(name):
    if name in ("Accordion", "Celesta", "Bells"):
        for root in range(48 if name == "Accordion" else 60, 89, 5):
            yield root, f"{name} {root}", synth(name, root)
        return
    if name == "Piano":
        files = (SOURCE / "meta-piano/ogg").glob("*Vel02*.ogg")
    else:
        files = (SOURCE / name).glob("*.wav")
    for path in sorted(files):
        if name == "Drums":
            if path.stem in DRUMS:
                yield DRUMS[path.stem], path.stem, decode(path)
            continue
        note, sharp, octave = re.search(r"_([A-G])([#s]?)(\d)_", path.stem).groups()
        # VSCO section and wind filenames call middle C C3.
        base = 1 if name in ("Fiddle", "Piano") else 2
        root = 12 * (int(octave) + base) + "C D EF G A B".index(note) + len(sharp)
        if name == "Piano" and (note not in "ACE" or sharp or not 36 <= root <= 88):
            continue
        if root <= 88:
            yield root, path.stem, decode(path)


def prepare(signal, name):
    length = {"Drums": 1, "Pizzicato": 1.1, "Fiddle": 1.9}.get(name, 3)
    # The shortest reel notes last 217 ms. Bring slow bow and breath attacks
    # forward to where the first 40 ms have a usable fundamental.
    if name in ("Fiddle", "Flute", "Clarinet"):
        levels = np.sqrt(np.mean(signal[:11520].reshape(12, 960) ** 2, axis=1))
        start = max(0, np.argmax(levels > .58 * levels.max()) * 960 - 320)
        signal = signal[start:]
    x = signal[:int(length * RATE)].astype(float)
    x -= x.mean()
    x[:32] *= np.linspace(0, 1, 32)
    x[-1500:] *= np.linspace(1, 0, 1500)
    rms = np.sqrt(np.mean(x[:8400] ** 2))
    x *= min(.13 / rms, .94 / abs(x).max())
    return (x * 32767).round().astype("<i2").tobytes()


def patch(atlas, name, program, attack, release):
    roots = sorted(samples(name))
    assert roots, name
    regions = []
    for i, (root, label, signal) in enumerate(roots):
        low = (roots[i-1][0] + root) // 2 + 1 if i else 0
        high = (roots[i+1][0] + root) // 2 if i+1 < len(roots) else 127
        if name == "Drums":
            low = high = root
        pcm = prepare(signal, name)
        regions.append(dict(Name=label, Root=root, Low=low, High=high,
                            Start=atlas.tell(), Frames=len(pcm) // 2))
        atlas.writeframesraw(pcm)
    return dict(Name=name, File="Village.wav", MidiProgram=program, AttackMs=attack,
                ReleaseMs=release, Regions=regions)


with wave.open(str(DEST / "Village.wav"), "wb") as atlas:
    atlas.setparams((1, 2, RATE, 0, "NONE", ""))
    patches = [patch(atlas, *spec) for spec in [
        ("Flute", 73, 8, 88), ("Clarinet", 71, 8, 85), ("Fiddle", 40, 15, 85),
        ("Cello", 42, 22, 180), ("Violas", 41, 35, 220), ("Pizzicato", 45, 1, 115),
        ("Piano", 0, 1, 290), ("Accordion", 21, 18, 70), ("Drums", 0, 1, 75),
        ("Celesta", 8, 2, 410), ("Bells", 9, 3, 600)]]
(DEST / "Village.json").write_text(json.dumps(dict(Name="Village", Patches=patches), indent=2) + "\n")
