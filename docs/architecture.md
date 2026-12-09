# Architecture and execution

| Namespace | Responsibility |
| --- | --- |
| Core | Fixed-tick clock, seeded random sequence and playback sessions |
| Mechanisms | Entity identity, activity lifecycle, sequential plans and decision coordination |
| Domain | Continuous positions, inclusive world bounds and optional spatial and nutrition capabilities |
| Ecosystem | Typed configuration, shared animals, food sources, spawners, animal behavior, reproduction, statistics and typed checkpoints |
| Experiments | Presets for Apple World, Population Dynamics and Forever World |

Core and Mechanisms are independent of experiment content. Controllers receive detached read-only observations. Activity contexts provide the authoritative world and actor to trusted simulation code. The web host serializes simulation steps, controls and snapshot creation under one lock. Background decisions return results to the coordinator for boundary application.

## Shared content

Apple World uses the same animal behavior, food source and activity implementations as Population Dynamics. Its presets use apple-only plants, three foragers, disabled reproduction and fixed ID execution order. Population Dynamics presets use different species parameters and seeded contention order. Food source kind identifies a tree or bush. The separate food type determines whether an animal can eat there.

Each animal receives a detached observation of itself and compatible plant food, living conspecifics, predators, prey, carcasses and water sources within its respective species ranges. A zero range disables that category. Other animals' plans and social observations stay private. Spawners and viewers can use global snapshots.

A hungry herbivore selects the nearest detected compatible food with available stock. A predator below its opportunistic scavenging threshold prefers a detected compatible carcass and retains a suitable current scavenging plan. Below the active food-seeking threshold, it can also hunt detected prey or search when it has no target. Ties use entity ID. Search retains a randomized in-bounds destination until reaching it or discovering a target. Meals in progress are preserved through ordinary food and spontaneous decisions.

Fleeing can interrupt a running meal through reservation compensation. The controller compares bounded destinations against detected threats. It retains the escape destination and last observed threat position after detection loss. The minimum fleeing deadline starts when the decision is applied. After reaching the destination or exhausting usable clearance, the animal can resume ordinary decisions once the minimum has elapsed. New detections can redirect the escape. The checkpoint stores the destination, last observed position and minimum deadline.

The increased wandering threshold raises Species C’s spontaneous Wander weight. An excursion draws its leg count once, selects each bounded destination when the previous leg completes, and stores the number of remaining legs. Higher-priority behaviors can interrupt it on the ordinary decision cadence. Search uses its existing distance range.

A satiated animal selects from applicable Rest, Wander and Socialize intentions using species-relative weights. Rest uses a timed wait. Wander samples a destination in the intersection of its configured distance range and world bounds, and keeps moving there until it arrives or a more urgent behavior interrupts it. Socialize uses the mean of up to the configured number of nearest living same-species neighbors within both perception and social distance, with identity breaking distance ties. It rests within the desired proximity and moves toward a point within that radius when farther away. The active social destination is retained while it stays within that radius of the current center. Social decisions use the normal interval, with the same duration counting through movement and rest. An empty neighbor set makes Socialize inapplicable.

The decision uses a local seeded generator derived from the world seed, actor ID and persisted request ID. The worker installs the intention and its optional simulated-time deadline when applying the decision. Checkpoints retain the intention, deadline, destination and last selected neighbor IDs and center independently of the executing plan. Animals pay basal energy per simulated second and movement energy per meter actually traveled. Every MoveTo request explicitly selects its movement mode. The shared activity applies the species' speed and energy multipliers for that mode to the animal's base speed and movement cost. The plan records the mode for both active and queued requests. The inspector reads effective speed from the running activity and the animal's sampled base speed.

A plan contains immutable requests. The executor creates each activity when its step is reached. A running activity progresses across ticks. An equivalent replacement or a Keep decision preserves progress. Plan completion, failure or abort can trigger reconsideration ahead of the periodic decision interval.

Consumption validates current actor eligibility, food compatibility, distance and availability. It reserves one unit at start, grants energy and hydration up to their respective capacities at completion, and returns a reserved unit on abort if the source has space. Reservations serialize on the simulation thread. A competing plan can fail at start after another animal takes the last unit. Plant production adds one unit per elapsed seeded interval until capacity, with deadlines advancing even while full. Carcasses hold finite meat. Expiry closes them to new reservations and hides them from observations. A meal already reserved can finish, and an abort after expiry discards the reservation. Depleted or expired carcasses are removed once all reservations are resolved.

Pursuit uses MoveTo with Run mode and a prey ID. Each movement update checks detection before reading the prey's current position. Attack checks living prey eligibility, detection and range at start and completion. The serialized execution RNG resolves the attack. Successful attacks kill prey at its current position. Plant meals and meat meals use the same timed activity.

Hydration falls with simulated time and actual distance traveled, with mode-specific water cost multipliers. At zero hydration the animal dies. The controller prioritizes fleeing over running meals and drinks. Once those priorities are resolved, it compares active hunger and thirst by the fractions of reserve remaining relative to their thresholds. The thirst response uses Forage movement toward a detected water source or retains a bounded random search destination. Drink checks the actor and source range at start and completion. A completed drink replenishes hydration. It can be interrupted without consuming any stock since water sources are unlimited.

## Population Dynamics tick ordering

Tick zero contains the configured initial animals and food. Each successful tick runs these steps:

