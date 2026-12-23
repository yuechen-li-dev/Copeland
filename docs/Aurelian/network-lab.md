# N1 · Aurelian transport bake-off

The [N1.1 follow-up](network-orchestration.md) tests the pacing hypothesis below, inspects LiteNetLib's batching and measures a managed socket prototype with three Dominatus schedules. The original N1 data remains available here.

**Keep .NET sockets and LiteNetLib as the two real-time candidates for N2.** The managed socket baseline was competitive with every game stack tested on loopback. LiteNetLib delivered ordered commands through packet loss and used fewer CPU cycles under burst load. TCP with Pipelines also performed well enough to keep as the reliable stream baseline.

The [N0 contract](architecture/agentic-multiplayer.md) keeps transport selection outside the game. These are local measurements of specific adapters. They do not select a production protocol.

The [trial ledger](network-lab/trials.csv) records 70 completed runs and the default Valve send failure. The [capacity ledger](network-lab/capacity.csv) records six independent seat sweeps. Empty cells indicate unavailable counters. Times are milliseconds unless otherwise labelled. The runner rotates the order for subsequent repetitions. The original experiment interleaved the controls as they were added.

## What matters for the next game

For Mountain Pass, the question is how often a steering update arrives too late to influence the next physics step. At 120 Hz that step is 8.33 ms away. Across 333,000 messages in the completed direct runs, every delivery met that deadline on this machine. Under simulated network loss, the age of the newest usable snapshot became a much larger concern.

Three findings shape the next experiment.

