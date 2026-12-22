# Experiment 002 · Population Dynamics

## Ecological Recovery and Agricultural Expansion (2026-12-22)

Month two covered [2592000, 5184000) s. The local monthly evidence contains 4,320 samples. Mean living counts were A 1.06, B 0.85, C 19.90 and humans 9.07. A and B had 1,414 and 1,366 artificial arrivals and zero births. Mean ages at predation death were approximately 32.3 and 26.3 minutes. C had 114 births and 115 deaths (90 starvation, 22 old age, three dehydration). Fruit is outside C's meat diet. Humans grew from four to 17 with 25 births, one spawn and 13 dehydration deaths. Of 26,837 food units consumed, 633 were roots. The 636 produced and 636 harvested measure throughput even when little stock remained on plots. Neither monthly narrative was regenerated.

At the .21 boundary there were 20 residents, four growing plots, eight shelters and seven natural sources. The target was ten plots. Within the first 260 simulated seconds, inhabitants had established four additional plots and delivered eight wood and 13 stone to a well project. At tick 55,564,386 all ten plots were growing and the completed well (#11109) had supplied its first drink. No well or additional plot was inserted during migration. This is a short operational observation. Use the [14-day comparison](http://127.0.0.1:5272/api/export/review?range=recovery) for births versus spawns, age at death by cause, survival of each spawn cohort, sprint and exhaustion exposure, refuge activity, crop cycles, diet and water use. Newly instrumented series have no earlier measurements.

A Release microbenchmark with 40 idle subjects, excluding controller and viewer work, took a median 98.0 ms (.20) and 98.6 ms (.21 candidate) for 5,000 ticks after warm-up. Timing ranges overlapped. Allocations rose from 28,944 to 37,275 B/tick. Separate 20 s live samples at 5x advanced 100.5 and 100.6 simulated seconds, using 0.188 and 0.359 CPU seconds respectively. Process working sets were 151 and 229 MiB. The processes differed in uptime, world activity and recent browser/export work, so the live differences cannot be attributed solely to the new mechanisms.

## Survival and Resource Intelligence (2026-12-13)

The preserved Day 13 to 20 export showed 159 apples, 118 berries, 97 seeds in a full 100-unit material store, two growing plots and 13 predators at the snapshot. Its sampled counters show 62 wild seeds gathered, 119 seed deposits and 22 withdrawals. Withdrawal was already possible. The earlier controller could treat unseen stock as empty, bypass the reserve check for prepared plots and gather wild seeds before visiting storage. Material and tool retrieval lacked an explicit dropped-tool alternative to crafting. Food already used container withdrawals. Death creates drops and only empty containers are removed, so accumulation alone does not establish a transfer failure.

The exact journal interval had 67 human dehydration deaths (50 ending in Flee), 12 human starvation deaths (all in Flee), and 80 Species A starvation deaths (62 in Flee). Eira #2199 lost two water approaches to fleeing. Saga #2107 lost two gathering approaches before starvation. Species A #1978 had two forage interruptions and started eating 2.5 seconds before starving. The controller and live validator gave every perceived predator escape priority. This explains interruptions, while stock totals cannot establish local access or prove a cause for each death. The former diagnostic window recorded threat IDs without distances. Species C did not hunt living humans. There was no Species C artificial spawn during this interval.

The release preserved 21 lives including Liv #2371, Maja #2376 and Freja #2383, 13 predators, 58 dropped containers, both shelters, both growing plots and shared stock. All prior simulation fields matched on the prepared checkpoint. The journal prefix matched byte for byte and the 100 Chronicle files including scheduling and usage state matched hashes. The paused viewer agreed on activities, positions, queued plans and stock. A post-resume checkpoint restored successfully on an independent copy. The clean build, 109 automated cases and both browser runs passed. Lab's asynchronous First Farmers exercise demonstrated restricted attempts between successful spawns. No ecological outcome was used to gate deployment.

See the [exact next observation interval](forever-world.md#seven-day-follow-up).

## The First Farmers · 2026-12-10

- The final solution build completed with zero warnings and all 100 automated tests passed. The accelerated asynchronous scenario harvested 12 roots and two seeds by 126 simulated seconds in the final Debug run. The focused mechanism tests cover a complete harvest and reuse of the same plot.
- Forever World upgraded to `1.0.0-forever.18` at tick 4,823,985 and resumed at 5×. World `e423f55c-b478-4664-897b-e5a8ba14c8c6` and timeline `dd91f207-9411-4e05-9ee8-367cac36c644` kept the same identities. Ten living individuals, nine running activities, two shelters and both stores carried forward. The three humans remained Olle (772), Astrid (775) and Ida (783). Six new seed plants received IDs 865–870. No plots, harvested roots or carried seeds were created by migration.
- In an accelerated Lab browser/API scenario, Hugo (46) sowed plot 48 at 22.5 simulated seconds and sowed the same plot again at 125.5 seconds using seeds from the first harvest. The wild source had just two seeds and no replenishment. A two-person variant split those two seeds between inventories and stalled, illustrating that the controller does not pool individual holdings on demand.
- After deployment, Olle (772) established Forever World's first plot, 872, at tick 4,825,814. Ida (783) sowed it at tick 4,827,576. Both milestones were journaled. The crop was still growing at final inspection. Lab was left running the standard First Farmers preset at 20×.
- The checkpoint comparison preserved the prior journal byte for byte and verified the four appended upgrade records at the preserved boundary. All 27 existing Chronicle reports matched hashes, and the scheduler and usage accounting carried forward. Browser checks passed in Lab and on the paused Forever World. The matched backup, comparison and browser transcript are in `artifacts/forever/upgrade-farmers-20261210T152648067Z/`.
- At 5× with ten living individuals, the pre- and post-upgrade samples both measured 50.1 ticks per wall second. The average Aquarium response increased from 19.5 to 21.9 kB, using 60 samples per endpoint. The measurement covered the deployed startup content. The prepared checkpoint grew by 3.6 kB and the boundary metric record was 7.5 kB larger than the preceding sample. An isolated 2,000-tick Debug measurement with two idle humans took 31.5 ms without a plot and 35.1 ms with one growing plot. Short-run latency varied across samples.

## The First Builders · 2026-12-10

- The solution built with zero warnings and errors. All 94 tests passed. A disposable asynchronous scenario with two humans completed a shelter at 584.5 simulated seconds using two axes, conserved supplies and recorded shelter rest. Its source gathering and physiology settings were chosen for the focused scenario. Browser smoke passed against the actual Lab preset, and its presentation fixture covered active construction and occupied shelters.
- Forever World upgraded to `1.0.0-forever.17` at tick 4,449,548 (444,954.8 simulated seconds) and resumed at 5×. The migration preserved world `e423f55c-b478-4664-897b-e5a8ba14c8c6` and timeline `dd91f207-9411-4e05-9ee8-367cac36c644`. It added material storage 810 and sources 811–840 and named Olle (772), Astrid (775) and Ida (783). The checkpoint comparison passed for existing simulation state. All 25 existing Chronicle reports matched hashes, and scheduler and API usage accounting carried forward. The matched backup, migration comparison and paused browser results are in `artifacts/forever/upgrade-builders-20261210T132126126Z/`.
- The migrated checkpoint grew from 370,847 to 388,833 bytes (+17,986, 4.9%). In a short local sample of 60 Aquarium reads per version with ten living animals, mean response size grew from 11.3 to 19.0 kB and median response latency was 1.91 and 1.95 ms. Forever sustained approximately 50 ticks per wall second before and after the upgrade at 5×. The detailed viewer's rolling chart buffer starts fresh at restart, so its payload sizes at this boundary reflect different history coverage.
- Forever resumed during the night. The initial deployed checkpoint had zero tools, projects and shelters. Daylight and ordinary needs determine when inhabitants start production. Lab was left running the First Builders preset at 20×.

## Individual observability · 2026-12-10

- The solution built cleanly and 89 focused C# checks passed. Lab browser checks exercised living biographies, a disposable death and registry lookup alongside the existing map and Aquarium checks.
- A disposable format 10 copy migrated at the same tick, with exact checkpoint comparison after excluding the newly added fields. The journal prefix matched byte for byte. After 339.9 simulated seconds, a checkpoint with nine survivors was 372 KB, up from 88 KB immediately after migration. A sampled surviving profile held 53 diagnostic entries. The early death carried four entries in its 2.6 KB journal payload. Both biographies matched exactly after a BQ restart.
- Three pairs of 100,000-tick synchronous command-line runs used the same saved Forever configuration and seed. Median elapsed wall time rose from 2.37 s to 2.68 s, about 13%. Existing trajectories, final state and outcomes matched after normalizing the expected attack diagnostic wording and variable computation timings.
- One migration-boundary metric sample grew from about 10.4 KB to 47.6 KB. At the existing 600-second cadence, this adds about 5.4 MB per simulated day before lifecycle records. Checkpoint diagnostic windows have fixed time and entry bounds per survivor. The journal grows with samples and lifecycle activity.
- Forever World was upgraded to `1.0.0-forever.16` at tick 4,386,255 and resumed at 5×. All ten living identities and the timeline carried across, and all 25 existing Chronicle reports matched their stopped backup hashes. The first regular metric sample was saved at the preserved deadline of tick 4,389,638 with 451 points. The matched rollback pair and validation records are under `artifacts/forever/upgrade-observability-20261210T125950666Z/`. Paused Forever World browser checks passed, and both BQ services reported ready after resuming.

## Strict historian dependencies · 2026-12-10

Release 1.0.0-forever.15 cut over at tick 3,700,415, simulated second 370,041.5. The world ID and timeline continued in format 10. Comparison against the stopped backup found an identical simulation checkpoint, an unchanged journal prefix and one ApplicationUpgraded event at sequence 1,120. The copied Chronicle archive and scheduler files matched the backup byte for byte. The one published period report remained at revision 1. The affected report count was zero. The matched backup is under artifacts/forever/upgrade-historian-dependencies-20261210T091043337Z/before/.

All 84 automated tests and the Lab and paused Forever browser checks passed. Both BQ services reported ready, and Forever World resumed at 5× and saved. Chronicle showed Day 4's daily report blocked by missing period reports and a previously failed evening source. Another required period generated successfully during validation. Its receipt advanced the preserved usage from seven to eight requests and the UTC-day cap remained 40. Weekly and monthly dependency paths were verified against disposable history.

## Historian credential validation · 2026-12-10

Release 1.0.0-forever.13 rejects malformed dedicated credentials locally and raises the historian request cap to 40 per UTC day. The earlier HTTP 400 came from a saved credential containing one control character. The version and timeline carried forward at tick 3,624,151. The simulation checkpoint was byte-identical and the journal gained the ApplicationUpgraded event at sequence 1,101. The matched backup is under artifacts/forever/upgrade-historian-credential-20261210T084425511Z/before/.

All 79 automated checks and the paused Forever browser checks passed. Forever World resumed at 5× and saved, and both BQ services reported ready. Chronicle recognized the owner's replacement credential and displayed the 40-request cap.

## AI World Historian · 2026-12-10

Forever World release 1.0.0-forever.12 cut over at tick 3,590,393 and simulated second 359,039.3. Format 10 carried forward. The simulation checkpoint was byte-identical, including entity identities, plans, configuration and RNG state. Both existing history files were preserved and the only preparation event was ApplicationUpgraded at sequence 1,092. The matched backup is under artifacts/forever/upgrade-historian-20261210T083241139Z/before/.

All 79 automated checks passed, as did Lab and paused Forever browser smoke checks. Chronicle verified all four simulated schedules and previewed four requests from 20 missing completed periods. The dedicated credential was unavailable, so verification incurred zero OpenAI requests and tokens. Forever World resumed at 5× and saved successfully on the same timeline. Both BQ services reported ready.

An offline evidence check covered simulated Day 4, 18:00 through Day 5, 00:00. Across 36 samples the recorded living populations were constant at three Species A, two Species B, two Species C and three humans. Observed counter differences included four Species A deaths and artificial spawns, and two Species B deaths and artificial spawns. No natural births appeared in the observed counter intervals. The first and last counter readings bracketed the first metric sample and stopped short of the report's exclusive end. This describes the observed period without inferring which mechanisms caused the losses.

## Settlements and simulated daylight · 2026-12-09

A short Lab trial used a 120-second day and moved the human spawner outside the settlement. A human was returning by simulated second 8.7 and resting inside the settlement by second 17.1. The sampled run covered Night, Dawn, Day and Dusk, crossed into Day 2, and also showed gathering, depositing and socializing. Lab returned to the standard First Humans preset at 1×.

The build completed with zero warnings and all 72 semantic checks passed. Browser checks passed in Lab and paused Forever World. The migration rehearsal preserved 16 active activities, an active food reservation, one carcass, shared storage stock, identity, elapsed time and the byte-identical journal prefix.

Forever World resumed at 5× on Day 1. The first 600-second metric series reported three inhabitants away from home. Human 632 was observed returning home at tick 646,492 and fleeing at tick 646,544. At the early dusk check at tick 648,261, all three humans were resting away from home. A later dusk check at tick 651,253 showed two at home and human 632 returning. The next periodic sample at tick 651,638 recorded all three at home. The 39 initial post-resume polls included 26 intervals where the world advanced after a pending decision was observed. See the [Forever World operations log](forever-world.md#settlements-and-the-daynight-cycle).

## The first humans · 2026-12-09

The standard asynchronous Lab preset ran for 1,568 simulated seconds. Three humans spawned, gathered 33 units, ate four, deposited 23 and withdrew three. Shared storage finished with 14 apples and six berries. Observation included gathering, hauling, rest, wandering and socializing. A second 180-second run started humans hungry and thirsty. Three humans spawned and completed nine carried meals and three drinks. The controlled runs exercised the mechanisms over short windows.

The solution built with zero warnings and all 67 semantic checks passed. Browser checks passed against Lab and the paused upgraded Forever World. Actual live browser inspection showed the three humans, their inventories, the shared crate and its resource count on the larger map. The format 8 rehearsal preserved an existing carcass and 16 active activities. Focused tests covered active reservations, transfers and death compensation through save and restore.

Forever World kept its world and timeline at tick 585,646 and resumed at 5×. The first human appeared two ticks after resume. At the preserved periodic deadline of tick 591,638, the three humans carried nine units and the shared crate held four. All three were fleeing at that sample. The copied running save validated at tick 597,192 with all three human inventories and the shared storage contents. In 30 live polls, 18 showed a pending decision and 17 subsequent polls showed an advancing tick. See the [Forever World operations log](forever-world.md#the-first-humans).

## Targeted behavior refinements · 2026-12-09

Forever World release 1.0.0-forever.8 accumulated 564 failed attacks and zero kills before the cutover. The old activity rechecked range after a one-second windup, before its seeded roll. The focused moving-prey case reproduced a prey leaving the 1 m range during that interval. The legacy counter combined failures from the completion check and misses from the 40% probability roll.

Release 1.0.0-forever.9 halved basal and movement water costs, extended drinking to eight simulated seconds and increased the refill to 100. Attacks now resolve immediately and retain two seconds of recovery. The controller adds seeded escape variation and directional food and water search. The solution built with zero warnings and all 57 tests passed. The focused cases covered moving-prey pursuit and attack, recovery during asynchronous replanning, checkpoint restore without duplicate attack effects, hydration and drinking, persistent flee and search destinations, boundary turns and resource interruptions. Playwright passed against Lab and the paused Forever World.

The migration rehearsal retained a partly completed drink, a directional search's legacy destination, an in-flight legacy attack and a carcass with five units of meat. Live cutover at tick 529,728 preserved the world and timeline, all 15 animals and their reserves, plans, entity and resource state, RNGs, statistics and the byte-identical journal prefix. The five upgrade events used sequences 559–563. After resuming at 5×, the first live check at tick 530,810 recorded one successful attack, one probability miss and one additional completed drink. The periodic sample at the preserved tick 531,638 recorded those counts and zero range or eligibility failures.

## Water, thirst and carcass lifecycle · 2026-12-09

Two seeded Synchronous Lab runs covered 1,500 simulated seconds each. Predators and perception finished with three Species B animals and one Species C. The run logged one completed drink, nine starvation deaths, eight remaining carcasses and no dehydration deaths. Mixed food sources finished with eight Species A animals and 29 Species B animals. It logged 154 starvation deaths and 147 old-age deaths. It logged no completed drinks or dehydration deaths.

The solution built with zero warnings and all 55 automated checks passed. The focused cases covered hydration costs, successful and aborted meals, drink validation and interruption, need priority, local perception and search retention, save and restore, and one carcass per death. Browser smoke passed against BQ-managed Lab and the paused upgraded Forever World. It checked the water sprite and droplet thought, hydration and carcass inspection, removal of dead animals from the maps, and preservation of Aquarium controls and food counts.

The format 6 rehearsal carried forward a carcass with five meat units and its original expiration. The deployed checkpoint comparison kept existing entities, animal physiology and activity progress, RNG state, death totals, time and the metrics deadline. The journal prefix matched byte for byte. After resuming at 5×, Forever World advanced with animal decisions pending. The first upgraded periodic sample, sequence 547 at tick 465,638, reported 81 series. Mean hydration was 89.9, 90.5 and 86.3 for A, B and C respectively. Thirsty counts, active and completed drinks, and dehydration deaths were zero at that sample. Later polls showed Species C seeking water and the completed-drink count reached one by tick 471,351. The next sample, sequence 548 at tick 471,638, recorded that drink. There were no dehydration deaths in this observation window. Animal decisions were pending in 33 of 40 polls while the world continued advancing.

## Persistent escape and predator excursions · 2026-12-09

- With a stationary predator beside an apple source, hungry prey continued toward an 18 m clearance goal after the predator left perception. A restored prey kept the goal when the hidden predator moved. A newly visible threat could change the goal. In a 4 × 4 m world, the bounded goal let the escape conclude even though the desired clearance was unreachable.
- A three-leg test excursion completed successive 10 m legs, including after a checkpoint round trip. Hunger and opportunistic scavenging interrupted excursions at decision boundaries. Tests at 149, 150, 200, 210 and 220 satiety verified the food-seeking bands, suitable scavenging plan retention and meal preservation.
- The build completed with zero warnings and errors, all 47 simulation checks passed, and the browser suite passed in both environments. The format 6 cutover kept tick 417,670, the existing world ID and timeline, the activity and resource state, and the byte-identical journal prefix. Forever World resumed at 5× and saved successfully. Lab was left ready on Mixed food sources at tick zero.

## Predators and perception

The seed 42 Lab preset ran for 6,000 Synchronous ticks, or 600 simulated seconds. It finished with 3 Species A, 5 Species B and 1 Species C. Four animals starved, leaving four carcasses with 23 of their initial 24 meat units available. The run counted 137 failed attacks and zero predation deaths. The focused attack tests separately exercised successful attacks, misses and prey leaving attack range. A second run on the Lab service used Asynchronous decisions. At 139.9 simulated seconds the predator was hunting, three herbivores were fleeing and three were searching for food. These runs exercise the mechanics over short windows.

The build completed with zero warnings and errors, and all 44 semantic checks passed. The Lab API and browser checks passed. The Forever World browser check verified the deployed viewers, paused upgrade records and history retrieval. A disposable migration preserved all existing checkpoint fields and journal records through its cutover, then saved and restored after the first ordinary predator spawn. Live deployment preserved its original ID, tick and timeline and resumed at 5×. See the [Forever World operations log](forever-world.md#predator-introduction).

## Earlier ecosystem runs

All runs below started with six animals of each species. They used seed 42, Synchronous decisions and 3,000 ticks of 0.1 simulated seconds. Peaks are from samples taken every simulated second. The living population limit of 300 was never reached in these runs.

| Preset | Peak living | Final living A / B | Births A / B | Deaths A / B | Starvation / old age | Final apples / berries |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Abundant ecosystem | 252 | 63 / 189 | 356 / 186 | 299 / 3 | 273 / 29 | 4 / 3 |
| Limited ecosystem | 23 | 2 / 2 | 7 / 6 | 11 / 10 | 16 / 5 | 0 / 0 |
| Apple competition | 38 | 5 / 17 | 38 / 16 | 39 / 5 | 36 / 8 | 2 / 0 |
| Mixed food sources | 59 | 11 / 46 | 43 / 47 | 38 / 7 | 37 / 8 | 0 / 1 |
| Seasonal preparation | 29 | 0 / 10 | 11 / 11 | 17 / 7 | 14 / 10 | 0 / 1 |
| Mixed food sources, B eats apples only | 34 | 7 / 20 | 30 / 21 | 29 / 7 | 29 / 7 | 1 / 60 |

Both species reproduced in the abundant ecosystem. Starvation accounted for 273 of the 302 deaths. Limited food sustained four animals by 300 seconds, after a peak of 23. Natural deaths occurred in every run.

Apple competition uses four trees and no bushes. Both species competed for apples. Species B grew while Species A declined. Mixed food sources adds five bushes. In the paired mixed run, the only configuration change was Species B's compatible food list. With berry access, Species B finished with 46 animals versus 20 with an apple-only diet. Species A finished with 11 versus 7. When Species B ate only apples, all 60 units of berry capacity were full at the end. This is one seed and a 300-second window. Seasonal preparation uses slow food renewal and larger reserves throughout.

To reproduce the table, run each preset for 3,000 ticks with the CLI. For the paired run, save the mixed result's `config` as a separate JSON file, set `species[1].compatibleFoodTypes` to `["Apple"]`, and pass it with `--config`.

## Verification record

- Solution build passed with zero warnings and errors. The BQ-managed viewer held a DLL lock and was stopped for the rebuild.
- The C# harness passed 24/24 checks, including two foragers competing for the last apple, retargeting to a closer source and preserving a meal when a delayed decision arrives. The cap was verified by configured contention at the limit.
- Five preset runs, the paired diet run and the example JSON configuration ran successfully.
- Playwright in Microsoft Edge passed against the BQ-managed instance. The HTTP smoke check passed playback, pause, single-step, reset replay and invalid config handling.
- BQ reported ProjectSim managed and ready. The viewer was left on Mixed food sources at tick zero, paused at 1×.

## Forever World foundation verification

A disposable BQ-managed instance of release `1.0.0-forever.2` ran at 75×. At 3,210.4 simulated seconds it had recorded 352 natural births, four spawns, 202 starvation deaths and 145 old-age deaths. Sixteen living animals remained. Species A triggered replenishment during this run. A separate disposable population drop verified that the Species B spawner reintroduced its species and that both transitions appeared as structured journal events.

- The solution built with zero warnings and errors. The C# harness passed all 29 checks, including active movement and meal restoration, both RNGs, spawn revalidation and nonblocking controller timeouts.
- Browser checks passed against Lab and the disposable Forever viewer. The Forever check exercised map spawners, save controls, timeline identity and event and metric cursor retrieval.
- BQ checks confirmed independent process ownership during the Lab rebuild, controlled-stop saves, paused and running restore, autosave rotation and refusal to recreate missing or invalid saves. The deployed binary hash stayed unchanged across lifecycle operations.
- The history-enabled build retained explicit metrics by simulated-time range and cursor across a normal restart. Restoring an older checkpoint forked the timeline, kept the inherited prefix and returned HTTP 409 for an abandoned cursor. Upgrade preparation on a disposable copy preserved prior journal records, added upgrade and migration events and saved a paused checkpoint.

See the [Forever World operations guide](forever-world.md) for the initial world configuration and procedures.

## Forever World ecology rebalance · 2026-12-09

Disposable Lab runs used the saved deployment configuration and its simulation assembly. Activity shares count living animal-ticks. Idle includes time between plans and while waiting for Asynchronous results. The transition run started with 20 living animals and three available food units. It reused the same captured world boundary for the previous and deployed settings. The previous run covered 15 simulated minutes and the rebalance ran for 25. Both used the production 0.1-second tick and Asynchronous decisions paced at up to 20×.

| Checkpoint trial | Rest | Move | Eat | Idle | Wait for food | Median time between meals |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Previous A | 3.7% | 82.1% | 4.3% | 4.7% | 5.2% | 10.8 s |
| Deployed A | 84.3% | 1.1% | 1.6% | 11.8% | 1.2% | 5 min 11 s |
| Previous B | 1.6% | 91.2% | 2.3% | 3.1% | 1.8% | 15.4 s |
| Deployed B | 78.5% | 6.5% | 1.6% | 11.1% | 2.2% | 6 min 1 s |

In the previous trial the population went from 20 to 17, with 92 births, three spawns, 52 starvation deaths and 46 old-age deaths. The rebalanced trial retained all 20 and ended with 47 apples and 36 berries. A fresh seven-animal, 30-minute favorable run spent about 95% of animal-ticks resting with median meal intervals of 5 min 16 s for A and 6 min 47 s for B. Rest exceeded the 60–80% target when food stayed available nearby. The controller typically rests within reach after eating and can use the same source again. Local depletion still causes movement and waiting.

Three-day runs used the 0.1-second tick and Synchronous decisions for repeatability. They began with four A and three B. Each reached a peak of 21 animals.

| Seed | Living A / B at day 3 | Births A / B | Deaths A / B | Starvation | Final apples / berries |
| --- | ---: | ---: | ---: | ---: | ---: |
| 42 | 8 / 7 | 12 / 6 | 8 / 2 | 0 | 48 / 36 |
| 93 | 9 / 8 | 13 / 6 | 8 / 1 | 0 | 44 / 36 |

First births occurred around 18 hours for A and 27 hours for B. Neither run reached the safety cap. A separate empty-population run produced three A and two B through the existing spawners within three simulated minutes. These runs span early generations and two seeds. Population equilibrium and the long-term activity distribution on the deployed Asynchronous world remain unmeasured.

A two-minute live sample at 1× began 23 simulated seconds after resuming, with empty food stocks. Species A spent 57.4% of samples resting, 17.2% moving and 4.5% eating. Species B spent 35.4% resting, 44.5% moving and 2.3% eating. All 17 animals remained alive as food started to recover. Subsequent playback changes cut short a second 1× sample. A later snapshot at 5× had 28 available food units and 16 of 17 animals resting.
The deployed binary validated the independent backup and staged save. The paused live restore matched the staged config, IDs, sampled traits, ages, satiety, food stocks, spawner counts, cumulative population counters and journal lineage. The same service advanced and saved at 1× after resuming. Binary hashes matched before and after the cutover. The Release build, all 29 C# checks, and Playwright checks on Lab and Forever World passed. The Debug build was blocked by the running Lab's DLL lock.

Local experiment and migration evidence is under `artifacts/ecology-rebalance/`. See the [Forever World operations guide](forever-world.md#deployed-ecology) for the complete tuning values and cutover details.

## Spontaneous and social behavior · 2026-12-09

Two fresh Lab runs used the live rebalanced ecology and the selected Forever World behavior parameters. Each began with four Species A and three Species B animals and ran for about eight simulated minutes at 30×. Both retained all seven animals, with no births in this window. These runs used the same placement rules as a fresh world and are short observations of the feature.

| Seed | Decision policy | Simulated seconds sampled | Social movement legs observed | Social Rest to MoveTo transitions observed |
| --- | --- | ---: | ---: | ---: |
| 42 | Synchronous | 483.6 | 5 | 2 |
| 93 | Asynchronous | 482.9 | 8 | 4 |

Both runs showed Rest, Wander and Socialize, plus normal food pursuit and eating. In both, Species B was observed socializing more often than Species A. The Asynchronous run had pending animal decisions in 68 of 110 samples and never reported a decision wait. Polls sampled roughly every four simulated seconds, so brief activity transitions could fall between samples. Full samples are under `artifacts/behavior-lab-runs.json`.

- The solution built without warnings and all 32 C# checks passed. Browser checks passed against Lab and the paused upgraded Forever World.
- Format 2 to 3 migration was checked on a disposable snapshot and again with a reserved meal and a movement plan. The exact existing plan records, food reservation, both RNGs and prior history carried across.
- The live upgrade used the paused boundary at tick 127,844 and restored all 17 animals. No meal reservation or food plan was active at that boundary. The original timeline gained the application upgrade, feature introduction and save migration events. After resuming at 5×, Forever World advanced and saved new behavior metrics for both species.

See the [Forever World operations guide](forever-world.md#spontaneous-behavior) for the deployed settings and rollback pair.

## World expansion and movement modes · 2026-12-09

Two fresh Lab runs used the expanded 64 × 48 map with 28 plants, the rebalanced animal physiology, and the proposed movement multipliers. Each began with seven animals and 84 available food units. Both ran for about 20 simulated minutes at 50× and retained all seven animals.

| Seed | Decision policy | Simulated seconds sampled | Distinct plants used for observed meals | Animals observed outside the original bounds | Final apples / berries |
| --- | --- | ---: | ---: | ---: | ---: |
| 42 | Synchronous | 1,200.9 | 7 | 6 of 7 | 87 / 72 |
| 93 | Asynchronous | 1,206.9 | 7 | 6 of 7 | 87 / 71 |

Wander, Socialize and Forage movement were observed at their configured effective speeds. Food accumulated overall while meals occurred at plants in the old and added terrain. The Asynchronous run had pending decisions in 104 of 164 samples and no wait for decisions. These polls can miss brief meals or movements and cover an early period in the expanded ecology. Full samples are under `artifacts/expansion-lab-runs.json`.

Build and all 35 C# checks passed. Browser checks covered the movement inspector, editable mode settings and the expanded map at desktop and mobile widths. Disposable migrations validated seeded positions and unique source IDs, food conservation and nominal production, and active social, wandering and forage movement alongside an already reserved meal.

Forever World was restored at tick 203,319 with 17 living animals, 47 available apples and 33 available berries. The live boundary had no active move or reserved meal. The paused viewer and checkpoint matched the prior state apart from the documented expansion and movement settings. Playback resumed at 5×, then advanced and saved fresh metrics on the same timeline. The [operations guide](forever-world.md#expanded-world) records the release, resource changes and rollback location.

## Aquarium and Forever World food adjustment

- The final solution build completed with zero warnings and errors. The C# harness passed 36/36 checks, including food migration, preservation of active plans and meal reservations, and asynchronous controller progress. Four 3,000-tick Lab smoke experiments completed.
- The Lab HTTP smoke check passed. Edge browser checks passed on both BQ-managed hosts, including fullscreen, 1366 × 768 and 1920 × 1080 layout, the zero-food label, the thought-bubble control, movement interpolation, reset and reconnection. Inspection of the rendered Forever World images confirmed distinguishable sprites, readable plant counts and visible rest and food-seeking cues. Detailed map and inspector checks also passed.
- A matched app and data backup was taken before upgrading to `1.0.0-forever.5`. The staged save matched the stopped save except for the expected settings, version, save timestamp and journal cursor. The comparison included world and timeline identity, both RNGs, activity and reservation state, cumulative statistics and the byte-for-byte prior journal. Forever World resumed at 5× with Asynchronous decisions from tick 279,638. BQ executed the published DLL directly.

- The first post-cutover metric was recorded at tick 285,638 (28,563.8 simulated seconds) as sequence 496, exactly 600 simulated seconds after cutover. It was published by the 60-second wall-clock autosave. Both BQ services remained ready.

## 2026-12-13 — Markdown export, Forever .19

Upgrade preparation preserved the simulation checkpoint byte for byte at tick 16,751,179, format 13. The existing journal prefix, Chronicle files and scheduler accounting were retained. No ecological or scheduling parameters changed. The restored world resumed at 5×. The first seven-day Standard review captured tick 16,751,952, with 1,008 metric samples, six daily reports and three period reports. The two partial edge intervals lack whole Chronicle reports. Sampled metrics stop at 1,674,963.8 seconds and the snapshot is at 1,675,195.2 seconds. While rendering, a concurrent read returned tick 16,751,969 and the post-export read returned tick 16,752,262. Chronicle requests remained at 112. Both BQ environments passed browser smoke checks, including a separate live review and individual report download check.
