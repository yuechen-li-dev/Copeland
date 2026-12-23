# N3 · Local and remote agent sessions

[Aurelian.Networking](../../src/Aurelian/Aurelian.Networking/Aurelian.Networking.csproj) is the reusable session library. It references Aurelian.World and Aurelian.Runtime. A game can use it without NetworkLab, RouterResearch, Vulkan or a third-party transport. The [N0 contract](architecture/agentic-multiplayer.md) defines the ownership rules.

## Run the two-driver proof

From the Copeland root on Windows, build the game and use its normal asset preparation launcher.

```powershell
dotnet build Games/MountainPass -c Release
.\mountain-pass.cmd --network-rally --route Games/MountainPass/Routes/amber.json --output artifacts/local/net3/amber-retest
```

Omit `--route` for Silver Summit. Add `--network-speed 3` for a faster check. Normal pace gives the remote agent about 125 ms per decision, 3× about 42 ms and 8× about 16 ms. The simulation step stays fixed.

[Mountain Pass](../../Games/MountainPass/ForestClearing.Network.cs) starts two independent [Piper brains](../../Games/MountainPass/PiperDriver.cs). The local one produces digital keys. A child process receives a one-seat invitation on standard input and produces simulated analog controls. All observations, requests, retries and results for that driver travel over real IPv4 loopback UDP. The child has no car, world or course assets in its decision loop.

Both entrants issue an ordered ready command. Once both are ready, one host advances both cars on a shared 8 Hz session clock, with fifteen existing 120 Hz physics steps per decision interval. The host retains the road observer, RallyControls, surfaces, finish detection and timing. Each car has its own copy of the course and physics world. This permits a time trial with a common start and no car-to-car collision. The driver sees its own road preview. When the gap is under 20 m, the priority brain selects Track and the game also includes the rival's station. The policy switches to Conserve on finish. The race ends after both drivers acknowledge the shared result through ordered commands.

The game writes `session.json` with process identities, timing, contacts and confirmation state. `session.jsonl` records each resolved request with the original observation tick, sequence, delivery class, admission and game result. Numeric enum values follow the C# declarations. This trace omits transport secrets and does not capture all physics state.

## Measured playtests

