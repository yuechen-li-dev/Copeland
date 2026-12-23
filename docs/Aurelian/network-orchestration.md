# N1.1 · Aurelian transport and Dominatus orchestration

## Decision

Keep the packed .NET socket experiment and LiteNetLib for the next replication test. In this workload the packed sender with event-driven Dominatus used **31% fewer process cycles** than LiteNetLib with one explicit wakeup per tick. Their tick-to-receipt p99s were within 16 µs of each other. That gap is too small to claim a repeatable tick latency lead.

Use ordinary code to own buffers, sequence windows, ACKs, retry deadlines and packet I/O. Use a retained Dominatus policy for changes in link health when those changes need to coordinate actions. For the three retry states tested here the direct implementation remains simpler and cheaper in isolation. A richer reconnect, resync or seat-handover policy is a better reason to retain a brain. The current prototype implements retry policy only.

This follows the [N1 comparison](network-lab.md) and the [N0 ownership contract](architecture/agentic-multiplayer.md). All experimental code lives in the lab. No transport has been selected for shipping.

## What the CPU bought

Three separate processes per configuration, three measured seconds each on Windows x64, Ryzen 7 7700X, .NET 10.0.16 Release. Each direct run delivered 9,000 messages over one real loopback connection, with synthetic 32-byte inputs, 800-byte snapshots and 64-byte commands. There were 360 scheduled ticks and 1,228,800 application bytes per run. Each cell below is a median across three runs. Lower is better.

| Adapter | Million process cycles | Managed bytes | Send p99 ms | Tick p99 ms |
| --- | ---: | ---: | ---: | ---: |
| N1 sockets with ACKs | 782.6 | 84,576 | 0.200 | 0.828 |
| LiteNetLib, wake per message | 201.8 | 125,528 | 0.227 | 0.699 |
| LiteNetLib, wake per tick | 177.6 | 123,936 | 0.217 | 0.706 |
| Packed sockets, direct policy | 124.1 | 9,800 | 0.149 | 0.712 |
| Packed sockets, Dominatus per message | 144.5 | 2,241,800 | 0.170 | 0.767 |
| Packed sockets, Dominatus per tick | 125.2 | 99,080 | 0.163 | 0.709 |
| Packed sockets, Dominatus on feedback change | 121.7 | 9,800 | 0.167 | 0.690 |
| Valve, 64 MB/s, caller-thread flag | 259.6 | 64 | 1.636 | 2.112 |
| Valve, 64 MB/s, tick flush and spin | 13,591.7 | 64 | 1.588 | 1.983 |

Process cycles cover the sender, receiver, workers and measurement harness. The managed column counts allocation after warm-up, excluding native allocation and persistent buffers. Send latency begins before an individual submission. Tick latency also includes sender wakeup, earlier work and buffering. Do not interpret the slight cycle advantage of the event row over the direct row as negative overhead. In a healthy direct run the event policy had already initialized during warm-up and needed **zero** further decisions.

At 150 messages/s the event version used 71.4 million cycles per three seconds versus 113.7 million for the original LiteNetLib adapter and 118.6 million with the tick wakeup. Their tick p99s were 0.638, 0.684 and 0.648 ms respectively. At that rate there was little benefit to consolidating LiteNetLib wakeups.

## Where LiteNetLib saves work

The source audit used the repository commit pinned by the LiteNetLib 2.1.5 NuGet package.

