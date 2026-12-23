"""Run the N1 matrix with a fresh process per cell, or audit an existing directory."""
import argparse
import csv
import json
from pathlib import Path
import subprocess
import sys
from statistics import median

ROOT = Path(__file__).resolve().parents[2]
TOOL = ROOT / "tools/Aurelian.NetworkLab"
DLL = TOOL / "bin/Release/net10.0/Aurelian.NetworkLab.dll"
DIRECT = ("udp", "udp-ack", "tcp", "lite", "signalr", "quic")
DATAGRAM = ("udp", "udp-ack", "lite", "valve", "quic")
CAPACITY = [(name, peers) for name in ("udp", "tcp") for peers in (2, 20, 10000)]


def matrix():
    for seed in (101, 102, 103):
        for width in (1, 20):
            variants = ("valve", "valve-spin") if width == 1 else ("valve-fast",)
            links = DIRECT + variants
            shift = (seed - 101) * 2
            for link in links[shift:] + links[:shift]:
                yield link, "direct", width, seed
    for profile in ("relay", "near", "wan", "far", "burst"):
        for link in DATAGRAM:
            yield link, profile, 1, 101
    yield "valve", "direct", 20, 101


def invoke(args, output, flags=()):
    command = ["dotnet", str(DLL), *map(str, args), str(output), *flags]
    print(*command, flush=True)
    log = output.with_suffix(".log")
    with log.open("w", encoding="utf-8") as stream:
        run = subprocess.run(command, stdout=stream, stderr=subprocess.STDOUT, timeout=60)
    if run.returncode:
        print(f"Exit {run.returncode} in {log}", file=sys.stderr)
    return run.returncode


def run(folder):
    folder.mkdir(parents=True, exist_ok=False)
    subprocess.run(["dotnet", "build", str(TOOL), "-c", "Release"], check=True)
    errors = []
    for link, profile, width, seed in matrix():
        output = folder / f"{link}-{profile}-{width}-{seed}.json"
        code = invoke([link, profile, 5, width, seed], output)
        if code and not send_limit(output):
            errors.append(output.stem)
    for link, count in CAPACITY:
        if invoke(["capacity", link, count], folder / f"cap-{link}-{count}.json"):
            errors.append(f"{link} {count}")
    if errors:
        raise RuntimeError(f"Unsuccessful trials: {errors}")


def send_limit(path):
    log = path.with_suffix(".log")
    return (path.stem == "valve-direct-20-101" and log.exists()
            and "GNS send: LimitExceeded" in log.read_text(encoding="utf-8-sig"))


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def check(condition, description):
    if not condition:
        raise ValueError(description)


def summarize(folder):
    rows = []
    for link, profile, width, seed in matrix():
        path = folder / f"{link}-{profile}-{width}-{seed}.json"
        row = dict(link=link, profile=profile, width=width, seed=seed)
        if not path.exists() and send_limit(path):
            rows.append(dict(row, outcome="LimitExceeded"))
            print("GNS default send budget exceeded at 20x. No latency assigned.")
            continue
        trial = read(path)
        check((trial["Link"], trial["Profile"]["Name"], trial["Width"], trial["Seed"])
              == (link, profile, width, seed), path)
        check(trial["Seconds"] == 5 and trial["PayloadBytes"] == 102400 * width, path)
        check(trial["Duplicates"] == trial["Corrupt"] == 0, path)
        check(trial["Relay"]["Packets"] > 0 or profile == "direct", path)
        for lane, count in (("Input", 600), ("Snapshot", 100), ("Command", 50), ("All", 750)):
            stats = trial[lane]
            check(stats["Offered"] == count * width, path)
            check(stats["TransportMs"]["Samples"] + stats["Lost"] == stats["Offered"], path)
            if profile == "direct" or link == "quic":
                check(stats["Lost"] == 0, path)
        if link != "udp":
            check(trial["Command"]["Lost"] == trial["Command"]["Reordered"] == 0, path)
        stats = trial["All"]
        row.update(outcome="measured", offered=stats["Offered"], lost=stats["Lost"],
                   commandLost=trial["Command"]["Lost"], commandReordered=trial["Command"]["Reordered"],
                   commandMaxMs=trial["Command"]["TransportMs"]["Max"],
                   snapshotLost=trial["Snapshot"]["Lost"], inputLost=trial["Input"]["Lost"],
                   ageP99Ms=trial["SnapshotFreshness"]["AgeMs"]["P99"],
                   tickP99Ms=stats["FromTickMs"]["P99"], late=stats["LateTicks"])
        for stat in ("P50", "P95", "P99", "P999", "Max"):
            row[stat.lower() + "Ms"] = stats["TransportMs"][stat]
        row.update(cpuMs=trial["CpuMs"], cycles=trial.get("ProcessCycles", ""),
                   allocated=trial["AllocatedBytes"], workingSet=trial["WorkingSetAfterWarmup"],
                   gc0=trial["Collections"][0], gc1=trial["Collections"][1], gc2=trial["Collections"][2],
                   relayBytes=trial["Relay"]["Bytes"], relayDrops=trial["Relay"]["Dropped"],
                   relayPackets=trial["Relay"]["Packets"], wallSeconds=round(trial["WallSeconds"], 5))
        rows.append(row)
    write_csv(folder / "trials.csv", rows)
    capacities = [read(folder / f"cap-{name}-{count}.json") for name, count in CAPACITY]
    for result, (name, count) in zip(capacities, CAPACITY):
        check(result["Protocol"] == name and result["Verified"] == result["Peers"] == count, result)
    write_csv(folder / "capacity.csv", capacities)
    for width in (1, 20):
        print(f"{width}x  median of direct trials in microseconds")
        for link in DIRECT + ("valve", "valve-fast", "valve-spin"):
            group = [r for r in rows if r["link"] == link and r["profile"] == "direct"
                     and r["width"] == width and r["outcome"] == "measured"]
            if group:
                values = [median(r[key] for r in group) * 1000 for key in ("p50Ms", "p99Ms", "tickP99Ms")]
                print(f"{link:11} p50 {values[0]:7.1f}  p99 {values[1]:7.1f}  tick p99 {values[2]:7.1f}")


def write_csv(path, records):
    with path.open("w", newline="", encoding="utf-8") as stream:
        writer = csv.DictWriter(stream, fieldnames=records[0].keys(), lineterminator="\n")
        writer.writeheader()
        writer.writerows(records)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--summarize", action="store_true", help="audit saved trials without running them")
    options = parser.parse_args()
    if not options.summarize:
        run(options.folder)
    summarize(options.folder)