1. At the current simulated time, issue due requests from detached actor-specific observations of the same serialized boundary. Request and result application order is ascending actor ID. If any due Scheduled or Synchronous work is pending, the boundary waits without advancing the clock, changing domain state or drawing from the execution random sequence.
2. Apply eligible ready results. Shuffle the pre-existing actor list with a separate seeded random sequence. Start ready activities in that order. Starts validate against current world state, so this shuffle also sets reservation priority for the tick. Apple World uses ID order here. A spawner starts an ordinary spawn activity and checks its species population and the global cap again before creating an animal. A spawned animal first ages, acts and requests decisions at the next tick.
3. Advance the clock by one tick and produce due food. For each pre-existing animal in execution order, advance age and charge basal energy and water before progressing its activity. Spawners are spatial non-living actors and use only the activity mechanism. Starvation and dehydration are resolved before old age, with starvation taking precedence if both reserves run out at the same boundary. Movement can also exhaust either reserve. A completed attack can remove a prey actor during the same ordered execution pass.
4. Abort plans, compensate outstanding food reservations and cancel pending decisions on death. Record the death cause and totals, remove the animal and its execution state, and create one carcass at the death position. Its initial meat is the species' normal quantity scaled by the cause modifier. Carcass metadata records the original animal ID, species and cause. Collect survivors eligible for reproduction after their activity progresses, and skip candidates killed before birth processing.
5. Commit births from that list in execution order. Eligibility requires maturity, elapsed cooldown, satiety strictly above the threshold and enough energy to pay the cost. The first birth can occur at maturity. A blocked birth at the living population limit charges nothing and leaves the parent eligible for a later tick.
6. On success, charge the parent and reset its cooldown. Create a newborn of the same species at a seeded offset of up to one meter from the parent, clamped within bounds. The newborn receives a unique ID, zero age, configured offspring satiety and hydration, freshly sampled traits and a fresh controller and plan. The cost must cover offspring satiety. A parent spending its entire reserve dies of starvation after the birth is recorded. The newborn first ages, acts and requests decisions at the next tick.
7. Remove spent carcasses, then record a statistics sample if due. The sample includes births and deaths from the completed tick.

The population limit is a configurable ceiling on living animals. Reaching it is recorded for the remainder of the run and logged as an artificial constraint. Eligible reproduction or spawn attempts blocked while full are counted separately. Natural births and spawns have separate cumulative totals and animal origins.

## Decision timing

| Policy | Application boundary |
| --- | --- |
| Asynchronous | First inspected boundary after the request where the result is ready. Simulated time continues during computation. |
| Scheduled | Request time plus latency, rounded up to a tick boundary. Early results wait for that boundary. Late results hold the simulation at the boundary. |
| Synchronous | Request boundary. The coordinator waits for the required batch before applying results. |

Periodic decision intervals, Scheduled latency and activity durations use simulated time. Computation delay and timeout use wall time. Expensive controllers can defer computation through the existing asynchronous interface. Decision identity includes generation, actor and request ID. Death, removal, reset and explicit supersession invalidate outstanding requests, including results from controllers that continue after cancellation. A failed computation retains any valid plan and retries at the configured interval.

In Forever World the configuration and actor registration enforce Asynchronous decisions, including after restore. The coordinator dispatches computation outside the simulation lock, and the worker continues existing plans while decisions are pending. The web worker polls without awaiting while holding the state lock. A blocked single step remains pending until it advances exactly once. Reset pauses at tick zero and disposes the previous world. Playback can fall behind its target speed when ticks or decisions require more work.

## Observation views

The detailed viewer uses `GET /api/state` for inspection, runtime diagnostics and charts. Aquarium Mode at `/aquarium/` polls `GET /api/aquarium` for a compact detached snapshot under the same simulation lock. It includes living animals, source stock, water sources, spawners, playback and bounds. Both views draw the same local SVGs and individual numeric food counts with the shared canvas renderer. Sprite and thought-bubble mappings live in the browser.

The renderer interpolates between received positions for short intervals while the same world is running. It keeps the last meaningful movement heading while stationary, stops interpolating when paused or disconnected, and snaps to a fresh position after a reset, reconnect or world change. It draws frames during movement and redraws stationary scenes on updates or presentation changes. The aquarium suspends polling while its tab is hidden and retries with backoff during outages.

## History and limits

Statistics begin at tick zero. Each subsequent sample uses the first tick boundary at or after the previous sample plus the configured interval. The history retains up to the configured capacity of samples. Births, deaths and death causes are cumulative for the run. Species behavior counts measure current intentions and active eating counts measure consumption. Eating can overlap with Forage or Scavenge. Per-species statistics count hunting and fleeing intentions, while attack results and predation deaths accumulate separately. Mean satiety and hydration use living animals of that species and record zero when the population is empty. Statistics include thirst, water seeking, drinking and cumulative completed drinks. Runtime inspection can retain up to 1,000 historical death records outside the active entity collection. The event log retains the last 200 entries.

Each viewer serves one shared run. Lab runs in memory. Forever World captures a detached typed checkpoint under the state lock and performs serialized file I/O outside it. The web host tracks significant population transitions and schedules dimensional metrics in simulated time. It flushes the separate history journal through the captured cursor before replacing the checkpoint. Runtime diagnostics remain bounded and in memory. See the [operations guide](forever-world.md) for journal queries, timeline recovery and retention. Animals use distance-only detection and continuous motion within rectangular bounds. Large ticks change activity and lifespan timing. Asynchronous decision application can vary with wall-clock completion order. Deterministic modes reproduce semantic trajectories for a given seed, configuration and successful deterministic controllers.
