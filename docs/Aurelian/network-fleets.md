# N6 · 10,000 commanders in one fleet battle

**One authority sustained 20 Hz with 10,000 active client sockets and 100,000 ship slots for 80 seconds.** All 16 million orders resolved, and each commander received all 1,600 matching observations. Eleven ticks finished late. 30 Hz left too little headroom for reliable pacing.

These are end-to-end Windows loopback measurements on a Ryzen 7 7700X (8 cores, 16 logical processors), .NET 10.0.16 Release, Server GC. The [run records](network-lab/fleets.json) include phase timings, contact coverage, delivery checks and per-seat minima. The dense case puts both fleets in one system. The spread control uses 100 systems of 1,000 ships each on the same authority.

| Workload | Measured ticks | Achieved Hz | Work p50 / p95 / p99 (ms) | Late ticks | Orders and views delivered |
| --- | ---: | ---: | ---: | ---: | ---: |
| Spread, 20 Hz | 300 | 20.00 | 32.95 / 45.21 / 51.11 | 8 | 3M each |
| Dense, 20 Hz | 1,600 | 20.00 | 31.16 / 39.25 / 44.25 | 11 | 16M each |
| Dense, 30 Hz | 300 | 30.00 | 30.51 / 37.29 / 47.01 | 113 | 3M each |

The longest dense 20 Hz tick took 70.77 ms. Eight work intervals exceeded 50 ms, with eleven late completions including carryover. The process used 543.1 CPU seconds across 80 wall seconds. Median phase times were 10.24 ms for client orders and host admission, 4.55 ms for combat, 9.82 ms for projection and send, and 5.53 ms for client receipt. Phase medians need not sum to the median tick.

The simulation resolved 28,665,805 shots and 2,771,131 ship losses. One million priority changes needed 25,600 Dominatus evaluations after grouping identical signals per lane and tick. The first commander saw all 50,000 enemy slots at least once in 80 seconds. That measures cumulative coverage for one observer. Its current view averaged 34 enemy ships. The spread run had room to show more individual ships per update, so its traffic was higher. Neither run delivers a live, individually selectable map of 100,000 ships to each player.

For a playable space RTS, keep fleet orders and system totals authoritative. A player zooming into a fight needs a persistent local selection and relevant nearby contacts. The rotating contacts here exercise the budget but would give a poor tactical picture by themselves. There is more evidence for improving that view and packet processing than for splitting combat across authorities.

## How far can the sockets go?

The first unpaced lane sweep used the initial rotating sampler. One lane reached 3.54 Hz over 60 ticks. Eight, sixteen and thirty-two lanes reached 20.71, 28.70 and 28.53 Hz over 240 ticks each. This parallelizes client work and host networking together. Every run used one combat step per tick. The subsequent runs use a cursor that preserves coverage when the view size changes.

| Matched 32-lane dense runs, 240 ticks | Hz without pacing | p95 work | Signed view bytes | Managed allocations |
| --- | ---: | ---: | ---: | ---: |
| JSON envelope | 26.02 | 46.65 ms | 1,938,310,000 | 13.25 GB |
| Packed envelope | 33.15 | 37.90 ms | 1,298,400,000 | 4.31 GB |