1. **A fast individual send can hide the cost of a whole tick.** At 3,000 messages/s, raw UDP delivered the median message in 12.9 µs and LiteNetLib in 49.9 µs. Measured from the scheduled tick, their p99s were much closer at 0.805 and 0.754 ms. LiteNetLib also used substantially fewer process cycles.
2. **Delivery guarantees belong to the action.** Losing a steering sample is tolerable when a newer sample replaces it. Losing a purchase or a seat transfer can change the game. The raw socket control lost six commands under impairment. Our small ACK prototype recovered every command in the sample, but a fixed retry timer left some players waiting hundreds of milliseconds.
3. **The Valve result depends on how Aurelian drives the library.** The [polling and pacing analysis](#why-valve-looked-slow) separates two effects that the headline numbers combine. The tested configuration leaves little time for simulation on a heavy tick. The measurements also give us a concrete way to investigate why.

## Run the experiment

From the Copeland root, use a new output directory for each matrix. The [runner](../../tools/Aurelian.NetworkLab/bake.py) builds the tool, starts a fresh process for each trial, retains failures and checks the recorded JSON before generating CSV. The measured host was Windows x64, Ryzen 7 7700X, 16 logical processors, .NET 10.0.16, Release with tiered compilation disabled. Allow roughly ten minutes for the full matrix. The capacity checks need 10,000 available loopback ports.

```powershell
python -B tools/Aurelian.NetworkLab/bake.py artifacts/local/network-run
python -B tools/Aurelian.NetworkLab/bake.py artifacts/local/network-run --summarize
```

For one trial, pass link, profile, duration in seconds, messages per scheduled lane, seed and output file. The tool binds to loopback. It makes no changes to the machine's network configuration.

```powershell
dotnet run -c Release --project tools/Aurelian.NetworkLab -- udp-ack wan 5 1 101 ack.json
dotnet run -c Release --project tools/Aurelian.NetworkLab -- lite wan 5 1 101 lite.json
dotnet run -c Release --project tools/Aurelian.NetworkLab -- capacity tcp 20 seats.json
```

## Direct delivery

Each trial sends one way over a real loopback connection. Both endpoints share the same process clock. After a one-second warm-up and a 150 ms drain, a paced sender offers a deterministic mix for five seconds. Inputs are 32 bytes at 120 Hz, snapshots 800 bytes at 20 Hz and commands 64 bytes at 10 Hz. Payloads are synthetic and byte-checked. The 20× case bursts twenty frames per scheduled lane on the same connection. The two rates are 150 and 3,000 messages/s, or 20,480 and 409,600 application bytes/s.

Each latency cell below is the median of three independent trial percentiles. Each completed configuration contributed 2,250 samples at light load or 45,000 at heavy load. The first two latency columns per rate start immediately before the send call and end on receipt at the application. Tick p99 includes sender wakeup, earlier sends in that burst and queueing. Measuring only successful receives can hide loss, so the runner also checks missing, reordered, duplicate and corrupt frames.

| Adapter | 150/s p50 µs | p99 µs | 3,000/s p50 µs | p99 µs | 3,000/s tick p99 ms | Managed B/message at 3,000/s |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| UDP sockets | 42.1 | 180.0 | 12.9 | 207.3 | 0.805 | 0.2 |
| UDP with command ACKs | 43.4 | 174.4 | 16.1 | 192.1 | 0.860 | 9.3 |
| TCP + Pipelines | 49.2 | 186.4 | 12.6 | 172.6 | 0.990 | 1.2 |
| LiteNetLib | 47.2 | 202.9 | 49.9 | 218.6 | 0.754 | 9.8 |
| QUIC streams | 89.1 | 232.0 | 35.2 | 172.9 | 1.010 | 135.7 |
| SignalR + MessagePack | 104.9 | 317.1 | 124.9 | 355.6 | 0.819 | 1,105.2 |
| Valve, 250 µs poll | 516.5 | 653.4 | send limit | — | — | — |
| Valve, spin poll | 40.3 | 148.5 | — | — | — | — |
| Valve, raised send budget | — | — | 521.0 | 4,667.0 | 5.101 | 0.0 |

**CPU and allocation are different tradeoffs.** Process CPU time on Windows was too coarse for short low-duty tests, including zero readings. Seeds 102 and 103 also measured process cycles. At 3,000/s LiteNetLib used 335–355 million cycles per five seconds, raw UDP 1.19–1.34 billion, and TCP 1.89–1.94 billion. These counts include sender, receiver and harness. The low per-message latency of sockets involves more work per burst here. Managed allocation excludes native allocations, including Valve and MsQuic buffers. Workload construction is outside the window. No run measures total application memory per player.

### Why Valve looked slow

**At light load, changing the receive loop cut median latency by a factor of 12.8.** Our [Valve adapter](../../tools/Aurelian.NetworkLab/Games.cs) asks for messages, then either requests a 250 µs wait or spins briefly and polls again. The wait is a requested duration. We did not measure actual wake intervals. The timed wait produced a median of 516.5 µs. Continuous polling produced 40.3 µs, essentially tied with raw UDP at 42.1 µs, and consumed 5.02 CPU seconds in a five-second trial. An engine that polls once per game tick would have another delay distribution entirely.

**At heavy load, the default run failed and the measured runs used an explicit rate cap.** The default adapter returned `GNS send: LimitExceeded` before finishing. We kept that failure and separately ran `valve-fast` with both send rate limits set to 4,000,000 bytes/s and the timed receive loop. The three send-to-receipt p99s were 4.667, 4.714 and 4.644 ms.

The [workload](../../tools/Aurelian.NetworkLab/Workload.cs) averages 409,600 application bytes/s, but every twelfth tick submits twenty inputs, twenty snapshots and twenty commands together. That totals **17,920 bytes in one tick**. At the configured rate, that much payload represents **4.48 ms** of transmission budget. The similarity to the 4.67 ms p99 makes sender pacing worth investigating. Protocol overhead, available burst credit, queue occupancy and receiver wakeups could all affect delivery. We did not instrument them individually. This calculation is an estimate, and the default failure is a separate observation.

**The result for Aurelian is still consequential.** At p99 the raised-budget adapter delivered by 5.10 ms into an 8.33 ms step, about 61% of the interval. LiteNetLib delivered by 0.75 ms, about 9%. Simulation can run concurrently, so these fractions measure how long a consumer might wait for fresh data. They do not measure CPU utilization. Valve also delivered all 200 commands in the impaired trials and had the lowest observed p99 snapshot age in the 150 ms profile. That profile had only one seed.

To isolate the cause, cross the two polling modes with 4, 8 and 16 MB/s at the same heavy load. Record the actual poll gaps, pending bytes and queue time. Then stagger the same payload across ticks while holding average bandwidth constant. A tail that shrinks with the rate cap raised or with smaller bursts would support the pacing hypothesis. A tail that tracks poll gaps would point toward the receiver. These comparisons remain unmeasured.

### Which messages paid the delay?

The [per-class ledger](network-lab/direct-20x.csv) preserves the three heavy direct runs for each successful adapter. Each row comes from the matching trial JSON's `TransportMs.P99` and `FromTickMs.P99` under Input, Snapshot or Command. The table uses the median of the three tick-to-receipt p99s in milliseconds. Each trial included 12,000 inputs, 2,000 snapshots and 1,000 commands.

| Adapter | Input | Snapshot | Command |
| --- | ---: | ---: | ---: |
| Raw UDP | 0.766 | 0.892 | 0.914 |
| UDP with ACKs | 0.784 | 0.920 | 0.977 |
| TCP + Pipelines | 0.884 | 1.245 | 1.162 |
| LiteNetLib | 0.744 | 0.753 | 0.696 |
| QUIC streams | 0.913 | 1.146 | 1.136 |
| SignalR + MessagePack | 0.810 | 0.828 | 4.075 |
| Valve, raised send budget | 4.989 | 5.232 | 5.224 |

Valve's long tail reached all three classes. SignalR showed a different pattern. Its aggregate tick p99 was 0.819 ms, yet commands alone reached 4.075 ms. Commands made up only one message in fifteen and always occurred on the heaviest ticks. The current schedule cannot separate the effect of message type from the timing of the burst.

## Packet impairment

The [relay](../../tools/Aurelian.NetworkLab/NetworkProfile.cs) forwards actual UDP packets in both directions after warm-up, including retries and acknowledgements. One seed per condition makes these exploratory results. Transport batching, control packets and scheduling change which messages encounter a drop. The same seed applies the same distribution, without guaranteeing identical application losses. Wait up to 1.5 seconds after the last scheduled tick for outstanding deliveries.

| Profile | Nominal round trip | Per-way jitter | Loss |
| --- | ---: | ---: | --- |
| relay | 0 ms | 0 | No injected loss |
| near | 30 ms | ±2 ms | 1% |
| wan | 80 ms | ±8 ms | 3% |
| far | 150 ms | ±12 ms | 5% |
| burst | 80 ms | ±4 ms | Five consecutive packets per 100 in each direction, 32,000 B/s cap per direction |

The no-impairment relay added scheduling overhead. Its measured application p99 was about 1.1–1.5 ms. TCP and SignalR were excluded from packet impairment because this relay cannot drop TCP segments below the OS stream. No physical LAN, WAN, router, cross-host clock or kernel packet capture was used.

### The 80 ms case

| Adapter | Missing of 750 | Commands missing of 50 | Worst delivered command | Snapshot age p99 | UDP bytes seen by relay |
| --- | ---: | ---: | ---: | ---: | ---: |
| Raw UDP | 20 | 2 | 48.5 ms | 125 ms | 102,400 |
| UDP with ACKs | 17 | 0 | 273.5 ms | 150 ms | 103,084 |
| LiteNetLib | 16 | 0 | 222.8 ms | 91.7 ms | 107,181 |
| Valve | 16 | 0 | 281.2 ms | 133.3 ms | 126,143 |
| QUIC | 0 | 0 | 148.2 ms | 200 ms | 170,888 |

Snapshot age samples the newest arrived snapshot's scheduled tick at 120 Hz. Initial ticks with no data are counted separately. UDP bytes include both directions at the relay before simulated drops, excluding IP, UDP and link headers. Keep the snapshot age distribution separate from the latency of delivered messages. An old, reliable snapshot can show up after the game needs it.

### Which state could the game actually display?

| Snapshot age p99 | No impairment | 30 ms, 1% | 80 ms, 3% | 150 ms, 5% | Burst |
| --- | ---: | ---: | ---: | ---: | ---: |
| UDP | 50 ms | 67 ms | 125 ms | 167 ms | 158 ms |
| UDP with ACKs | 50 ms | 67 ms | 150 ms | 167 ms | 158 ms |
| LiteNetLib | 50 ms | 67 ms | 92 ms | 175 ms | 158 ms |
| Valve | 50 ms | 67 ms | 133 ms | 158 ms | 158 ms |
| QUIC streams | 50 ms | 67 ms | 200 ms | 408 ms | 242 ms |

At 20 Hz there is already a 50 ms interval between snapshots. Across the four impaired cases the raw UDP control lost 6 of 200 commands. All four command reliability implementations delivered 200 of 200 in order within the observation window. The fixed retry timer in the socket prototype still cost 228 ms on the worst command in the near case. Prioritize fresh, replaceable motion samples independently from reliable commands. Compare adaptive retries and congestion handling before considering any custom transport for deployment.

## What actually ran

- [Socket adapters](../../tools/Aurelian.NetworkLab/SocketLinks.cs) use a connected UDP sender and a reusable asynchronous receive buffer, or a TCP stream with NoDelay and length-framed PipeReader. Raw UDP is a best-effort control for all three classes.
- [UDP with ACKs](../../tools/Aurelian.NetworkLab/AckLink.cs) adds four bytes to commands and a four-byte ACK. It buffers up to 256 positions, ignores duplicates, and retries after 200 ms up to five times. This intentionally narrow experiment has no production authentication, congestion controller, peer lifecycle or failure recovery. Keep it on loopback.
- [LiteNetLib 2.1.5 and GameNetworkingSockets.Net 0.3.3](../../tools/Aurelian.NetworkLab/Games.cs) use unreliable inputs and snapshots plus reliable ordered commands. LiteNetLib uses immediate receive callbacks, 1 ms updates and an explicit wake on send. Valve uses its native IP connection and NoNagle flags. The short poll and spin variants measure the callback pump as part of the application.
- [QUIC](../../tools/Aurelian.NetworkLab/QuicLink.cs) uses three unidirectional reliable streams and a locally pinned ephemeral certificate. One stream per class isolates ordering between classes. This does not test QUIC DATAGRAM.
- [SignalR](../../tools/Aurelian.NetworkLab/SignalLink.cs) uses Kestrel, WebSockets, binary MessagePack and one-way hub sends. The adapters have different framing, encryption and reliability guarantees. Handshakes are outside steady-state timing.

## Connection capacity

[Capacity](../../tools/Aurelian.NetworkLab/Capacity.cs) held 2, 20 and 10,000 real clients open concurrently for each managed socket family. Every client submitted one tagged 32-byte request to its N0 seat and verified the reply. The server accepted all 10,000 TCP connections in 2.09 s and verified a sequential sweep in 190 ms. The corresponding connected UDP socket setup took 0.92 s and its sweep took 705 ms. UDP used one server socket with per-endpoint records. TCP used a server socket per accepted client. Both endpoints ran in the same process.

This measures residency and identity routing. N2 should compare interest filtering and encoding at fixed payload budgets. Sustained concurrent peers, stalled receivers, dense crowds and distributed authorities are still open. No result here qualifies MMO gameplay or changes Mountain Pass.
