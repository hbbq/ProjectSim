# Verification

## Ecological recovery (format 15)

The solution build and all 118 executable tests passed on 2026-12-22. The recovery tests cover cost-preserving flight, split-tick exhaustion, walking pursuit, rest recovery, burrow knowledge and capacity, escape and occupancy round trips, death and removal, unsafe spawn deferral, deadlines, large partial harvests, reserved sowings, cooperative well deliveries, drinking and restoration. Review tests separate spawn cohorts from earlier arrivals and check counter deltas and exact interval endpoints.

Run `npm run test:browser` against BQ Lab. The suite passed the real asynchronous Ecological Recovery preset and fixture checks for both renderers. For a deployed read-only check, set `PROJECTSIM_URL=http://127.0.0.1:5272` and leave `PROJECTSIM_DISPOSABLE` unset. A disposable migration rehearsal at tick 55,540,287 preserved existing checkpoint fields, the journal prefix and all 333 Chronicle files. The actual deployment repeated the comparison at tick 55,557,149. The installed read-only browser suite passed while paused. Both historical month revision links and the recovery comparison returned HTTP 200. The early 81,302-byte World Review took about 35 seconds to generate against the local archive. A copied running checkpoint validated at tick 55,560,622 with water consumption, a partially built well and active farm expansion. A second copy at tick 55,566,621 restored the completed well, its first drink and ten plots. BQ reported both services managed and ready. Its final snapshot restore returned code 3 because the deployed process replaced the original PID and was left running.

From `D:/SC/BQ/ProjectSim`:

~~~powershell
dotnet build ProjectSim.sln
dotnet run --project tests/ProjectSim.Tests
./scripts/verify.ps1
~~~

The dependency-free executable test harness covers timed activities and plans, compatible food selection, periodic foraging decisions, reservation and abort, starvation and natural death, pending-decision cleanup, newborn timing and identity, reproduction cost, the population limit, seeded contention, all three decision timing policies, seeded variation and sampled history.

The behavior tests exercise hunger interrupting a rest, weighted seeded draws, clipped-world wander geometry, social neighbor filtering and mean position, rest-to-move transitions as neighbors move away, equivalent movement retention, and a timed social intention across a JSON checkpoint round trip.

Movement checks verify actual travel and energy across modes, charge only the distance traveled on a short final step, retain sampled base traits, and verify mode and progress round trips for active and queued requests.

The depletion scenario starts two foragers toward one apple. One takes it while the other is still moving. At the next decision the second forager starts searching, then resumes foraging if it detects food when the source replenishes. The harness also checks movement, wait and rest progress across retained decisions, retargeting to a newly available closer source, and a Scheduled replacement arriving during a meal.

`verify.ps1` builds, runs the harness and executes Abundant ecosystem, Limited ecosystem, Apple competition and Mixed food sources for 3,000 ticks each. It writes results to `artifacts/*-result.json`. Use `-Ticks` to change the run length.

Use the BQ-managed Lab instance for experimental viewer checks.

~~~powershell
# From D:/SC/BQ
./bq.ps1 restart projectsim
./bq.ps1 status projectsim -Json
# From ProjectSim
npm ci --ignore-scripts
npm run test:browser
./scripts/api-smoke.ps1
~~~

The Playwright check uses installed Microsoft Edge. It exercises both experiments, the map and historical graphs, source and animal inspection, births during accelerated playback, editable world/species/resource parameters, behavior inspection, movement mode inspection and species controls, and pausing and resetting during a Scheduled decision wait. It writes `artifacts/viewer-population.png`. Both smoke scripts leave Mixed food sources paused at tick zero and 1×. Use `PROJECTSIM_URL` for the browser check or `-BaseUrl` for the API check to override the loopback address.

