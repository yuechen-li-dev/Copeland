"""Rebuild the optional Orchard preview bank from the three pinned Meta Open Sound OGG archives."""

import argparse
import hashlib
import json
import math
from pathlib import Path
import subprocess
import wave
import zipfile

import numpy as np


RATE = 32000
NOTES = "C Cs D Ds E F Fs G Gs A As B".split()
ARCHIVES = {
    "steel-guitar": "2303f8339c791d6223ad2b557e0ea51221c13276b61c56e1affe1bb8fcbbfc2e",
    "nylon-guitar": "44a46c6b6e56ba2a84137950e5f820c01deef84334fbb823794b296637598864",
    "electric-bass": "2cadc19b4a3fe4323a91372d4c3e4595d64bfe7338912578fa88eabe97af78fd",
}


def tuning_error(samples, root):
    """Estimate detuning from the strongest of the first three stable partials."""
    attack = samples[int(.09 * RATE):int(.64 * RATE)]
    size = 262144
    fundamental = 440 * 2 ** ((root - 69) / 12)
    spectrum = np.abs(np.fft.rfft(attack * np.hanning(len(attack)), size))
    peaks = []
    for harmonic in (1, 2, 3):
        expected = fundamental * harmonic * size / RATE
        start = round(expected * .96)
        peak = start + np.argmax(spectrum[start:round(expected * 1.04)])
        peaks.append((spectrum[peak], 1200 * math.log2(peak / expected)))
    return max(peaks)[1]


def prepare(archive, member, key, seconds, target):
    command = ["ffmpeg", "-v", "error", "-i", "pipe:0", "-ar", str(RATE), "-ac", "1", "-f", "f32le", "pipe:1"]
    raw = subprocess.run(command, input=archive.read(member), stdout=subprocess.PIPE, check=True).stdout
    samples = np.frombuffer(raw, dtype="<f4").astype(float)
    onset = np.flatnonzero(np.abs(samples) > np.max(np.abs(samples)) * .032)[0]
    samples = samples[max(onset - 40, 0):onset + int(seconds * RATE)]
    tune = round(-tuning_error(samples, key), 1)
    samples *= min(target / np.std(samples[:int(RATE * .3)]), .62 / abs(samples).max())
    samples[:30] *= np.linspace(0, 1, 30)
    samples[-2400:] *= np.linspace(1, 0, 2400)
    return np.rint(samples * 32767).astype("<i2").tobytes(), tune


def patch(source, output, name, group, program, roots, layers, low, high):
    path = source / f"meta-open-sound-meta-{group}-ogg.zip"
    if hashlib.sha256(path.read_bytes()).hexdigest() != ARCHIVES[group]:
        raise ValueError(f"Unexpected release archive: {path}")

    data = bytearray()
    regions = []
    bass = group == "electric-bass"
    strings = ["E", "A", "D", "G"] if bass else ["LowE", "A", "D", "G", "B", "HighE"]

    with zipfile.ZipFile(path) as archive:
        for index, key in enumerate(roots):
            note = NOTES[key % 12] + str(key // 12 - 1)
            lo = low if index == 0 else (key + roots[index - 1]) // 2 + 1
            hi = high if index == len(roots) - 1 else (key + roots[index + 1]) // 2
            # Keep the long decays used in the two studies. Retain alternate string
            # positions for the most common steel-string velocity window.
            seconds = 5.1 if any(lo <= k <= hi for k in [38, 40, 45, 46, 50, 52, 55, 59, 76]) else 2.65
            target = .108 if bass else .115 * 2 ** (-max(key - 55, 0) / 45)
            for minimum, maximum, layer in layers:
                matches = [p for p in archive.namelist() if p.endswith(f"_{layer}_{note}_01.ogg")]
                matches.sort(key=lambda p: strings.index(p.split("_")[1].removeprefix("String")), reverse=True)
                if not matches:
                    raise ValueError(f"Missing {group} {note} {layer}")
                variations = 2 if layer == "Vel02" else 1
                for member in matches[:variations]:
                    pcm, tune = prepare(archive, member, key, seconds, target)
                    regions.append({
                        "Name": Path(member).stem, "Root": key, "Low": lo, "High": hi,
                        "MinVelocity": minimum, "MaxVelocity": maximum,
                        "Start": len(data) // 2, "Frames": len(pcm) // 2, "TuneCents": tune,
                    })
                    data.extend(pcm)
        license_text = archive.read(next(p for p in archive.namelist() if p.endswith("LICENSE")))
        (output / "LICENSE.txt").write_bytes(license_text)

    filename = name + ".wav"
    with wave.open(str(output / filename), "wb") as sound:
        sound.setparams((1, 2, RATE, 0, "NONE", "NONE"))
        sound.writeframes(data)
    return {"Name": name, "File": filename, "MidiProgram": program, "Regions": regions}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archives", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    steel = patch(args.archives, args.output, "Steel", "steel-guitar", 25,
                  [40, 43, 46, 50, 53, 56, 59, 62, 65, 68, 71, 74, 77, 80, 83],
                  [(1, 56, "Vel01"), (57, 105, "Vel02"), (106, 127, "Vel03")], 38, 84)
    cedar = patch(args.archives, args.output, "Cedar", "nylon-guitar", 24,
                  [40, 45, 50, 55, 59, 64, 68, 72, 76, 80],
                  [(1, 84, "Vel01Finger"), (85, 127, "Vel02Pick")], 38, 83)
    bass = patch(args.archives, args.output, "FingerBass", "electric-bass", 33,
                 [28, 32, 36, 40, 44, 48, 52, 55], [(1, 127, "Finger")], 28, 55)
    bank = {"Name": "Orchard", "Patches": [steel, cedar, bass]}
    (args.output / "Orchard.json").write_text(json.dumps(bank, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
