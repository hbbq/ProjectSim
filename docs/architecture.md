# Architecture and execution

The five logical layers share one library. Dependencies point toward lower layers; there is no plugin framework or compatibility layer.

| Layer / namespace | Responsibility |
| --- | --- |
| Core | Fixed tick clock, specified seeded RNG, simulation/session controls. No Apple World concepts. |
| Mechanisms | Arbitrary `Entity`, activity lifecycle, sequential plan executor, async-capable controller contract and decision coordinator. No spatial/life/domain assumptions. |
| Domain | Continuous positions, inclusive world bounds and optional spatial/nutrition capabilities. |
| AppleWorld | Entity-owned tree production and animal metabolism/movement; concrete activities and rule-based/delayed controllers; simulation composition. |
| Experiments | Typed configurations and presets composing Apple World. The settings schema lives beside the concrete rules. |

An entity need not be alive, spatial, intelligent or actionable. Only Apple World's animal runtimes use animal eligibility rules. Controllers receive detached read-only observations, never authoritative entity/context references. Concrete activity contexts contain the authoritative actor and world; only serialized simulation execution calls them.

## Activities and sequential plans

An `ActivityRequest<TContext>` is immutable intent; `Create()` produces a new activity instance when that step is reached. `Activity<TContext>` starts Pending, then becomes Running, Completed, Failed or Aborted. Lifecycle methods are guarded; terminal status is set before completion/abort callbacks to prevent duplicate terminal effects.

- `OnStart` validates **current** state. Rejection must have no start effects. Accepted starts may reserve resources. Return Complete for immediate activities.
- `OnTick(context, simulatedSeconds)` performs ongoing work and returns Continue, Complete or Fail.
- `OnComplete` applies completion effects once.
- `OnAbort` compensates for interrupted work. Runtime failure also calls abort cleanup for a previously running activity. There is no generic rollback.

`PlanExecutor<TContext>` owns one current activity and a queue. Completed steps advance automatically at the next boundary; no controller call is needed for transitions. Start failure or runtime failure discards the tail and requests reconsideration. Completion/abort also requests reconsideration. Replacement aborts the old activity and discards its tail; an identical current-plus-remaining request sequence is retained to avoid resetting progress. `Decision.Keep()` explicitly preserves execution. Dead/removed actors abort activities and cancel pending requests.

Apple World's `MoveTo` travels toward a static destination over successive ticks, bounded by speed and coordinates, charging actual distance. It completes when the destination/required range is reached. Resolution can cause a final step to move inside the requested range. Future route or moving-target activities can use the same lifecycle; no pathfinding dependency exists.

`PickAndEat` checks compatibility, life, tree, distance and availability at start, then removes one apple. It feeds once on successful completion, capped at maximum satiety. Abort returns the reserved apple if the tree still exists and has capacity; otherwise it is discarded. Basal metabolism runs during eating, so an animal can starve before nutrition arrives. `Wait`/`Rest` occupy simulated time without continual decisions.

## Tick boundaries and decision timing

Tick zero is initialized state. `TryStep()` works at the current boundary t:

1. Capture one observation for all new requests. In ascending actor ID order, issue requests for eligible actors whose interval is due or whose plan requested reconsideration. A pending request prevents a second request for that actor.
2. If any due Scheduled/Synchronous request is unfinished, return false. Clock, production, metabolism and activities do not advance. Repeated polls do not duplicate requests.
3. Freeze eligible ready results, then apply them in ascending actor ID order. Keep the existing plan or replace it. Start activities in ID order, validating each at its actual start. Immediate steps can advance in sequence at this boundary. Competing apple reservations are serialized; one apple cannot feed two actors.
4. Advance the clock by `tickSeconds`. Trees perform due production. Then, in ID order, each animal consumes basal energy before ticking its own activity; death aborts before that actor performs further work. Activities charge movement or complete eating. Movement deaths also abort/cancel execution.
5. Record history. A subsequent call starts the next step/request at this new boundary.

Intervals schedule periodic reconsideration in simulated seconds, not tick counts. Plan completion/failure/abort may request earlier reconsideration. When a pending request occupies a due boundary, a newly available request is considered on the following boundary after its predecessor is applied. The simple policy avoids duplicate concurrent requests and immediate retry loops.

