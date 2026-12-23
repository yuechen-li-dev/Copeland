# N2 · Replicating 100,000 entities to 10,000 players

**Use the handrolled .NET UDP lane and grouped Dominatus priorities for the next lab step.** Keep LiteNetLib as the comparison. Sockets delivered about 49% more personalized updates per second in both layouts at saturation. They also used about 30% fewer process cycles per delivered view. Most of the time went to moving data and running the clients. Optimizing policy dispatch bought much more memory headroom than tick time.

## Capacity and deadlines

Median of three unpaced runs per row, 180 ticks each, 16 shards. Each trial sends 1.8 million views. The same world is replayed each time, reversing the transport order in the second round. Each column is a median of the three run statistics. Times are whole-world milliseconds for a server plus 10,000 local clients. No round-trip latency is inferred.

| World | Transport | Ticks/s | Tick p50 | Tick p99 | Select + encode p50 | Publish + decode p50 | Cycles/view | Retained MB |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Sparse | Sockets | 105.44 | 8.92 | 14.48 | 0.91 | 7.55 | 58,666 | 30.76 |
| Sparse | LiteNetLib | 70.88 | 12.75 | 20.49 | 0.93 | 11.23 | 83,538 | 174.22 |
| Dense | Sockets | 108.45 | 8.66 | 13.65 | 0.59 | 7.60 | 56,747 | 30.76 |
| Dense | LiteNetLib | 72.95 | 12.19 | 20.65 | 0.62 | 11.05 | 80,162 | 171.47 |

The serial world step and index rebuild took about 0.46 ms at median. At four, eight, twelve and sixteen shards the sparse socket sweep reached 40.2, 70.2, 90.2 and 111.6 ticks/s. LiteNetLib reached 27.4, 45.9, 66.0 and 75.6. These are short 80-tick samples. The worker count limits concurrent jobs and sets the number of server sockets. Shards share one read-only world for the duration of a tick.

**Paced delivery** uses an absolute schedule. A miss means completion after the next scheduled boundary, including wakeup delay and any backlog. Tick time measures actual work after wakeup. Catching up later can produce an average of 60 Hz with many missed deadlines.

| World | Requested Hz | Ticks | Socket misses | LiteNetLib misses | Socket p99 ms | LiteNetLib p99 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Sparse | 20 | 100 | 0 | 0 | 16.57 | 22.44 |
| Dense | 20 | 100 | 0 | 0 | 15.04 | 31.55 |
| Sparse | 30 | 600 | 0 | 1 | 16.71 | 21.62 |
| Sparse | 60 | 360 | 16 | 100 | 19.53 | 20.69 |
| Dense | 60 | 360 | 0 | 95 | 13.61 | 20.46 |

At 90, 100 and 120 Hz on sparse sockets, 52, 131 and 240 of 240 ticks respectively were late. At 120 requested, the loop ran at 104.2 Hz. The unpaced ceiling leaves too little room for jitter at those rates. Even 60 Hz was sensitive to layout and scheduling.

At 20 Hz, aggregate outbound application payload was 596 Mb/s sparse and 460 Mb/s dense. At 60 Hz that rose to 1.80 and 1.38 Gb/s respectively, before IP, UDP, transport headers or reverse ACKs. This alone exceeds a gigabit link at 60 Hz. The full-snapshot sparse control reached 62.4 ticks/s on sockets and 44.0 on LiteNetLib. It acknowledged every view versus one in twenty with deltas, so the rate difference includes reverse traffic.

## What ran

The [runner](../../tools/Aurelian.NetworkLab/Replication/ReplicationLab.cs) drives 10,000 distinct IPv4 loopback clients and 100,000 entities on one Windows x64 Ryzen 7 7700X (8 cores, 16 logical processors), .NET 10.0.16 Release with tiered compilation disabled. Player avatars are the first 10,000 entities. Every client gets a personalized view every tick. A tick includes server and client work. One million delivered views per second means 100 updates/s for each of 10,000 clients.