Windows x64, .NET 10 Release. These are individual headless runs on one machine. The [solo references](../../Games/MountainPass/README.md#playtest-with-piper) use the same digital and analog modes. Times below are simulated stage seconds. Both drivers completed every stage with zero chassis contacts and both ordered finish confirmations.

| Stage | Pace | Local keys | Remote analog | Remote inputs on observation tick | Remote inputs one tick later |
| --- | ---: | ---: | ---: | ---: | ---: |
| Amber Hollow | 1× | 104.85 | 105.80 | 846 | 0 |
| Silver Summit | 3× | 208.25 | 211.98 | 1,689 | 2 |
| Amber Hollow | 8× | 104.85 | 109.13 | 183 | 566 |

At 1× both times match the solo references to 0.01 s. Three priority decisions handled four signal changes. The remote driver sent six command retries while waiting for the 8 Hz host. Each command resolved once. At 8× many controls were already one tick old when applied. The accelerated runs were development pilots before the explicit leave message and in-flight duplicate handling were finalized. Use the normal-speed run as the integration reference. The [run records](network-lab/sessions.json) include per-driver measurements and host counters. These are controller decisions, not physical keyboard or controller recordings.

The extracted scheduler and UDP send helper also passed a 360-tick N2.1 sparse replay with 100,000 entities, 10,000 clients, 16 shards and 64-client batches. The 3.6 million views, bytes, key counts, events, decisions and per-shard digests matched the N2.1 baseline. No tick missed 60 Hz in this single regression run. For deadline variability see the [repeated N2.1 trials](network-routing.md).

## Bind a game

Implement [ISessionGame](../../src/Aurelian/Aurelian.Networking/AgentChannel.cs) over the game's authoritative state. Supply existing actor IDs, one immutable view type, a typed intent and a typed command result. Keep these values small and serializable by System.Text.Json. The [test game](../../tests/Aurelian/Aurelian.Networking.Tests/SessionTests.cs) is a minimal working example.

```csharp
using Aurelian.Networking;
using Aurelian.World.Agents;
using System.Net;

// In the host, game implements ISessionGame<View, Intent, Result>.
using var host = new AgentSession<View, Intent, Result>(
    game, ["player", "rival"], new IPEndPoint(IPAddress.Loopback, 0));
var player = host.AttachLocal("player", "device-1", ControllerKind.Human);
var invite = host.Invite("rival", "policy-2", ControllerKind.Dominatus);

// Deliver the endpoint and invitation to that participant over a trusted channel.
// Pump accepts the hello. Publish issues the initial observation.
host.Pump();
host.Publish();
```

On the remote side, construct `new RemoteAgent<View, Intent, Result>(endpoint, invite, Describe)` and dispose it when leaving. Pump regularly even if the agent thinks slowly. A session without a listen address has no sockets. The local channel and the remote agent's `Channel` have the same API.

1. Read `channel.Latest` once, compute the intent and pass that observation to `channel.TrySubmit(observation, intent)`. The channel refuses a superseded observation. A slow external planner should check its decision against the current view before submission. Keep inference off the simulation thread.
2. Call `host.Advance()` on each fixed step. It pumps ingress, expires leases, resolves commands then coalesced inputs in ordinal actor order, clears expired holds, calls the game step once and publishes new views. No waiting for controller responses. `host.Pump()` can run more often between steps. The session and each client are single-threaded. Marshal asynchronous results onto their owning thread.
3. Consume ordered acknowledgements with `channel.TryTakeReceipt(out var receipt)`. Check admission and then the game-specific result. Subscribe to `host.Resolved` for recording. A successful submit means queued or sent. Admission and successful execution are separate outcomes.
4. Call `host.Release(lease)` or attach a replacement. The actor persists. A new generation and binding fence off old traffic, pending decisions and cached results. The game implements `ClearInput` to neutralize controls on expiry or handover.

## Delivery boundaries

The defaults below describe the JSON session. [N6](network-fleets.md) also exercises two optional controls.

- Pass matching `ISessionCodec<TView, TIntent>` instances to both endpoints to pack view and intent bodies. Packet kinds distinguish the formats. The authenticated binding supplies the seat, and the session still carries the revision, observation tick and intent sequence. Receipts and lifecycle packets keep their JSON encoding. There is no codec negotiation.
- Set `host.ViewByteBudget` to cap the total signed remote view bytes per publication. The default is unlimited. The next publication starts allocating at the first missed seat whose view could fit the entire budget. A zero budget suspends remote views. Local observations and command receipts continue. `ScheduledViewBytes` counts admitted bytes before socket sends and `ThrottledViews` counts intentionally omitted observations. Projection and encoding still run for omitted views.

- **Authority.** The host assigns participant, controller kind and actor. A random binding and signing key are unique to one invitation. Only the first authenticated hello pins the endpoint. Frames have a version marker, kind, binding, typed JSON and HMAC-SHA256. A separate host-only key binds each issued observation to its actor index, generation and tick. The controller cannot select another seat, delivery class or age limit. `Describe` is a pure schema check on both ends. Mutable gameplay rules belong in `Resolve`.
- **Input.** One replaceable input per seat. A higher sequence wins. Gaps are allowed. On resolution [AgentSeat](../../src/Aurelian/Aurelian.World/Agents/AgentSeat.cs) rechecks the lease, sequence and age. Mountain Pass accepts the current or preceding observation. Without a fresh sample it clears the actuator and brakes.
- **Commands.** Each controller has one outstanding ordered command. The remote client retries the exact original bytes every 50 ms while pumped. A duplicate of the most recently completed sequence gets its cached result. A stale command consumes its position with terminal rejection. There is no persistent transaction log across reconnects.
- **Lifetime.** The remote client sends a hello on startup and every 100 ms. The host handles a signed leave on the next step or times out after 120 silent session ticks by default. A replacement requires a new invitation. Command retries and heartbeat timing use wall time. Input expiry and seat timeouts use simulation ticks.
- **Publication.** The [event-driven Dominatus policy](../../src/Aurelian/Aurelian.Networking/Priorities.cs) coalesces identical changed signal sets within each tick. Real driver brains remain independent. The [CPU scheduler](../../src/Aurelian/Aurelian.Networking/PublicationBatches.cs) claims disjoint ranges of 64 slots with a single-batch fast path. Projection, game callbacks and encoding stay on the authority thread. Only the prepared sends can run in parallel. The [N2.1 lab](network-routing.md) consumes the same scheduler, priority implementation and UDP send helper.
- **Limits.** Full views supersede older views. Every datagram including header and tag must fit 1,200 bytes. Oversized game messages throw. Ingress defaults to 1,024 datagrams per host pump. There is no fragmentation, delta baseline, congestion control, durable identity service or public matchmaking here. Protect invitation delivery separately. Packet bodies are readable on the wire. This is a trusted-session building block, with no public Internet deployment qualification. The N2 capacity measurements used a different codec and do not qualify this session protocol for 10,000 clients.

## Verification

```powershell
dotnet test tests/Aurelian/Aurelian.Networking.Tests -c Release
dotnet test tests/Integrations/Aurelian.NetworkLab.Tests -c Release
```

Checks cover mixed local and remote play, 130 remote observers over three batches, bounded command retry and receipt replay, forged and truncated frames, wrong endpoints, invalid views, sequence gaps, expiration, release, reassignment and cross-session replay.

For the playable shared-world race, car contacts and mid-stage human control, see [Mountain Pass N4](network-racing.md). The N3 time trial remains available as an independent comparison.
