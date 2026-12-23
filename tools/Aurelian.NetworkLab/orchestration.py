"""N1.1 matched loopback and policy trials. Run serially with a fresh process per cell."""
import argparse
from pathlib import Path
import subprocess

from bake import TOOL, check, invoke, read, write_csv


SEEDS = (211, 212, 213)
HEAVY = ("packed", "lite", "valve-64-caller", "packed-tick", "lite-tick",
         "packed-frame", "valve-64-callerSpin", "packed-event", "udp-ack")
LIGHT = ("packed-event", "lite-tick", "packed", "lite", "packed-tick")
MODES = ("Direct", "Tick", "Event", "Frame")


def matrix():
    for seed in SEEDS:
        rates = (4, 8, 16, 64)
        for rate in reversed(rates) if seed == 212 else rates:
            for mode in ("sleep", "spin"):
                for pattern in ("burst", "spread"):
                    yield f"valve-{rate}-{mode}", "direct", 20, seed, pattern
    for seed in SEEDS:
        for link in reversed(HEAVY) if seed == 212 else HEAVY:
            yield link, "direct", 20, seed, "burst"
    for seed in SEEDS:
        for link in ("valve-64-flush", "valve-64-flushSpin"):
            yield link, "direct", 20, seed, "burst"
    for link in ("packed", "packed-event", "packed-tick", "lite", "lite-tick"):
        yield link, "wan", 20, 211, "burst"
    for link in ("packed", "lite", "lite-tick"):
        yield link, "relay", 20, 211, "burst"
    for profile in ("burst", "far"):
        links = ("packed-event", "packed", "lite-tick", "lite", "valve")
        for link in reversed(links) if profile == "far" else links:
            yield link, profile, 1, 211, "burst"
    for seed in SEEDS:
        for link in LIGHT:
            yield link, "direct", 1, seed, "burst"


def path_for(folder, case):
    return folder / ("-".join(map(str, case)) + ".json")


def run(folder):
    folder.mkdir(parents=True, exist_ok=False)
    subprocess.run(["dotnet", "build", str(TOOL), "-c", "Release"], check=True)
    for case in matrix():
        link, profile, width, seed, pattern = case
        path = path_for(folder, case)
        flags = ["--spread"] if pattern == "spread" else []
        check(invoke([link, profile, 3, width, seed], path, flags) == 0, path)
    for count in (20, 1000):
        for mode in MODES:
            path = folder / f"policy-{mode}-{count}.json"
            check(invoke(["policy", mode, count], path) == 0, path)


def record(folder, case):
    path = path_for(folder, case)
    r = read(path)
    link, profile, width, seed, pattern = case
    check((r["Link"], r["Profile"]["Name"], r["Width"], r["Seed"]) == case[:4], path)
    check(r["Spread"] == (pattern == "spread"), path)
    check(r["Seconds"] == 3 and r["PayloadBytes"] == 61440 * width, path)
    check(r["Duplicates"] == r["Corrupt"] == 0, path)
    check(r["Command"]["Lost"] == r["Command"]["Reordered"] == 0, path)
    if profile in ("direct", "relay"):
        check(r["All"]["Lost"] == 0, path)
    if profile != "direct":
        check(r["Relay"]["Packets"] > 0, path)
    for lane, count in (("Input", 360), ("Snapshot", 60), ("Command", 30), ("All", 450)):
        stats = r[lane]
        check(stats["Offered"] == count * width, path)
        check(stats["TransportMs"]["Samples"] == stats["Offered"] - stats["Lost"], path)
    extra = r["Diagnostics"] or {}
    if link.startswith("valve-"):
        check(extra["Polls"] > 0 and extra["Samples"] == 360, path)
    if link.startswith("packed"):
        check(extra["Packets"] > 0, path)
        if profile == "direct":
            check(extra["Retries"] == 0, path)
            if link == "packed-frame":
                check(extra["Calls"] == width * 450, path)
            if link == "packed-tick":
                check(extra["Calls"] == 360, path)
    entry = dict(link=link, profile=profile, width=width, seed=seed, schedule=pattern,
                 messages=r["All"]["Offered"], cycles=r["ProcessCycles"], allocated=r["AllocatedBytes"],
                 gc0=r["Collections"][0], wallSeconds=round(r["WallSeconds"], 5),
                 p50Ms=r["All"]["TransportMs"]["P50"], p99Ms=r["All"]["TransportMs"]["P99"],
                 tickP99Ms=r["All"]["FromTickMs"]["P99"], late=r["All"]["LateTicks"],
                 inputTickP99Ms=r["Input"]["FromTickMs"]["P99"], ageP99Ms=r["SnapshotFreshness"]["AgeMs"]["P99"],
                 commandMaxMs=r["Command"]["TransportMs"]["Max"], commandLost=r["Command"]["Lost"],
                 commandReordered=r["Command"]["Reordered"], inputLost=r["Input"]["Lost"],
                 snapshotLost=r["Snapshot"]["Lost"], relayBytes=r["Relay"]["Bytes"],
                 relayPackets=r["Relay"]["Packets"], relayDrops=r["Relay"]["Dropped"])
    for key in ("PollP50Us", "PollP99Us", "QueueP99Us", "PendingP99", "Packets", "Retries",
                "Calls", "Transitions", "State"):
        entry[key] = extra.get(key, "")
    return entry


def summarize(folder):
    rows = [record(folder, case) for case in matrix()]
    policies = []
    for count in (20, 1000):
        for mode in MODES:
            path = folder / f"policy-{mode}-{count}.json"
            p = read(path)
            check(p["Mode"] == mode and p["Peers"] == count and p["Verified"] == count * 1200, path)
            check(p["Changes"] == 12 * count, path)
            expected = {"Frame": 1500, "Tick": 1200, "Direct": 1200, "Event": 12}
            check(p["Calls"] == expected[mode] * count, path)
            times = p.pop("StepMs")
            policies.append(dict(p, stepP50Ms=times["P50"], stepP99Ms=times["P99"], worstMs=times["Max"]))
    write_csv(folder / "delivery.csv", rows)
    write_csv(folder / "policy.csv", policies)
    print(len(rows), "transport trials,", sum(r["messages"] for r in rows), "offered frames")
    print(len(policies), "policy replays,", sum(p["Verified"] for p in policies), "verified peer steps")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--summarize", action="store_true")
    options = parser.parse_args()
    if not options.summarize:
        run(options.folder)
    summarize(options.folder)