Both exchanged 2.4 million inputs and 2.4 million views, with identical aggregate combat counts, 105.6 million detailed records and 8,002 unique enemy slots seen by the sample commander. JSON here carries the same binary view as a base64 field. The [optional codec](network-sessions.md#delivery-boundaries) reduces the signed view volume by 33% and managed allocation by 67%. The earlier 32-lane pair reached 20.22 and 28.53 Hz. Use the paced workload to judge playability.

## When the available bandwidth halves

In two 240-tick trials at 20 Hz, the middle 80 ticks cap signed view bytes at 280 per commander per tick pooled within each lane (448 Mb/s across all lanes). Normal dense views average 541 bytes. Fixed detail rotates who receives a complete observation. Adaptive mode detects the first actual omission, then sets the Limited signal until the configured cap ends. Dominatus chooses Conserve, retaining the entire owned fleet and six opponent records.

| During the cap | New views out of 800,000 | Deliberately omitted | Signed bytes | Per-seat views over 240 ticks |
| --- | ---: | ---: | ---: | ---: |
| Fixed | 413,458 (51.68%) | 386,542 | 223,566,618 | 201–205 |
| Adaptive | 795,168 (99.40%) | 4,832 | 208,984,288 | 239–240 |

Both modes delivered all 800,000 views before and after the cap and accepted all 2.4 million orders. The oldest observed view was one tick behind. Reduced detail changed the contacts available to the controllers and consequently the combat results. Adaptation trades detail for freshness. The cap is an explicit host-side experiment, with no WAN queue, inferred link capacity or transport-level congestion controller.

Repeating in reverse order produced identical delivery and combat counts per policy. Fixed missed 0 and 4 deadlines. Adaptive missed 73 and 8. The first adaptive run had a 95 ms worst tick. Timing covers all three phases, so these trials cannot isolate the cause of that outlier. Clients had to process 381,710 more views in each adaptive trial. The reproducible benefit is view freshness under a known budget. There is no demonstrated timing improvement from adaptation.

## What the test actually does

[NetworkLab](../../tools/Aurelian.NetworkLab/Fleets/FleetTrial.cs) runs one process. Every player has an independent IPv4 loopback UDP socket, an invitation, a lease and a typed `RemoteAgent` channel. Each of 32 host sockets owns a disjoint set of seats. Bootstrap and ten warm-up ticks finish before measurement. All clients stay connected and active together. This advances the earlier [residency and replication experiments](network-replication.md) to repeated end-to-end delivery.

1. Each scripted commander reads its previous observation and sends a fresh advance, retreat or focus-fire order. Targets come from observed contacts. These are replaceable controls with an eight-tick age limit. Clients do not read live ship state.
2. Each [lane](../../tools/Aurelian.NetworkLab/Fleets/FleetLane.cs) drains ingress every 128 submits, then resolves its own seats using [AgentSession](../../src/Aurelian/Aurelian.Networking/AgentSession.cs). Lanes stage disjoint orders. The joins wait for local work and never wait for missing packets.
3. One [FleetBattle](../../tools/Aurelian.NetworkLab/Fleets/FleetBattle.cs) computes moves and shots from the same pre-step state, accumulates fire by target, resolves shields and hull, then updates system totals. Destroyed slots return after eight ticks to sustain the load. The 100,000 figure counts persistent slots including respawns. All ships in the dense case occupy one small combat area. Each firing ship targets the corresponding rank of an opposing fleet, avoiding an all-pairs search.
4. Each lane selects per-seat detail using grouped, event-driven Dominatus priorities. It projects the same committed world and sends independent full observations. Clients pump their sockets, check their seat and count newly received ticks. An echo means the view reports the preceding tick's order resolved successfully. The clock includes both halves of the exchange, the shared simulation and scheduling overhead.

The [RTSBenchmark model snapshot](../../tools/Aurelian.NetworkLab/Fleets/RTSBenchmark) supplies two factions, twelve classes, roster weights, combat stats, state and action types. A commander controls a column through its faction's roster. The lab adds multiplayer orders, simultaneous combat, visibility and reinforcement rules. The original sample and dependencies remain untouched. This measures scripted commanders and Dominatus replication decisions. It excludes rendering, pathfinding, autonomous brains for each ship, economy and WAN transport.

## The cost of detail

A full 100,000-ship list for 10,000 players at 10 bytes per ship and 20 Hz would require **200 GB/s** before envelopes. Instead each commander sees live counts and total hull for both factions in its system, all ten owned slots, one pinned opposing ship and a rotating selection of other opponents. Each record contains a stable slot, quantized position, class and hull fraction. The current contact cursor resumes after the last projected slice, even when priority changes. A dropped packet can still skip a slice.

| Priority | Total ship records | Opponent records | Signed packed view |
| --- | ---: | ---: | ---: |
| Explore | 64 | 54 | 741 B |
| Track | 48 | 38 | 581 B |
| Crowd | 32 | 22 | 421 B |
| Conserve | 16 | 6 | 261 B |

A packed order costs 90 bytes. The dense mix averages 44 ship records per observation, including ten owned slots. At 20 Hz this yields 865.6 Mb/s of views plus 144 Mb/s of orders, already beyond a single gigabit in combined application traffic. Full-duplex links have separate directional budgets. `ViewMbps` counts scheduled signed views only. Neither figure includes UDP/IP headers, heartbeats or link overhead. Tick rates here cannot establish Internet capacity.

## Reproduce

Run in PowerShell from the repository root. Server GC is a process setting for the benchmark. The library defaults remain unchanged.

```powershell
dotnet build tools/Aurelian.NetworkLab -c Release
$lab = 'tools/Aurelian.NetworkLab/bin/Release/net10.0/Aurelian.NetworkLab.dll'
$env:DOTNET_gcServer = '1'
dotnet $lab fleets 10000 10 1 32 20 1600 open 0 packed artifacts/local/net6/soak.json
dotnet $lab fleets 10000 10 100 32 20 300 open 0 packed artifacts/local/net6/spread.json
dotnet $lab fleets 10000 10 1 32 30 300 open 0 packed artifacts/local/net6/push.json
dotnet $lab fleets 10000 10 1 32 20 240 fixed 280 packed artifacts/local/net6/fixed.json
dotnet $lab fleets 10000 10 1 32 20 240 adaptive 280 packed artifacts/local/net6/adaptive.json
dotnet $lab fleets 10000 10 1 32 0 240 open 0 json artifacts/local/net6/json.json
dotnet $lab fleets 10000 10 1 32 0 240 open 0 packed artifacts/local/net6/packed.json
```

The arguments are players, ships per commander, systems, lanes, target Hz (zero for unpaced), measured ticks, shaping mode, bytes per seat per tick, codec and report path. Use even player counts, with each faction evenly divisible across systems. A run needs enough free UDP ports for every player and lane. One immediate Windows restart returned WSAENOBUFS (10055) during setup. Retrying after the previous sockets cleared succeeded without changing system settings.

Check the report even if the command succeeds. A successful run requires every order, combat activity, at least one view per seat, matching echoes and zero unexplained view loss, rejected packets or host send failures. Timing is reported separately. `OverBudget` counts work durations exceeding one period (50 ms for unpaced runs). `LateTicks` includes carryover against absolute deadlines at the requested rate. Allocation figures use the runtime's process-wide managed allocation counter, and retained memory is a post-warmup sample. Both include the clients and exclude kernel socket storage. Single observations on a shared workstation can vary.
