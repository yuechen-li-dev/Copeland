# RTSBenchmark model snapshot

These six C# files are a verbatim copy from `Dominatus/samples/Dominatus.RTSBenchmark/Simulation`, with the upstream [MIT license](LICENSE.txt). They supply the faction mix, classes, stats, ship state and action vocabulary for [NetworkLab N6](../../../../docs/Aurelian/network-fleets.md). [Dominatus D1](../../../../Games/Dominatus/README.md) links the immutable faction, class and stat declarations directly. The lab and game each own their simulation state.

[FleetBattle](../FleetBattle.cs) owns the networking experiment's staged combat, sector rules, replacements and commander projections. The original per-ship decision benchmark remains separate.
