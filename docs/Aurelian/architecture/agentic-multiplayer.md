# N0 · Agentic multiplayer

## Decision

Treat the seat of a playable actor as the unit of control. A controller can live on a device, in a Dominatus policy, in a model service or in a replay. The authoritative game resolves the same typed actions in each case. A controller may run in the game process, so single player does not need a network connection.

Design for partitioning, run the first game on one authority and measure transport performance separately. [N1](../network-lab.md) exercises delivery choices outside the runtime. No transport package is required by a game.

## What already exists

| Existing code | Reuse | Missing piece |
| --- | --- | --- |
| [World agents](../../../src/Aurelian/Aurelian.World/Agents/AgentAuthoring.cs) | Authored identity and typed state | A live controller can change without respawning the actor |
| [GameSession](../../../src/Integrations/Aurelian.Games/Shell/GameSession.cs) | Device edges, fixed steps, local presentation and saves | A server keeps ticking when a client pauses or loses focus |
| [Dominatus runtime](../../../src/Aurelian/Aurelian.Runtime/Dominatus/Inspection/AurelianAgentRuntime.cs) | Independent brains, policy ticks and inspection | A policy checkpoint captures only decision state. Replicate game-owned views |
| [TinyFarm](../../../Games/TinyFarm/TinyFarm.Core/GameIntents.cs) | Actor, sequence, typed action, result, events | Bind source identity at ingress. Map a semantic command to the existing resolver |
| [Piper](../../../Games/MountainPass/PiperDriver.cs) and [RallyControls](../../../Games/MountainPass/RallyControls.cs) | Bounded observation, 8 Hz decisions, shared actuator and 120 Hz physics | Supply an individual input buffer for each car |

The shared [AgentSeat](../../../src/Aurelian/Aurelian.World/Agents/AgentSeat.cs) is the admission gate with [executable examples](../../../tests/Aurelian/Aurelian.World.Tests/AgentSeatTests.cs). [N3](../network-sessions.md) binds local and remote controllers to these seats in Aurelian.Networking. Mountain Pass uses it for a two-process time trial. TinyFarm remains a command example.

## A control tick

1. The host maps an authenticated participant to a seat for an existing `GameAgent<TState>.Id`. Within a session, retain one seat per actor ID and never recycle that identity for a different lifetime. The simulation thread serializes assignment, release, admission and mutation.
2. The game projects a view specific to the seat. A human renderer may need nearby transforms, Piper needs local road geometry, and a model might receive a list of legal destinations. Preserve the observation tick. Never send hidden world state and rely on the client to filter it.
3. A controller produces a typed `AgentRequest<T>` against the lease and observed tick. Remote adapters must bind the lease to the session and the observation to a server-issued revision. The numeric tick alone is a freshness hint. Read participant identity from the connection and choose delivery class and maximum age from the game schema.
4. At the tick boundary check ownership, generation, sequence and age. Recheck after any queue delay. Send accepted input to the actuator or command to the game's resolver in stable tick, actor and sequence order. An admitted request can still fail domain validation. Return the authoritative result and record resolved inputs and events for replay.
5. Emit prioritized per-observer state. A remote display interpolates snapshots. Prediction and reconciliation remain game-specific. No cross-machine floating-point lockstep assumption is required.

A reassignment increments the generation even when the same human returns. Clear held controls and invalidate outstanding observations on transfer. A delayed release or decision for the previous lease cannot affect the replacement. A timed-out driver gets a game-defined neutral or braking action until a successor takes over. An LLM can issue a longer-lived tactical directive to an authorized local policy. Inference never blocks a tick or gives two controllers simultaneous steering authority.

## Delivery and overload

| Class | Example | Policy |
| --- | --- | --- |
| Latest input | Steering, throttle, held movement | Full current sample with sequence. Gaps are fine. Expire abandoned controls. Treat one-shot edges separately |
| Ordered command | Purchase, use item, change goal | Independent contiguous sequence starting at 1 per lease. Retry a gap. A stale command consumes its position with a terminal rejection. Replay the stored result on duplicate |
| Observation | Road preview, nearby transforms | Drop old views. For deltas require an acknowledged baseline and provide full resync |
| Session | Join, seat change, disconnect | Reliable, ordered, bound to the authenticated session. Host chooses the controller kind |

The gate tracks two inbound sequence counters and blocks duplicates within one live lease. A future session must bound its result cache and retain durable transaction IDs for persistent effects across reconnects. Reject invalid envelopes without advancing the counter. Ordered producers must repair a malformed sequence or renew the lease. Coalesce latest inputs before simulation. Backpressure or reject excess commands explicitly. Bound every peer's staging memory and disconnect peers unable to drain session traffic.

## Scaling boundary

One partition owns writes to a given actor. Keep participant, connection, actor and partition IDs independent. Start with one partition. Later handoff requires a tick boundary, a single ownership epoch, acknowledged state and a cutover that fences stale writes. The transport need not know which worker hosts an actor.

[N2](../network-replication.md) measures observer selection and encoding independently of socket I/O. Its sparse and crowded worlds use spatial cells, team visibility, event-driven priorities and per-observer byte limits. With 10,000 observers and 40-byte updates at 20 Hz, broadcasting every other actor would cost about 80 GB/s of payload. Capping each view at 100 actors yields 800 MB/s before compression and rate selection.

N3 binds local and remote seats to a session. N4 exercises two physical cars. [N5](../network-prediction.md) qualifies human prediction and correction. [N6](../network-fleets.md) measures sustained active connections, congestion and dense worlds using a shared fleet battle. N7 needs evidence that a single authority cannot meet the workload. A successful socket residency test says nothing about the cost of simulating 10,000 vehicles.