The predator cases exercise detached perception, search retention, moving pursuit and an attack against moving prey, detection loss, immediate seeded attack outcomes and uninterruptible recovery, fleeing during meals, reservation and expiration rules, save/restore, and the asynchronous predator spawner. The behavior tests use a stationary predator beside food, an escape at the world boundary, seeded angular variation, visible-threat retargeting, and escape continuation after restoring with the predator outside perception. Directional search checks heading and destination persistence, inward turns at boundaries, and interruption by detected resources. Excursion cases cover successive bounded Wander legs, restore, and interruption by hunger or opportunistic scavenging. Scavenging checks the 150 and 210 threshold boundaries, suitable plan retention and ongoing meals.

The browser check covers predator and carcass sprites, visible meat, thought bubbles and detailed perception. It also opens Aquarium Mode, exercises native fullscreen and the thought-bubble toggle, checks 1366 × 768 and 1920 × 1080 layout without scrolling, tests server interruption and recovery, and checks interpolation through movement, pause and reset. It captures the actual aquarium view under `artifacts/aquarium-*.png`.

The hydration checks cover basal and movement costs, meal completion and cancellation, drinking range, eight-second completion and reserve clamping, local perception, search retention, need priority, fleeing, and checkpoint restore during a drink. Death checks cover carcass creation and metadata, living-only views, and cumulative cause totals.

The human tests cover timed gathering without nutrition, source and slot contention, production during a reservation, carried meals, atomic transfer validation, and completion and compensation across checkpoints. A death during a carried meal refunds the reserved unit into the dropped container. Other humans can withdraw those resources, and empty drops disappear. Controller checks exercise need and danger priority, separate prey and threat relationships, local storage knowledge, and an asynchronous surplus delivery followed by leisure.

Browser checks exercise the 96 × 72 m map at desktop and mobile widths, human and container sprites, storage count labels, gathering and hauling thoughts, and the inventory, reserve and designated-storage inspector fields.

Settlement checks cover spawn and offspring assignment, detached home knowledge, normalized time and phase boundaries, saved home and storage references, resumed ReturnHome destinations, need and danger interruptions, and nighttime weights and optional resource work. Browser fixtures exercise day, twilight and night in both renderers, including settlement labels and readable resource indicators and thought bubbles.

The Lab API exposes `GET /api/state`, `GET /api/presets`, `POST /api/control` (start, pause, step and speed) and `POST /api/reset` (typed ecosystem config). An invalid config returns HTTP 400 and preserves the active world.

See the [experiment results](experiment-results.md) for the observed outcomes and verification record.

## Forever World

The C# harness also checks cadence and global minima for spatial spawners, revalidation after stale decisions, spawn identity and bounds, persistence of both RNGs, restored movement and remaining plans, active meal reservations, reproduction cooldowns, and ticks advancing when a controller blocks, faults or times out.

Use a separately initialized disposable world with independent data, a separate port, and BQ `-ConfigPath` and `-StateDirectory` for destructive tests. Check that the BQ process directly executes the published DLL, and verify autosave rotation, manual save, shutdown, restart, and refusal to start with invalid or missing saves. Check that a Lab rebuild and restart leaves the world process running. Save and restart checks should compare the durable world ID, simulated tick, counters, playback state and history timeline. Restore an older checkpoint with its later journal intact and confirm a new timeline, inherited prefix and HTTP 409 for a cursor into abandoned history. Use the disposable world to verify structured extinction and reintroduction events and rehearse upgrade preparation on a copy. For the format-2-to-3 migration, compare the pre-upgrade and migrated checkpoint at the same tick, including any running movement and reserved meals. Check the original history prefix, the behavior introduction event, and all five new metric series after the next sample. For format 3 to 4, compare bounds, old entity identities and positions, new source IDs and placement, per-food stock conservation, nominal production, and movement modes and progress. Check the expansion, production and content events at the paused boundary.

