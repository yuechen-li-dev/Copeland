# RTSBenchmark model snapshot

These six C# files are a verbatim copy from `Dominatus/samples/Dominatus.RTSBenchmark/Simulation`, with the upstream [MIT license](LICENSE.txt). They supply the faction mix, classes, stats, ship state and action vocabulary for [NetworkLab N6](../../../../docs/Aurelian/network-fleets.md). Keep the snapshot confined to the benchmark so Copeland builds independently of the sibling checkout.

[FleetBattle](../FleetBattle.cs) owns the networking experiment's staged combat, sector rules, replacements and commander projections. The original per-ship decision benchmark remains separate.
