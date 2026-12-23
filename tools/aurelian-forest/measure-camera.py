"""Measure Mountain Pass --camera-study images without video compression or optical flow."""
import argparse
import json
from pathlib import Path

import numpy as np
from PIL import Image


def load(path):
    with Image.open(path) as frame:
        if frame.size != (1920, 1080):
            raise ValueError(f"Expected 1920x1080, got {frame.size} at {path}")
        return np.asarray(frame.convert("L"), dtype=np.int16)


def measure(directory):
    """Return counts of pixels changing by more than 20 of 255 luminance levels."""
    seams = {}
    zoom = {}
    for path in sorted(directory.glob("*-base.png")):
        site = int(path.stem.split("-")[0])
        base = load(path)
        full = load(directory / f"{site}-full.png")
        next_window = load(directory / f"{site}-next.png")
        # Keep the near grass, car and most of the road out of the skyline metric.
        seams[site] = {
            "detail": int(np.count_nonzero(np.abs(base[:460] - full[:460]) > 20)),
            "stream": int(np.count_nonzero(np.abs(base[:460] - next_window[:460]) > 20)),
        }
        if site not in (244, 3028):
            continue

        previous = load(directory / f"{site}-zoom-0.png")
        counts = []
        for sample in range(1, 25):
            current = load(directory / f"{site}-zoom-{sample}.png")
            changed = np.abs(current - previous) > 20
            counts.append((int(changed.sum()), int(changed[636:853, 820:1100].sum())))
            previous = current
        zoom[site] = {
            "peak_frame": max(frame for frame, _ in counts),
            "peak_hatch": max(hatch for _, hatch in counts),
        }
    if not seams:
        raise ValueError(f"No camera study in {directory}")
    return {"upper_460_rows": seams, "zoom": zoom}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    print(json.dumps(measure(args.directory), indent=2))