1. [Advance and index](../../tools/Aurelian.NetworkLab/Replication/ReplicaWorld.cs) once on the main thread. All avatars and every fifth other entity move. About 1% change status each step. The sparse fixture uses a uniform distribution. The dense fixture keeps 50,000 entities including all avatars in nine of the 4,096 cells. Both use seed 211.
2. [Choose a priority](../../tools/Aurelian.NetworkLab/Replication/Priorities.cs) on first observation or a change in the three input flags. The crowded flag comes from at least 100 players in the observer's cell. Focus and bandwidth limits are staggered synthetic signals on a 160-tick cycle. These exercise transitions independently of transport performance. No live congestion feedback is implied.
3. Gather self and a bounded sample from the surrounding 3×3 cells. Player and object lists are ordered by entity ID. Each list contributes up to 16 candidates in the center and eight per neighbor, at most 160 inspections per observer plus index lookups. One quarter of objects are team-only, filtered before serialization. The sampler trades completeness for bounded work. It does not guarantee nearest neighbors, eventual coverage, or visibility of every object in a crowd.
4. [Encode and reconstruct](../../tools/Aurelian.NetworkLab/Replication/SnapshotCodec.cs) one application datagram per observer. Each little-endian record has an ID, quantized X and Z, heading and status. An acknowledged full key anchors a 64-slot change mask and a compact mask. Four signed byte differences handle small changes for the same entity. Other changes carry all 12 bytes. A new key is due every 20 ticks, staggered by observer. Until its eight-byte ACK arrives the server sends complete views. Missing a delta has no effect on later deltas. A receiver checks the observer, tick, key, size, masks, self and reconstructed checksum before advancing. The checksum is a diagnostic for this local fixture.
5. [Publish and pump](../../tools/Aurelian.NetworkLab/Replication/ViewChannel.cs) on contiguous observer shards. Each shard owns one server socket. The handrolled path writes directly into reusable buffers, addresses client endpoints with cached socket addresses and uses nonblocking client receives. LiteNetLib 2.1.5 uses connected peers, manual polling and updates on both ends, auto-recycling, one inbound packet per client poll, and unreliable delivery for views and ACKs. Manual mode avoids 10,000 client threads. Both paths run the same codec, priority logic and validation. LiteNetLib still manages connections. The raw UDP path implements only this replication lane.

| Priority, highest first | Selection | Record cap including self | Maximum application bytes |
| --- | --- | ---: | ---: |
| Conserve on bandwidth limit | Players first | 16 | 225 |
| Track on focus | Players first | 48 | 609 |
| Crowd on local density | Players first | 32 | 417 |
| Explore otherwise | Objects first with 12 slots reserved for players | 64 | 801 |

**Why the sample order matters.** In the first crowded prototype, choosing a start offset modulo the changing bucket length reshuffled many slots when a single actor entered or left. Deltas cost 101.5% of full views. Anchoring large buckets to an observer-specific entity ID and binary-searching it in the sorted members stabilized the sample. The final pass also includes team filtering and uses player counts for crowd detection. At 180 ticks the sparse view averaged 54.81 records and 374 bytes, saving 44.5% against full encoding of the same views. Dense averaged 33 records and 288 bytes, saving 30.3%. The dense policy deliberately sends less. A crowd at identical visibility requirements could be more expensive.

## Dominatus optimization

The [N1.1 replay](../../tools/Aurelian.NetworkLab/PolicyReplay.cs) now groups identical feedback events. N2 applies the same idea to priority changes. Each shard retains one AurelianAgentRuntime running a real Dominatus utility decision and HFSM. Each observer keeps its own previous input and result. On an input change the first observer with that complete input runs the brain. Others with that input in the same tick reuse the decision. Peer identity, permissions, membership, slot data, keys and ACKs stay independent. The direct control evaluates equivalent C# branches.

This optimization is local to the lab's policy dispatch. It depends on distinct winning scores, zero hysteresis, zero commitment and no dependence on time, previous decisions or per-agent effects. It would be incorrect to share the driver, a reconnect backoff, or another history-dependent brain this way. Input detection still runs per peer. The policy clock uses logical steps and does not drive deadlines.

| Retry replay, 10,000 peers | Calls | Process cycles, millions | Allocated MB | Incremental retained MB | p99 ms per fleet step |
| --- | ---: | ---: | ---: | ---: | ---: |
| Direct every step | 12,000,000 | 195.7 | 0 | 1.596 | 0.0470 |
| Individual on change | 120,000 | 1,251.4 | 79.36 | 46.240 | 0.2768 |
| Grouped on change | 4,800 | 116.3 | 2.89 | 0.065 | 0.0362 |