| Policy | Application and waiting |
| --- | --- |
| Asynchronous | Apply at the first inspected boundary after the request boundary where the result is ready. Simulated time continues meanwhile. Wall-clock computation affects application time; seed-only replay is not guaranteed. |
| Scheduled | Target `request time + latency`, rounded **up** to a tick boundary (with a small floating-point tolerance). Hold early results. At the target, suspend advancement if a required result is late, then apply at that same simulated boundary. |
| Synchronous | Start all requests from the shared snapshot, wait for the required batch at the current boundary, then apply in ID order. Computations may run concurrently. Immediate controllers require no background task. |

For deterministic successful controllers, Scheduled and Synchronous semantic trajectories do not depend on wall-clock completion order. Wall-time diagnostics and waiting events are observational and need not match. Production jitter uses the specified SplitMix64 sequence; intervals are continuous seeded seconds. Production is quantized: at most one apple per due tree per tick, then the next deadline is scheduled from the observed production boundary, including when full. Coarse tick resolutions can change outcomes.

## Computation, validity and failure

`IController<TObservation,TContext>.DecideAsync` returns a `ValueTask<Decision<TContext>>`. Cheap controllers return immediately. Expensive CPU controllers must offload heavy work (for example with `Task.Run`); asynchronous I/O should await normally. The synchronous portion before the first await must remain short. The coordinator starts every request before applying any result. Its asynchronous helpers produce immutable outcome envelopes and never mutate world/agent state.

Requests carry world generation, actor ID, request ID, observation time, policy and target application time. Results are accepted only from the current outstanding slot for the current generation and eligible actor. Reset/disposal cancels and clears old slots; plan/controller replacement cancels superseded work. No completion callback writes into a world. Cancellation is cooperative and is not the correctness guard. An uncooperative controller can continue computing after cancellation/timeout, but its result cannot alter a reset/replaced world.

Synchronous throws, task faults, cancellation, timeout and missing results are consumed as failed decisions at their eligible boundary. They retain a valid current plan, or leave the actor idle; the next retry is at the configured interval. Default wall timeout is 30 seconds. Timeouts/faults themselves are not guaranteed reproducible. Activity implementations are trusted C# code; there is no sandbox or general exception/transaction recovery framework.

The web worker calls `TryStep()` under a short state lock and **never awaits under that lock**. It polls unfinished work so pause/reset/inspection remain available. A blocked single step remains pending until it can advance one tick. User pause cancels step intent but does not discard an outstanding computation. Reset cancels/disposes the world and starts paused. Playback speed is simulated seconds per real second, independent of tick duration. Blocked/overloaded playback drops catch-up debt; callbacks cap work at 256 ticks to keep controls responsive.

## Add an activity or controller

For an activity, add an immutable request and concrete lifecycle class, using only the capabilities required by its context. Validate before start effects; define compensation explicitly. For example, `WaitRequest(seconds)` creates a duration-based activity, while `MoveToRequest(position, range)` creates a condition-based one. Keep reusable execution machinery in Mechanisms and domain effects in concrete activities/entities.

A minimal controller can return a single activity or a multi-step plan:

```csharp
public ValueTask<Decision<AnimalContext>> DecideAsync(
    WorldObservation observation, DecisionRequestInfo request, CancellationToken token)
    => ValueTask.FromResult(Decision<AnimalContext>.Replace(
        new MoveToRequest(new Position(10, 5), Range: 1, TreeId: 5),
        new PickAndEatRequest(5),
        new WaitRequest(3, "Rest")));
```

Install it with `world.SetController(actorId, controller)`. Optionally pass `DecisionSettings` to override that actor's policy/interval/latency/timeout independently of the global defaults. Use `Decision.Keep()` to preserve ongoing execution. The ordinary forager keeps movement/eating plans, revisits rest when hungry, and waits/retries when food is absent. New entities derive from `Entity` and opt into relevant capabilities; add concrete lifecycle/projection as needed without expanding the core's assumptions.

## Current limits

One in-memory world is shared by viewers; no persistence or multiplayer. History retains 2,000 ticks; events retain 200 entries and the viewer shows the newest 30. Fixed ID ordering favors earlier actors under contention. Decisions have global tree knowledge, no memory and no generic stale-plan reasoning. Unpaced headless Asynchronous runs may finish before wall-delayed decisions complete; use Scheduled for reproducible headless experiments. Async replay, fairness, fault isolation, branching planning, human/LLM control, perception, inventory, genetics, economy, collision/pathfinding and Godot integration remain deferred. Cross-platform floating-point bit identity is not promised. Layers are enforced by source responsibility rather than separate assemblies.
