# N2.1 · Can Aurelian’s GPU router work reduce replication misses?

**Use CPU selection and 64-client socket batches for the next network experiment.** Keep GPU lookup opt-in. The largest improvement came from distributing the work of sending and receiving views more evenly. The GPU did the lookups quickly, but the round trip to the host often cost more than the CPU work it displaced.

## Deadlines with 10,000 real loopback clients

Each row combines three 360-tick trials at 60 Hz. The deadline is 16.67 ms. Misses show each run and the aggregate. Timing columns are the median of the three run p99s. The last column is the worst scheduled completion across all three. All timing columns are in milliseconds.

| World | Lookup | Socket schedule | Misses per run | Late out of 1,080 | Publish + decode p99 | Completion p99 | Worst completion |
| --- | --- | --- | --- | ---: | ---: | ---: | ---: |
| Sparse | CPU | Fixed | 6 / 0 / 15 | 21 | 14.43 | 17.79 | 38.69 |
| Sparse | CPU | Batches | 1 / 2 / 1 | 4 | 10.42 | 15.40 | 18.48 |
| Sparse | GPU | Fixed | 2 / 1 / 6 | 9 | 12.24 | 15.70 | 28.12 |
| Sparse | GPU | Batches | 1 / 1 / 25 | 27 | 10.37 | 13.71 | 62.37 |
| Dense | CPU | Fixed | 0 / 4 / 0 | 4 | 11.64 | 14.93 | 24.17 |
| Dense | CPU | Batches | 3 / 0 / 0 | 3 | 9.27 | 11.18 | 17.33 |
| Dense | GPU | Fixed | 4 / 5 / 1 | 10 | 13.42 | 16.96 | 21.13 |
| Dense | GPU | Batches | 2 / 5 / 1 | 8 | 11.41 | 15.52 | 21.28 |

With CPU lookup the sparse total fell by 81%. In the dense case publication improved but the miss count moved by only one. The crowded policy sends fewer records. Small counts and run-to-run variation make precise miss-rate predictions unreliable. The sparse GPU batch row illustrates why a good median p99 can coexist with a bad run.

In the sparse CPU control, ten ticks exceeded budget in actual work, including three in which publication alone exceeded 16.67 ms. The other eleven misses required a late start. After batching, three ticks exceeded budget in work and only one additional tick missed its deadline. CPU cycles per delivered view fell from 62,920 to 57,544. This includes both ends of each connection and the harness.

**The longer runs tied on deadline misses.** Across three 20-second sparse runs at 60 Hz, fixed CPU shards missed 1, 7 and 0 ticks. CPU batches missed 5, 0 and 3. Both totaled **8 / 3,600**. Batching lowered the median run p99 completion from 13.92 to 12.02 ms and median cycles per view from 61,583 to 56,972. Use it for headroom. It remains an explicit lab option because it did not consistently eliminate outliers.

For context, the separate LiteNetLib checks using CPU lookup and the N2 manual schedule missed 17 of 360 sparse and 23 of 360 dense deadlines. These single checks are a reference for this machine, with much less sampling than the socket experiment.

## What happens nearer saturation

With CPU lookup and a target of 90 Hz, the sparse control missed 189, 49 and 33 deadlines. The 64-client batches missed 6, 1 and 26. That is **271 versus 33 misses out of 720**. Median run p99 completion fell from 19.21 to 11.30 ms against an 11.11 ms budget. The third repeat narrowed the gap, and neither configuration can promise a reliable 90 Hz.

The catch-up effect is especially visible here. Only 113 of the 271 late control ticks took longer than a full period in actual work. A tick can start late because the preceding tick finished late. Batching cut work overruns to eight and helped prevent that backlog from accumulating.

## What the GPU bought

The fully verified table is usable in the real replication loop. Its cost depends heavily on how often work arrives. These are per-column medians across the three fresh processes. The in-memory controls still decode all clients. Times are milliseconds.

