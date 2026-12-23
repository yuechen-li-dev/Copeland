"""Summarize Mountain Pass presentation intervals, optionally matched to local nvidia-smi samples."""
import argparse
import csv
from bisect import bisect_left
from collections import defaultdict
from datetime import datetime
from statistics import mean, median, quantiles


def read_clocks(path):
    if not path:
        return [], []
    times, clocks = [], []
    with open(path, encoding="utf-8-sig", newline="") as source:
        rows = csv.reader(source)
        next(rows)  # timestamp, pstate, clocks.gr, ... (one GPU, local time, nounits)
        for row in rows:
            if len(row) < 3 or not row[2].strip().isdigit():
                continue
            times.append(datetime.fromisoformat(row[0].replace("/", "-")).timestamp())
            clocks.append(int(row[2]))
    if not times:
        raise ValueError("Expected nvidia-smi timestamp,pstate,clocks.gr with --format=csv,nounits")
    return times, clocks


def match_clock(row, times, clocks):
    # Match the host sample. GPU timestamps arrive from an earlier in-flight slot.
    stamp = datetime.fromisoformat(row["utc"][:26] + "+00:00").timestamp()
    index = bisect_left(times, stamp)
    if index and (index == len(times) or stamp - times[index - 1] < times[index] - stamp):
        index -= 1
    if abs(stamp - times[index]) <= 0.25:
        return clocks[index]
    return None


def report(label, rows):
    intervals = [float(row["interval_ms"]) for row in rows]
    gpu = [float(row["gpu_ms"]) for row in rows if row["gpu_ms"]]
    clocks = [row["clock"] for row in rows if row.get("clock")]
    within = sum(abs(ms - 1000 / 60) <= 1 for ms in intervals)
    tails = quantiles(intervals, n=100, method="inclusive") if len(rows) > 1 else intervals * 99
    frequency = f"{median(clocks):.0f}" if clocks else "-"
    duration = f"{median(gpu):.2f}" if gpu else "-"
    print(f"{label:23} {len(rows):6} {1000 / mean(intervals):6.2f} {median(intervals):6.2f}"
          f" {tails[94]:6.2f} {tails[98]:6.2f} {max(intervals):7.2f} {100 * within / len(rows):6.2f}"
          f" {sum(ms > 25 for ms in intervals):5} {duration:>6} {frequency:>5}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("frames", help="pacing.csv, frames.csv or race-frames.csv")
    parser.add_argument("--clocks", help="local nvidia-smi CSV, sampled every 100 ms")
    parser.add_argument("--skip", type=int, default=0, help="initial frames to discard per pass")
    args = parser.parse_args()
    times, clocks = read_clocks(args.clocks)
    groups = defaultdict(list)
    with open(args.frames, newline="") as source:
        for index, row in enumerate(csv.DictReader(source)):
            if int(row.get("frame", index)) < args.skip:
                continue
            mode = row.get("mode", "stage")
            groups["all"].append(row)
            if "ready" in row and int(row["tick"]) > 0:
                groups["race after start"].append(row)
                if row.get("contact") == "True":
                    groups["contact indicator"].append(row)
            if "pass" in row:
                window = "visible" if row["visible"] == "True" else "hidden"
                groups[f"{row['pass']} {mode} {window}"].append(row)
            if row.get("change") == "True":
                groups["section changes"].append(row)
            if times:
                clock = match_clock(row, times, clocks)
                row["clock"] = clock
                band = "unmatched"
                if clock is not None:
                    band = "1200-1899"
                    if clock < 1200:
                        band = "<1200"
                    elif clock >= 1900:
                        band = ">=1900"
                groups[f"{mode} {band}"].append(row)
    if not groups:
        parser.error("No frames after warmup")
    print("Host intervals in ms, percent within 1 ms of 60 Hz, count over 25 ms, median GPU ms and MHz")
    print("group                        n    FPS    p50    p95    p99     max within   >25    GPU   MHz")
    for label, rows in groups.items():
        report(label, rows)


if __name__ == "__main__":
    main()