- [LiteNetPeer](https://github.com/RevenantX/LiteNetLib/blob/aa6d03e548b8d23308905431be6f2273a5c0f363/LiteNetLib/LiteNetPeer.cs) swaps unreliable queues, drains them in an update and merges small frames up to its packet budget. A single message can skip the merge wrapper.
- [ReliableChannel](https://github.com/RevenantX/LiteNetLib/blob/aa6d03e548b8d23308905431be6f2273a5c0f363/LiteNetLib/ReliableChannel.cs) merges eligible reliable frames and checks resend timing against the peer's measured round trip. [The packet pool](https://github.com/RevenantX/LiteNetLib/blob/aa6d03e548b8d23308905431be6f2273a5c0f363/LiteNetLib/LiteNetManager.PacketPool.cs) reuses storage.
- [LiteNetManager](https://github.com/RevenantX/LiteNetLib/blob/aa6d03e548b8d23308905431be6f2273a5c0f363/LiteNetLib/LiteNetManager.cs) wakes its logic thread with an event. Our original adapter signaled after every submission. Signaling once at the end of the tick reduced median process cycles by 12%. Its normal 1 ms update loop remains enabled.

The [packed adapter](../../tools/Aurelian.NetworkLab/PackedLink.cs) fills separate motion and command datagrams up to 1,200 bytes. It flushes on capacity or at the end of a tick, reuses buffers, rents storage for outstanding and reordered packets, and acknowledges a group of commands together. A 64-packet window bounds retained state. Unambiguous ACK samples update the round-trip estimate and deviation. Timeouts raise a temporary floor with capped backoff. ACK handling happens on the sender's service cadence, so the estimate includes local scheduling delay.

In the clean relay control, 9,000 messages became 1,560 outgoing data packets and 60 ACKs. The relay saw 1,602 packets with LiteNetLib's tick wakeup. Similar packet counts suggest batching explains much of the gain over N1 sockets. The experiment did not attribute the remaining difference to any one instruction or thread.

## Valve got a second chance

The [Valve adapter](../../tools/Aurelian.NetworkLab/Games.cs) used the native IP path through GameNetworkingSockets.Net 0.3.3. Each budget sets the minimum and maximum in bytes/s. The [probe](../../tools/Aurelian.NetworkLab/ValveProbe.cs) checks the effective rate, samples the sender's reported pending bytes and estimated queue time at each tick end, and measures receive poll intervals. Queue time is the library's estimate. It is not an independently timed packet residence. The extra query is part of the instrumented cost.

| Budget | Queue p99 ms | Timed poll, burst p99 ms | Timed poll, spread p99 ms | Spin, burst p99 ms |
| --- | ---: | ---: | ---: | ---: |
| 4 MB/s | 4.245 | 4.691 | 1.737 | 4.997 |
| 8 MB/s | 2.122 | 2.611 | 1.683 | 3.114 |
| 16 MB/s | 1.061 | 2.500 | 1.756 | 2.084 |
| 64 MB/s | 0.265 | 2.034 | 1.579 | 2.782 |

The queue column uses the original bursts and timed polling. The other columns measure send-to-receipt. Spreading the same per-class payloads across 120 ticks/s reduced peak application bytes per tick from 17,920 to 3,968. At 4 MB/s the reported queue estimate fell from 4.245 to 0.849 ms. Both the budget sweep and the spread control support the N1 pacing hypothesis. Spreading changes when snapshots are generated, so it is a diagnostic control.

The nominal 250 µs sleep produced median poll gaps near 509 µs. Spinning reduced that gap to about 2 µs but took roughly one core, with mixed results on tail latency. At 64 MB/s we also tested the [caller-thread flag](https://github.com/ValveSoftware/GameNetworkingSockets/blob/master/include/steam/steamnetworkingtypes.h) and allowing aggregation with a single explicit flush per tick. With timed polling those gave 1.636 and 1.643 ms send p99. The fastest original-burst tick p99 was 1.983 ms with flush and spin, down from 5.162 ms with the 4 MB/s timed poll. The remaining cost has not been isolated. Encryption, protocol work and the managed callback path differ across adapters.

## What retained state costs

[RetryPolicy](../../tools/Aurelian.NetworkLab/RetryPolicy.cs) runs a real Dominatus utility decision and HFSM through AurelianAgentRuntime. It chooses Stable, Delayed or Recovering from the 60 ms smoothed RTT threshold and a 24-tick recent-timeout window. The chosen state sets the timeout profile. The sender still checks ACKs and deadlines every tick. The event variant advances the brain only at initialization or when either input changes. Time-dependent policies would also need scheduled wakeups.

The [policy replay](../../tools/Aurelian.NetworkLab/PolicyReplay.cs) isolates orchestration from I/O. Each peer has an independent runtime. Ten simulated seconds include 1,500 logical frames per peer at the light rate, with staggered RTT and timeout changes. A second pass verified the committed state and retry timeout against direct C# at every peer step. Each row is one unpaced run. Retained managed memory is a GC estimate, separate from cumulative allocations.

| 1,000 logical peers | Evaluations | State changes | Allocated over 10 simulated seconds | p99 per step |
| --- | ---: | ---: | ---: | ---: |
| Direct per tick | 1,200,000 | 12,000 | 0 B | 0.0036 ms |
| Dominatus per frame | 1,500,000 | 12,000 | 376.96 MB | 1.5293 ms |
| Dominatus per tick | 1,200,000 | 12,000 | 302.56 MB | 1.6273 ms |
| Dominatus on feedback change | 12,000 | 12,000 | 7.94 MB | 0.0140 ms |

The event variant still checked the input bits on all 1.2 million steps. It saved about 97% of the measured cycles versus ticking every brain. Retaining 1,000 independent Dominatus runtimes cost about 4.62 MB versus 0.16 MB for the direct control. The allocation totals include the entire Aurelian wrapper, utility evaluation and active-state lookup. They are not measurements of the Dominatus kernel alone. These are logical peers, not 1,000 live socket pairs.

## When the link changed

One seed per impairment profile, with packet loss and jitter applied in both directions after warm-up. The 80 ms / 3% case used 3,000 messages/s. The 150 ms / 5% and burst-loss cases used 150 messages/s. The latter drops five successive packets per hundred and caps each direction at 32,000 B/s. The relay and extra drain time contribute to CPU totals, so use the direct runs for CPU comparisons.

| Worst command delivery in ms | 80 ms / 3% | 150 ms / 5% | Burst loss |
| --- | ---: | ---: | ---: |
| LiteNetLib, wake per message | 48 | 339 | 73 |
| LiteNetLib, wake per tick | 219 | 1,601 | 168 |
| Packed sockets, direct policy | 244 | 443 | 325 |
| Packed sockets, Dominatus on change | 244 | 454 | 325 |
| Valve, default rate | — | 364 | 326 |

Every measured profile delivered all commands in order. A maximum is sensitive to which packet the relay drops. Packet grouping changes the loss pattern, so these single runs cannot establish a recovery ranking. The 1,601 ms LiteNetLib result is a reason to repeat the test across seeds before adopting the tick wakeup.

In the 80 ms case each packed variant sent 1,568 data packets including eight retries. Each delivered 600 commands and missed 299 replaceable frames. The event brain changed state nine times in nine calls. The per-tick brain made the same nine transitions in 360 calls. All five adapters tested in that profile had 83.3 ms p99 age for the newest available snapshot. At width 20 the metric counts the freshest individual frame and does not imply that every part of a snapshot arrived.

## Limits and reproduction

This is an isolated loopback prototype. Its dedicated blocking receiver per link, connected sockets, bounded retry count, lack of production security and lack of congestion control make it unsuitable for an Internet server as written. A shared receive loop, admission control and tests under sustained multi-peer load are needed before extending the result to an MMO.

Run from the Copeland root with a fresh directory. The [matrix runner](../../tools/Aurelian.NetworkLab/orchestration.py) builds Release, launches cells serially, checks byte integrity, counts, delivery and ordering, and writes the [transport](network-lab/delivery.csv) and [policy](network-lab/policy.csv) ledgers. The recorded matrix includes 114 transport trials with 812,250 submitted frames and eight replays with 4,896,000 peer steps checked. Profile names follow [N1](network-lab.md#packet-impairment). In the ledger, schedule means burst or spread at the sender. The separate burst network profile means correlated loss at the relay.

```powershell
python -B tools/Aurelian.NetworkLab/orchestration.py artifacts/local/network-retest
python -B tools/Aurelian.NetworkLab/orchestration.py artifacts/local/network-retest --summarize
dotnet run -c Release --project tools/Aurelian.NetworkLab -- packed-event wan 3 20 211 event.json
dotnet run -c Release --project tools/Aurelian.NetworkLab -- valve-8-sleep direct 3 20 211 spread.json --spread
dotnet run -c Release --project tools/Aurelian.NetworkLab -- policy Event 1000 policy.json
```