| Sparse world | GPU kernel p50 | GPU service p50 | GPU service p99 | Lookup + select + encode p50 | Process cycles/view |
| --- | ---: | ---: | ---: | ---: | ---: |
| In-memory unpaced, CPU | — | — | — | 0.814 | 6,854 |
| In-memory unpaced, GPU | 0.013 | 0.188 | 0.477 | 0.887 | 6,071 |
| Sockets at 60 Hz, CPU batches | — | — | — | 1.326 | 57,544 |
| Sockets at 60 Hz, GPU batches | 0.078 | 0.945 | 2.472 | 2.148 | 56,875 |

The kernel measures GPU execution alone. Service includes packing the index, staging, submission, completion, timing retrieval and readback. The combined build column measures both GPU service and the remaining CPU work on each tick. CPU rows look up starts during selection.

The unpaced dense memory control is the most promising place for this kernel. Median combined build time fell from 0.612 to 0.540 ms, and process cycles per view fell from 4,299 to 3,415. In the paced sparse socket comparison the CPU saving was only about 1%. The GPU version also added a dependency on the graphics queue before client views could be built. We did not measure concurrent rendering, total system CPU, GPU power or physical network traffic.

One sparse GPU batch run accounts for 25 of 27 overdue ticks in that configuration. Its worst completion was 62.37 ms, with up to 45.71 ms of start delay, 7.61 ms of GPU service and 31.48 ms of publication. These maxima may belong to different ticks. The slowest kernel in that run was 0.114 ms. The evidence supports a costly handoff and backlog, without attributing the entire spike to the GPU.

## What came over from the router studies

The [router viability report](router-viability-experiment.md) and [streaming measurements](router-viability-streaming-results.json) found that four in-flight batches reached 105.74 million input packets/s against 109.43 million for the fastest CPU control while cutting application CPU time per input by about 5×. Depth eight increased latency. The [cooperative classifier](router-gpu-classification-experiment.md) improved one small kernel by 2.96×, yet still lost to the CPU on complete service for that shape. Both studied **host-memory packet policy**. Neither timed real socket transmission.

N2.1 tests two transfers of those ideas against the [N2 fixture](network-replication.md).

- **Route lookup on the RTX 3070.** The new [Visual TypeScript shader](../../tools/Aurelian.NetworkLab/Replication/RouteStarts.v.ts) handles the independent part of replication. One thread finds the start of a stable sample for one observer, neighbor and entity class. There are 10,000 × 9 × 2 = 180,000 independent lookups on each immutable world index. Small lists use the original modulo rule. Large lists perform a bounded lower-bound search for the same ID anchor as the CPU. The CPU path only visits lists it needs. The GPU path computes the complete table, including unused entries.
- **Bounded batches for socket work.** With 16 fixed shards, each worker previously handled 625 sends and the matching local receives as one unit. A delayed worker could hold up the entire world. [PublicationBatches](../../tools/Aurelian.NetworkLab/Replication/PublicationBatches.cs) stripes 160 disjoint batches across the same 16 server sockets. Up to 16 workers claim the next free batch, send up to 64 individual datagrams and service those clients. The final batch in each shard has 49 clients. A join precedes the per-shard ACK drain and age check. No client buffer or baseline is shared across batches. This changes scheduling and the gap between a send and its client poll. It does not pack clients together or reduce the number of datagrams.
- **Keep the commit on the host.** Dominatus still chooses the priority on signal changes. The CPU retains ordered selection, visibility, byte limits, delta encoding and all transport state. The GPU never decides permissions or sends a packet. One world tick must finish before advancing its entity index or reusing its baselines. This rules out copying the router's four-batch ring across game ticks without paying extra age or changing semantics.

The [GPU adapter](../../tools/Aurelian.NetworkLab/Replication/GpuRoutes.cs) uses the existing [RouterGpu](../../tools/Aurelian.RouterResearch/RouterGpu.cs) setup, Aurelian Vulkan allocator, cached coherent readback, prepared command replay, timestamps and completion checks. The reusable readback destination avoids a new large managed array each tick. The original router control still measures its original allocation path. The static table contains dimensions, cell offsets and observer hashes. Every tick uploads 505,536 bytes of cells, bucket counts, starts and ordered member IDs and reads back 720,000 bytes of offsets. The unchanging table is uploaded at setup.

