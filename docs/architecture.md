# Architecture and execution

The library has five logical levels, represented by namespaces and folders. A single library keeps this first implementation small; dependency direction is a source-level convention, not a dynamic plugin boundary.

| Level | Namespace | Responsibility and dependencies |
| --- | --- | --- |
| Simulation Core | `ProjectSim.Core` | Tick clock, specified seeded RNG, simulation interface and generic pause/step/reset session; no entity or domain references |
| Simulation Mechanisms | `ProjectSim.Mechanisms` | Arbitrary `Entity`, action identity, controller contract and action result; no concrete domain references |
| Domain Mechanisms | `ProjectSim.Domain` | Continuous positions, bounded coordinates, optional spatial and nutrition capabilities; no Apple World references |
| Concrete Implementations | `ProjectSim.AppleWorld` | Trees, animals, foraging controller, actions, authoritative rules and observable world |
| Experiments | `ProjectSim.Experiments` | Six presets and checked-in experiment configurations |

The typed settings schema lives with the concrete rules; experiments supply configurations to the world constructor. Concrete rules do not depend on the experiment namespace. The web and CLI hosts compose these pieces. No core entity is required to be alive, spatial, intelligent, mobile or actionable. Only `Animal` implements nutrition; a tree is spatial but cannot eat or move. `IController<TObservation,TAction>` separates decision logic from execution. Public entity state is read-only; controllers receive detached read-only snapshots, and all mutation is performed by the simulation.

## Tick semantics

Tick zero is initialized state. Every call to `Step()` advances exactly one fixed interval:

1. Increment the integer clock; simulated seconds are `tick * tickSeconds`.
2. In ascending tree ID order, produce at most one apple when due and below capacity. Schedule the next due tick even when full. Initial due times and every subsequent interval use `interval + uniformInteger(-variation,+variation)`.
3. In ascending animal ID order, subtract basal energy for this tick. Animals reaching zero die immediately, before decisions or food consumption.
4. Capture one observation and collect one decision from each living animal in ascending ID order.
5. Resolve those decisions in the same order against current authoritative state. Reject actions that name another actor. Validate compatible living actor, target, range, apple availability and destination bounds. The first valid claimant gets the last apple; later claimants fail and reconsider next tick.
6. Record history. Death is irreversible; dead animals retain a position, stop acting and incur no further energy loss.

Movement is limited to `speed * tickSeconds`, stops at the requested destination and charges actual distance. Position and energy are committed in the same action; a movement that exhausts energy ends in death at its destination. Moves outside the inclusive bounds, nonfinite coordinates and unsupported actions fail without mutation. Picking succeeds at distance **less than or equal to** the configured range, never greater than one meter. There is no collision or obstacle handling.

The specified SplitMix64 sequence avoids reliance on `System.Random` implementation changes. Entity IDs are assigned trees first, then animals. Placement and production share one seeded stream, consumed in defined order. Configuration changes may change the whole sequence. Identical configurations, seeds, initial placements and controller decisions replay identically on the tested runtime. Cross-architecture floating-point bit identity is not promised.

## Hosts and extension

`AppleWorldSimulation.Step()` has no sleeps, wall-clock access, web dependencies or background work. `SimulationSession<T>` owns pause/start, single-step (which pauses), speed and reset. The web host serializes every read, action and reset under one lock, and uses a background timer solely for pacing. Speed is ticks per real second. A delayed host caps catch-up at 250 ms per timer callback; it slows down relative to wall time rather than changing tick semantics. Reset recreates seed, entities, clock, history and controllers, starts paused and retains playback speed.

To add a controller, implement `IController<WorldObservation,AnimalAction>` and install it with `SetController(animalId, controller)`. Return an existing action; do not mutate state. A controller naming another actor is rejected. For example, a stationary controller can return `new RestAction(actorId)` for every observation. Call `Step()` to execute decisions; `TryExecute()` is a low-level authoritative action entry point for experiments and tests, without a per-tick action budget of its own.

To add an entity, derive from the domain-free `Entity`, give it read-only public state, and implement only relevant capabilities. Add its lifecycle and snapshot projection to the concrete simulation, add action types and authoritative validation if needed, and extend the viewer projection. A different experiment can implement `ISimulation` independently and reuse the clock, RNG, session and controller contracts. Extract shared domain behavior only after another concrete requirement justifies it.

## Limits and deferred decisions

One in-memory world is shared by all viewers. The local development interface has no authentication and binds to loopback by default; there is no persistence, multiplayer or remote control policy. History retains the last 2,000 samples and the event log the last 200 events; the viewer displays the newest 30. CLI exports have the same limits. Production events may displace older death or picking events. Dead animals remain visible and in satiety history at zero.

Ascending ID resolution is deterministic but favors earlier animals under contention. Decisions have global tree knowledge and no memory. Layout uses straight-line travel. There is no spatial index; nearest-tree searches scan all trees. Counts are bounded by configuration validation to keep this first viewer usable. Controllers are trusted C# code; fault isolation and parallel decisions are deferred. Layers share one assembly and are reviewed by convention. There is no generic lifecycle scheduler, DSL, rule engine, plugin loader, inventory, reproduction, genetics, combat, economy, advanced perception, LLM control or human actor control.