Each policy replay measured 1,200 steps and verified committed state and retry timeout over another 12 million peer steps at 10,000 peers. All three recorded 120,000 transitions. Grouping saved 90.7% of process cycles and 96.4% of allocation versus individual event dispatch. The direct replay runs on every step. Use the next comparison for direct code with **the same event gating**.

| In-memory replication, 200 ticks | Sparse select + encode p50 ms | Dense select + encode p50 ms | Sparse allocated MB | Sparse retained MB |
| --- | ---: | ---: | ---: | ---: |
| Direct on change | 0.767 | 0.445 | 2.01 | 27.45 |
| Individual Dominatus on change | 0.805 | 0.478 | 31.07 | 78.75 |
| Grouped Dominatus on change | 0.775 | 0.445 | 9.13 | 27.53 |

Here 49,999 changed inputs led to 12,800 evaluations with grouping. The same authoritative views came out of direct, individual, grouped and full encoding. The main gain is retaining 16 brains instead of 10,000. Direct event handling remains the lowest-allocation control. This test includes other replication buffers in retained memory. All MB use decimal units.

The separate 180-tick live socket controls retained 30.67 MB direct, 82.04 MB individual and 30.76 MB grouped in the sparse world. They used 59,409, 59,390 and 59,067 cycles per delivered view respectively. Their rates were 94.5, 103.1 and 89.8 Hz. In the dense world the same order gave 113.6, 101.1 and 110.5 Hz. These single runs change rank, and the additional sparse grouped result is below the three primary repeats. There is no evidence here for a repeatable end-to-end speedup from grouping alone.

## Evidence and boundaries

The [replication ledger](network-lab/replication.csv) contains 51 trials. All 83.6 million network views (50.8 million socket and 32.8 million LiteNetLib) and 16 million in-memory views decoded and were current at the end of their own simulation tick. That says nothing about whether the tick ran on time. Each process excludes setup, eight warm-up ticks and a final drain from timing. The runner checks per-client totals and rejects stale, missing-key or behind clients during audit. Each row carries the authoritative per-shard view digests. The audit compares these, priority counts and event counts for matching shard count, layout and duration. It compares payload size and key counts across like encodings. The [policy ledger](network-lab/replication-policy.csv) records six isolated replays.

Three LiteNetLib launches in the final matrix hit Windows socket error 10055 during bind. All succeeded after a ten-second pause. The runner retains failed bind logs locally and counts retries in the ledger. It never retries a measured failure. Both adapters require 10,000 free client ports plus server ports. Setup and handshake speed are outside the throughput comparison.

Allocation is process-wide managed allocation during the measured window. Retained memory is an estimate after forced collection before measurement. The working set includes both server and clients. Windows process cycle totals include all process threads. Per-stage times include parallel dispatch and joining. The memory control still encodes and decodes every observer. All capacity results are for a single local process running synthetic movement, short trials and one packet per view. There is no gameplay input stream, simulation of 10,000 vehicles, production authentication, Internet congestion, delayed ACK load or distributed authority. Client sockets are distinct and server shards share one simulation. Longer RTTs can keep the writer sending full keys while awaiting acknowledgement. Measure this before budgeting WAN traffic.

**Recommendation.** Start with 20 Hz for world replication and treat 30 Hz as a candidate for latency-sensitive views. Keep the simulation tick independent. The 20-second sparse 30 Hz socket run had zero misses and LiteNetLib had one. Test remote hosts, isolated slow clients, history-aware priority fairness and reliable session traffic before committing to a public server budget. The [session and seat contract](architecture/agentic-multiplayer.md) remains the next game integration boundary.

## Reproduction

Run from the Copeland root with a fresh output folder. The [matrix runner](../../tools/Aurelian.NetworkLab/replication.py) builds Release and runs cells serially in separate processes. The last command runs a single sparse socket trial. A target of zero runs unpaced.

```powershell
python -B tools/Aurelian.NetworkLab/replication.py artifacts/local/n2-retest
python -B tools/Aurelian.NetworkLab/replication.py artifacts/local/n2-retest --summarize
dotnet run -c Release --project tools/Aurelian.NetworkLab -- replicate sockets 100000 10000 360 60 16 sparse Grouped delta artifacts/local/n2-retest/single.json
```