For the aquarium upgrade, compare the paused checkpoint before and after preparation. The expected differences are application version, save timestamp, the three new event sequences, the plant interval and variation settings, and the historical metrics interval and next deadline. Compare the original JSON Lines journal prefix byte for byte. Verify the three events are present at cutover and the first new periodic metric is due 600 simulated seconds after that boundary.

For the predator upgrade, compare the format 4 and format 5 checkpoint and journal at the same paused tick. Confirm existing entities, activities, food, schedules, counters and history agree, then confirm the ordinary first spawn and its significant event after resuming.

For the behavior upgrade, compare the format 5 and format 6 saves at the paused boundary, including the world ID, timeline, tick, entities, activity progress, resources, RNG state and next metrics deadline. Verify the journal prefix and the new BehaviorAdjusted event before resuming at the prior speed.

For the water upgrade, compare the format 6 and format 7 saves at the paused boundary. Check world and timeline identities, entity IDs, time, physiology, plans, food and reservations, RNG state, cumulative deaths, the next metrics deadline and the journal prefix. Confirm full hydration for living animals, four new water IDs, unchanged existing carcasses, and the hydration and water introduction events. After resuming, check that time advances with Asynchronous decisions and that the next periodic sample includes hydration metrics.

For the targeted refinements, compare the format 7 and format 8 saves at the paused boundary. Check current hydration, existing activity progress, search destinations and derived headings, counters, both RNGs, the next sampling deadline and the journal prefix. The rehearsal includes a partly completed drink and a legacy attack that becomes recovery without a hit. Check the three adjustment events before resuming.

For the human upgrade, compare format 8 and format 9 saves at the paused boundary. Check existing entity, source, plan and reservation state, both RNGs, statistics, the metrics deadline and the journal prefix. Confirm zero humans at cutover and an ordinary first spawn after resuming. Check asynchronous progress and the human and resource series in the next periodic sample.

For the settlement upgrade, compare format 9 and format 10 at the same paused boundary. Check old activities, inventories and reservations, stable storage identity and contents, human and spawner home assignments, both RNGs, elapsed time, the metrics deadline and the journal prefix. Confirm the new events in history and the first settlement metric points after resuming.

For format 11, compare the pre-upgrade and prepared checkpoint at the same tick. The active population, existing plans, resources, statistics, RNGs, world identity, timeline, playback speed and metric deadline should agree. Only newly introduced measurements start at zero at that boundary, with partial-life coverage on existing individuals. Verify the journal prefix byte for byte and hash the existing Chronicle archive. In Lab, inspect a biography, expire a disposable animal and look it up by ID. The harness covers elapsed-second accounting, threshold crossings, attack outcomes, rolling bounds, save and restore, and a registry lookup across a timeline fork.

Run the shared browser check with `PROJECTSIM_URL` set to the Forever World viewer. It observes world metadata, map spawners, save status, hidden Lab controls and event and metric cursor retrieval. For the expanded world it also selects a new plant on the map at desktop and mobile widths. Set `PROJECTSIM_DISPOSABLE=1` on the disposable world to exercise pause, resume, speed and manual save. See the [Forever World operations guide](forever-world.md).

For format 12, run the focused builder cases in the test harness and select **The First Builders** in Lab. Inspect wood, stone, material storage and a named human. The mechanism cases cover resource and inventory reservations, dropped axes and refunded crafting inputs, cooperative delivery and interrupted work, exactly-once completion, shelter capacity and the resting-only metabolic multiplier. The asynchronous scenario lets ordinary controllers craft and complete a shelter in a small disposable setup.

Before a format 12 cutover, rehearse preparation on a disposable format 11 copy. Verify the journal prefix, Chronicle report files and scheduler against the matched backup. At the paused live boundary, compare the pre-upgrade and prepared checkpoint and check the new material entities, living names, empty tool and building counts, and unchanged speed and metric deadline. Check both viewers and Chronicle before resuming. Observe a successful save and an advancing tick after resuming.

