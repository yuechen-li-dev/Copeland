"""Encode a stage.cmd or rally.cmd --capture --sequence recording with telemetry."""
import argparse
import csv
from pathlib import Path
import subprocess

HEADER = """[Script Info]
ScriptType: v4.00+
PlayResX: 1920
PlayResY: 1080
ScaledBorderAndShadow: yes

[V4+ Styles]
Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
Style: HUD,Segoe UI,28,&H00FFFFFF,&H00FFFFFF,&H00000000,&H00000000,-1,0,0,0,100,100,0,0,1,0,0,7,0,0,0,1

[Events]
Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
"""
GOLD = "3EBDFF"
WHITE = "F2F7FA"
MINT = "A5DB60"


def timestamp(frame):
    # ASS times have centisecond resolution. Floor to keep each cue on its intended 30 Hz frame.
    minutes, cs = divmod(frame * 100 // 30, 6000)
    return f"{minutes // 60}:{minutes % 60:02}:{cs // 100:02}.{cs % 100:02}"


def subtitles(folder, rows):
    with (folder / "telemetry.ass").open("w", encoding="utf-8") as file:
        file.write(HEADER)

        def cue(frame, text, layer=1):
            start = timestamp(frame or 0)
            end = timestamp(len(rows) if frame is None else frame + 1)
            file.write(f"Dialogue: {layer},{start},{end},HUD,,0,0,0,,{text}\n")

        def label(frame, x, y, size, text, color=WHITE):
            cue(frame, rf"{{\pos({x},{y})\fs{size}\c&H{color}&}}{text}")

        def shape(frame, x, y, path, color, alpha="00", layer=0):
            cue(frame, rf"{{\pos({x},{y})\p1\c&H{color}&\alpha&H{alpha}&}}{path}", layer)

        for x in (48, 1448):
            shape(None, x, 904, "m 0 0 l 424 0 424 132 0 132", "211B0D", "32")
            shape(None, x, 904, "m 0 0 l 4 0 4 132 0 132", GOLD)
        label(None, 73, 918, 26, "FOREST RALLY", GOLD)
        label(None, 1472, 918, 26, "ELEVATION", GOLD)

        distance = rows[-1]["station_m"]
        low = min(row["altitude_m"] for row in rows)
        high = max(row["altitude_m"] for row in rows)

        def plot(row):
            x = round(376 * row["station_m"] / distance)
            y = round(48 * (high - row["altitude_m"]) / max(1, high - low))
            return x, y

        path = "m 0 52 l "
        for row in rows[::12] + rows[-1:]:
            x, y = plot(row)
            path += f"{x} {y} "
        shape(None, 1473, 965, path + "376 52", MINT, "46")

        for frame, row in enumerate(rows):
            seconds = row["seconds"]
            elapsed = f"{int(seconds // 60):02}:{seconds % 60:06.3f}"
            label(frame, 288, 914, 34, elapsed)
            speed = max(0, round(row["speed_kmh"]))
            label(frame, 71, 953, 62, str(speed))
            label(frame, 155, 983, 26, "km/h")
            km = row["station_m"] / 1000
            progress = f"{km:.2f} / {distance / 1000:.2f} km"
            if row["station_m"] >= distance:
                progress = "FINISH"
            label(frame, 254, 976, 32, progress)
            label(frame, 1747, 912, 38, f'{row["altitude_m"]:.0f} m')
            x, y = plot(row)
            shape(frame, 1471 + x, 960 + y, "m 0 0 l 4 0 4 60 0 60", WHITE, "44", 1)
            shape(frame, 1466 + x, 958 + y, "m 7 0 l 14 7 7 14 0 7", GOLD, layer=2)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    folder = parser.parse_args().folder
    with (folder / "stage.csv").open(encoding="utf-8") as file:
        reader = csv.DictReader(file)
        live_hud = "surface" in (reader.fieldnames or [])
        rows = list(reader)
    if not rows or (folder / "lap.rgba").stat().st_size != len(rows) * 1920 * 1080 * 4:
        parser.error("Expected one 1920×1080 RGBA frame per telemetry row. Use --capture --sequence.")
    filters = []
    if not live_hud:
        subtitles(folder, [{key: float(value) for key, value in row.items()} for row in rows])
        filters = ["-vf", "ass=telemetry.ass"]
    audio = []
    if (folder / "lap.wav").is_file():
        import wave
        with wave.open(str(folder / "lap.wav"), "rb") as sound:
            if sound.getframerate() != 48000 or sound.getnchannels() != 2 or sound.getnframes() != len(rows) * 1600:
                parser.error("Expected 1,600 stereo frames of 48 kHz audio per video frame.")
        audio = ["-i", "lap.wav", "-c:a", "aac", "-b:a", "192k"]
    subprocess.run([
        "ffmpeg", "-loglevel", "error", "-y", "-f", "rawvideo", "-pixel_format", "rgba",
        "-video_size", "1920x1080", "-framerate", "30", "-i", "lap.rgba",
        *audio, *filters, "-pix_fmt", "yuv420p", "-c:v", "libx264",
        "-crf", "16", "-preset", "fast", "-movflags", "+faststart", "stage.mp4",
    ], cwd=folder, check=True)


if __name__ == "__main__":
    main()
