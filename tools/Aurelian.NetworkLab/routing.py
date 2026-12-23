"""N2.1 router lookup and bounded socket publication experiments."""
import argparse
import csv
from pathlib import Path
import subprocess

from bake import ROOT, TOOL, check, read, write_csv
from replication import run_cell


def matrix():
    for layout in ("sparse", "dense"):
        yield f"verify-{layout}", "memory", layout, 24, 0, "verify", 0
    for repeat in range(1, 4):
        for layout in ("sparse", "dense"):
            for route in (("gpu", "cpu") if repeat == 2 else ("cpu", "gpu")):
                yield f"memory-{layout}-{route}-{repeat}", "memory", layout, 200, 0, route, 0
            variants = [("cpu", 0), ("cpu", 64), ("gpu", 64), ("gpu", 0)]
            # Rotate the first configuration. Each process owns a fresh world and endpoints.
            for route, batch in variants[repeat - 1:] + variants[:repeat - 1]:
                name = f"pace-{layout}-{route}-{batch}-{repeat}"
                yield name, "sockets", layout, 360, 60, route, batch
        for batch in ((64, 0) if repeat == 2 else (0, 64)):
            yield f"stress-{batch}-{repeat}", "sockets", "sparse", 240, 90, "cpu", batch
    for batch in (64, 0):
        yield f"long-{batch}", "sockets", "sparse", 1200, 60, "cpu", batch
    for layout in ("sparse", "dense"):
        yield f"lite-{layout}", "lite", layout, 360, 60, "cpu", 0
    # Repeat the long pair in both orders after the first pair disagreed with the short runs.
    for repeat, order in ((2, (0, 64)), (3, (64, 0))):
        for batch in order:
            yield f"long-{batch}-{repeat}", "sockets", "sparse", 1200, 60, "cpu", batch


def run(folder):
    folder.mkdir(parents=True, exist_ok=False)
    subprocess.run(["dotnet", "build", str(TOOL), "-c", "Release"], check=True)
    for name, link, layout, ticks, hz, route, batch in matrix():
        run_cell(folder / f"{name}.json", [
            "replicate", link, 100000, 10000, ticks, hz, 16, layout, "Grouped", "delta"
        ], [route, str(batch)])


def n2_references():
    # Hold all variants to the previously recorded N2 views wherever durations match.
    references = {}
    with (ROOT / "docs/Aurelian/network-lab/replication.csv").open(encoding="utf-8") as stream:
        for row in csv.DictReader(stream):
            if row["workers"] != "16" or row["mode"] != "Grouped" or row["codec"] != "delta":
                continue
            key = row["layout"], int(row["ticks"])
            references[key] = row
    return references


def summarize(folder):
    rows = []
    references = {}
    legacy = n2_references()
    for name, link, layout, ticks, hz, route, batch in matrix():
        r = read(folder / f"{name}.json")
        check(r["Trial"] == dict(Link=link, Entities=100000, Players=10000, Ticks=ticks,
              Hz=hz, Workers=16, Dense=layout == "dense", Schedule=2, Deltas=True), name)
        check((r["Routing"], r["BatchSize"], r["Schedule"]) == (route, batch, "Grouped"), name)
        check(r["CompletePlayers"] == r["VerifiedPlayers"] == 10000 and r["MinPerPlayer"] == ticks, name)
        check(r["Expected"] == r["Received"] == r["Current"] == ticks * 10000, name)
        check(r["MissingKeys"] == r["Stale"] == r["MaxAgeTicks"] == 0, name)
        check((r["GpuKernelMs"]["P50"] > 0) == (route != "cpu"), name)
        check(0 <= r["PublishOverBudget"] <= r["WorkOverBudget"] <= r["Overdue"] <= ticks, name)
        fingerprint = tuple(r[k] for k in ("WorldViews", "ApplicationBytes", "Keyframes", "Records",
                                          "Inspected", "Events", "Decisions", "Priorities"))
        check(references.setdefault((layout, ticks), fingerprint) == fingerprint, f"Parity failure in {name}")
        if (layout, ticks) in legacy:
            old = legacy[layout, ticks]
            for k in ("WorldViews", "ApplicationBytes", "Keyframes", "Records", "Inspected", "Events", "Decisions"):
                check(str(r[k]) == old[k], f"N2 mismatch in {name} for {k}")
            for priority, count in r["Priorities"].items():
                check(str(count) == old[priority], f"N2 mismatch in {name} for {priority}")
        row = dict(case=name, link=link, layout=layout, ticks=ticks, hz=hz, route=route, batch=batch,
                   bindRetries=len(list(folder.glob(f"{name}.bind-*.log"))))
        for k in ("ActualHz", "Received", "Current", "Overdue", "WorkOverBudget", "PublishOverBudget",
                  "ApplicationBytes", "Keyframes", "Records", "Inspected", "Events", "Decisions",
                  "ProcessCycles", "Allocated", "Gc0", "Retained", "WorldViews"):
            row[k] = r[k]
        for stage in ("StartDelay", "Index", "GpuKernel", "RouteService", "SelectEncode",
                      "BuildWithRoutes", "PublishDecode", "Tick", "Completion"):
            stats = r[stage + "Ms"]
            check(stats["Samples"] == ticks, name)
            for p in ("P50", "P99", "Max"):
                row[stage + "Ms" + p] = stats[p]
        rows.append(row)
    write_csv(folder / "routing.csv", rows)
    print(f"Verified {len(rows)} runs and {sum(r['Received'] for r in rows):,} views.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--summarize", action="store_true")
    args = parser.parse_args()
    if not args.summarize:
        run(args.folder)
    summarize(args.folder)