For format 13, run the focused agriculture cases and select **The First Farmers** in Lab. Tests cover placement, seed storage and refunds, competing sowing and harvest requests, growth under a paused or accelerated session, exactly-once yield, partial harvest, consumption and plot reuse. The short asynchronous fixture demonstrates food and seed harvest from ordinary decisions. The browser check covers staged crops, wild seed inspection and Aquarium rendering.

In paused upgrade validation, compare the pre-upgrade and prepared checkpoints after accounting for the six new source identities, crop configuration and storage acceptance. Check that the journal prefix and Chronicle archive match, both stores retain capacity and contents, and no plots or agricultural inventory appear at the transition. Verify that every actor still uses asynchronous decisions and the world advances after resuming at its previous speed.

## Chronicle checks

The test harness covers simulated-period boundary selection, stable report identity, and monthly dependencies at weekly boundaries, including fractional day lengths. Dependency cases cover automatic and manual ordering, terminal child failure and recovery, backfill after restart, propagated historical gaps, and controlled regeneration that retains the original revision and pins its sources. Factual aggregation cases cover sampled quantities, missing fields, counter resets and timeline forks. The fake historian API tests delayed work, retries, save and restart, duplicate prevention and missing credentials. A fake HTTP transport checks the Responses request and sanitized errors. These checks use disposable history directories and incur no API usage.

The Forever browser check opens Chronicle from the detailed viewer and verifies world and timeline identity, the simulated schedule, level selection, blocked period controls, revision retrieval for available reports, and a read-only backfill preview. The standard paused Forever validation leaves the simulation unchanged. Use the existing disposable deployment option for checks that change playback.

On 2026-12-22, a replay on a copied Forever World journal showed that the facts alone for weeks 4, 8 and 9 took 502,048 to 516,521 characters, above the old 500,000-character limit. Both monthly intervals also exceeded it. Five daily reports had exhausted three attempts at 3,200 output tokens. After the historian settings change, eight manual retries and five automatically unblocked reports completed in 13 requests. All 80 source revisions resolved and covered their parent intervals without gaps.

Observability checks also verify independent species balance and gross turnover, time-weighted phase counters, sampled phase summaries, bounded lifecycle evidence and optional preceding same-level context. The fake API exercises context selection without requesting a report from OpenAI.

## Review and Chronicle

The test runner checks simulated bounds, pending and concurrently published journal records, partial-life highlights, secret filtering, revision selection, gaps and lower-level fallback. With a populated Forever archive, run `node scripts/review-smoke.mjs` (defaults to port 5272) for read-only preview, previous-review marker and Markdown download checks. For a live nonblocking check compare ticking state before and during a full archive or review request. Use a disposable copied world with Historian disabled for failure cases.

## Survival upgrade (format 14)

Run the threat, farming, builder, spawner, spatial memory, observability and export cases in the normal test runner. These exercise risk-sensitive destination selection, uninterrupted and cancelled drinks, conservation during transfers, admission of new stock when old holdings exceed limits, remembered trips that hit or miss after restore, and a one-off sample across restart while asynchronous playback continues. Use the First Farmers Lab preset with a human cooldown to see restricted attempts in the spawner inspector. Use the [controlled deployment checks](forever-world.md#survival-and-resource-intelligence) on a copy. Compare previous checkpoint fields including all plans and RNGs, complete journal prefix, Chronicle file hashes and new events at the exact tick.

Threat awareness is time with at least one perceived predator. Avoidance is the overlapping subset inside the avoidance radius and outside immediate range. It measures exposure even if critical need suppresses a travel penalty. Flee intention includes minimum commitment and decision latency. Critical seconds count the union of low satiety and hydration during awareness or flight, in separate series. Food and water interruptions include running approach and search plans replaced by immediate escape. New counters on existing lives cover the post-upgrade period only. Death distances use current detectable resources, including carried food at zero distance, and separately label stale remembered availability. Missing distances remain unknown. Memory hits mean a usable target was found again, even if a later acquisition fails.
