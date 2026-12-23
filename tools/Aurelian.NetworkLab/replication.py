"""Run N2 in fresh processes, or verify an existing set of reports."""
import argparse
from pathlib import Path
import shutil
import subprocess
import time

from bake import TOOL, check, invoke, read, write_csv


LINKS = ("sockets", "lite")
LAYOUTS = ("sparse", "dense")
SCHEDULES = ("Direct", "Individual", "Grouped")


def matrix():
    for workers in (4, 8, 12, 16):
        for link in LINKS:
            yield f"sweep-{link}-{workers}", link, workers, "sparse", 80, 0, "Grouped", "delta"
    for layout in LAYOUTS:
        for mode in SCHEDULES:
            yield f"{layout}-{mode}", "memory", 16, layout, 200, 0, mode, "delta"
        yield f"{layout}-full", "memory", 16, layout, 200, 0, "Grouped", "full"
    for repeat in (1, 2, 3):
        for layout in LAYOUTS:
            for link in reversed(LINKS) if repeat == 2 else LINKS:
                name = f"rate-{link}-{layout}-{repeat}"
                yield name, link, 16, layout, 180, 0, "Grouped", "delta"
    for layout in LAYOUTS:
        for link in LINKS:
            yield f"full-{link}-{layout}", link, 16, layout, 180, 0, "Grouped", "full"
            yield f"pace-{link}-{layout}-60", link, 16, layout, 360, 60, "Grouped", "delta"
            yield f"pace-{link}-{layout}-20", link, 16, layout, 100, 20, "Grouped", "delta"
    for hz in (90, 100, 120):
        yield f"pace-sockets-sparse-{hz}", "sockets", 16, "sparse", 240, hz, "Grouped", "delta"
    for layout in LAYOUTS:
        for mode in SCHEDULES:
            yield f"live-{layout}-{mode}", "sockets", 16, layout, 180, 0, mode, "delta"
    for link in LINKS:
        yield f"pace-{link}-sparse-30", link, 16, "sparse", 600, 30, "Grouped", "delta"


def policies():
    for peers in (1000, 10000):
        for mode in ("Direct", "Event", "Grouped"):
            yield f"policy-{mode}-{peers}", mode, peers


def run_cell(output, args, flags=()):
    for attempt in range(3):
        if invoke(args, output, flags) == 0:
            return
        log = output.with_suffix(".log")
        text = log.read_text(encoding="utf-8-sig")
        # Only retry an OS resource failure before measurement. Preserve evidence.
        if output.exists() or "clients ready" in text or "10055" not in text or attempt == 2:
            raise RuntimeError(log)
        shutil.copyfile(log, output.with_suffix(f".bind-{attempt + 1}.log"))
        time.sleep(10)


def run(folder):
    folder.mkdir(parents=True, exist_ok=False)
    subprocess.run(["dotnet", "build", str(TOOL), "-c", "Release"], check=True)
    for name, mode, count in policies():
        run_cell(folder / f"{name}.json", ["policy", mode, count])
    for name, link, workers, layout, ticks, hz, mode, codec in matrix():
        run_cell(folder / f"{name}.json", [
            "replicate", link, 100000, 10000, ticks, hz, workers, layout, mode, codec
        ])


def summarize(folder):
    policies_csv = []
    for name, mode, count in policies():
        r = read(folder / f"{name}.json")
        check((r["Mode"], r["Peers"], r["Ticks"]) == (mode, count, 1200), name)
        check(r["Verified"] == 1200 * count and r["Changes"] == 12 * count, name)
        calls = {"Direct": 1200 * count, "Event": 12 * count, "Grouped": 4800}
        check(r["Calls"] == calls[mode], name)
        steps = r.pop("StepMs")
        policies_csv.append(dict(**r, P50ms=steps["P50"], P99ms=steps["P99"]))

    rows = []
    references = {}
    payloads = {}
    for name, link, workers, layout, ticks, hz, mode, codec in matrix():
        r = read(folder / f"{name}.json")
        trial = r["Trial"]
        check(trial == dict(Link=link, Entities=100000, Players=10000, Ticks=ticks, Hz=hz,
                            Workers=workers, Dense=layout == "dense",
                            Schedule=SCHEDULES.index(mode), Deltas=codec == "delta"), name)
        check(r["Schedule"] == mode and r["TickMs"]["Samples"] == ticks, name)
        check(r["Received"] == r["Expected"] == 10000 * ticks, name)
        check(r["VerifiedPlayers"] == r["CompletePlayers"] == 10000, name)
        check(r["Stale"] == r["MissingKeys"] == 0 and r["MinPerPlayer"] == ticks, name)
        check(r["Current"] == r["Expected"] and r["MaxAgeTicks"] == 0, name)
        check(sum(r["Priorities"].values()) == r["Expected"], name)
        if mode == "Grouped":
            check(0 < r["Decisions"] <= workers * 8 * ticks and r["Decisions"] < r["Events"], name)
        else:
            check(r["Decisions"] == r["Events"], name)
        limits = {"Explore": 64, "Crowd": 32, "Track": 48, "Conserve": 16}
        slots = sum(limits[p] * count for p, count in r["Priorities"].items())
        check(r["Expected"] <= r["Records"] <= slots, name)
        check(r["Inspected"] <= 160 * r["Expected"], name)
        check(r["ApplicationBytes"] <= r["Expected"] * 33 + slots * 12, name)
        if codec == "full":
            check(r["ApplicationBytes"] == r["FullBytes"], name)
        else:
            check(r["ApplicationBytes"] < r["FullBytes"], name)
        payload = r["ApplicationBytes"], r["Keyframes"]
        check(payloads.setdefault((layout, ticks, codec), payload) == payload, f"Payload divergence in {name}")
        key = workers, layout, ticks
        fingerprint = r["WorldViews"], r["Priorities"], r["Records"], r["Events"]
        check(references.setdefault(key, fingerprint) == fingerprint, f"View divergence in {name}")
        row = dict(case=name, link=link, workers=workers, layout=layout, ticks=ticks,
                   hz=hz, mode=mode, codec=codec,
                   bindRetries=len(list(folder.glob(f"{name}.bind-*.log"))))
        for field in ("ActualHz", "OpenMs", "PayloadMbps", "Overdue", "Received", "Current",
                      "CompletePlayers", "MaxAgeTicks", "Records", "Inspected", "Keyframes",
                      "ApplicationBytes", "FullBytes", "Events", "Decisions", "ProcessCycles",
                      "Allocated", "Gc0", "Retained", "WorkingSet"):
            row[field] = r[field]
        for stage in ("IndexMs", "SelectEncodeMs", "PublishDecodeMs", "TickMs"):
            for p in ("P50", "P99", "Max"):
                row[stage + p] = r[stage][p]
        row.update(r["Priorities"])
        row["WorldViews"] = r["WorldViews"]
        rows.append(row)
    write_csv(folder / "replication.csv", rows)
    write_csv(folder / "replication-policy.csv", policies_csv)
    print(f"Verified {len(rows)} replication trials and {len(policies_csv)} policy trials.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--summarize", action="store_true")
    args = parser.parse_args()
    if not args.summarize:
        run(args.folder)
    summarize(args.folder)