## Measurement and verification

Windows x64, Ryzen 7 7700X, RTX 3070, .NET 10 Release with tiered compilation disabled. The [runner](../../tools/Aurelian.NetworkLab/routing.py) launches fresh processes serially. All variants use the same deterministic 100,000-entity, 10,000-player world, 16 shards, grouped Dominatus and acknowledged deltas. Fixed shards with CPU routing reproduce the N2 control in the current binary. The main 60 Hz comparison rotates the starting variant across three rounds, 360 measured ticks per round and layout. The 90 Hz stress comparison reverses order for the second round. The sparse 1,200-tick comparison uses three pairs. Two more pairs were added after the first went against the short runs, reversing order in the second. LiteNetLib gets one 360-tick comparison per layout. Eight warm-up ticks, shader compilation, Vulkan initialization and network setup are outside timing.

**Deadline accounting.** All scheduled ticks use absolute targets. Completion time starts at the scheduled target and ends after every client and ACK pump. Tick work starts after the pacer returns. Start delay includes both late wakeups and backlog. A deadline miss counts even when later ticks catch up. The ledger records how often work alone or publication alone exceeded a whole period. These counts overlap. Phase percentiles come from separate distributions and cannot be added to reconstruct a tail.

**Verification.** The two validation processes require the Khronos layer and CPU-check all 180,000 entries on every tick including empty lists, padding at the edge of the grid and unused offsets. Each ran 24 measured plus eight warm-up ticks, for 11.52 million comparisons. Their timings include the CPU oracle and are excluded from performance comparisons. Performance runs still reconstruct and check every view, reject stale or behind readers, and compare payload totals, keys, inspections, event counts, priority counts and per-shard view digests across like layouts and durations. Where duration matches, the audit also checks the [original N2 ledger](network-lab/replication.csv). A matched digest is a diagnostic for the deterministic fixture.

The [raw summary](network-lab/routing.csv) keeps all 52 runs, including outliers. All 180 million loopback network views and 24.48 million memory views were current at the end of the simulation tick that sent them. Current by tick does not imply on-time by wall clock. Four socket trials needed one setup retry each. The runner logs Windows error 10055 separately and can retry twice after ten seconds only when client setup has not finished. It never retries an overdue result or a measured delivery failure.

The original router fixture also passed its quick Vulkan validation with eight cases and 118 correctness checks. Outside the main matrix the GPU oracle passed three more world sizes, including a single avatar with no object bucket, 257 observers on three uneven shards and 37 observers in a one-million-entity dense world. These are correctness checks only.

This is still a single-machine CPU and GPU experiment on loopback. It includes the send and receive logic for all 10,000 clients in one process. A worker can pick up both server sends and client reads. A real server on a separate host cannot schedule remote clients, so the gain needs a split-host test. No claim about a WAN, a full game server or a shared rendering workload follows.

## Reproduction

Use the repo's Windows Vulkan setup with DXC, SPIR-V validation tools and the Khronos validation layer. From the Copeland root, choose a fresh directory. The last two commands run individual socket comparisons. Omitting both trailing arguments preserves the N2 behavior.

```powershell
python -B tools/Aurelian.NetworkLab/routing.py artifacts/local/n21-retest
python -B tools/Aurelian.NetworkLab/routing.py artifacts/local/n21-retest --summarize
dotnet run --project tools/Aurelian.NetworkLab -c Release --no-build -- replicate sockets 100000 10000 360 60 16 sparse Grouped delta artifacts/local/n21-retest/batched.json cpu 64
dotnet run --project tools/Aurelian.NetworkLab -c Release --no-build -- replicate sockets 100000 10000 360 60 16 sparse Grouped delta artifacts/local/n21-retest/gpu.json gpu 64
```
