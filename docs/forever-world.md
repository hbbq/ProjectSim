# Forever World operations

| Environment | BQ service | Viewer |
| --- | --- | --- |
| ProjectSim Lab | `projectsim` | [localhost:5271](http://127.0.0.1:5271) |
| Forever World | `projectsim-world` | [localhost:5272](http://127.0.0.1:5272) |

Both environments share the application source. Lab runs the development build and can be reset freely. Forever World runs `artifacts/forever/app/ProjectSim.Web.dll`. Its data lives in `artifacts/forever/data/`, outside the publish directory and the development build outputs. The shared BQ registry starts the published DLL directly. BQ never invokes a build, publication, initialization, upgrade or migration when starting it.

Run BQ commands from `D:\SC\BQ`. `status projectsim-world` checks readiness, and `show` and `hide` control the service console. Owner authorization is required for disruptive Forever World actions, including deployments, migrations, stops and restarts. On systems with restricted script execution, run BQ through `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\bq.ps1` with the same arguments.

## Ecological Recovery and Agricultural Expansion

Release `1.0.0-forever.21` migrated format 14 to 15 at tick **55,557,149**, elapsed **5,555,714.9 s** (Day 65). World `e423f55c-b478-4664-897b-e5a8ba14c8c6` continues on timeline `dd91f207-9411-4e05-9ee8-367cac36c644`. The matched .20 app and data are in `artifacts/forever/upgrade-recovery-20261222T091857823Z/before`. The original directories are separately retained in `original`. Follow the controlled procedure below. The migration command on the paused working copy was

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade "--World:DataDirectory=$working" --World:PreviousVersion=1.0.0-forever.20 --World:EcologicalRecovery=true
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate "--World:DataDirectory=$working"
~~~

The stopped checkpoint ended at sequence 24,480. Sequences 24,481 through 24,485 record the upgrade, effective configuration and prior rules, instrumentation, baseline metrics and migration. All 41 living individuals (1 A, 0 B, 20 C, 20 humans), their plans, biographies and inventories, eight shelters and four growing plots carried across. The world gained eight empty natural burrows with new IDs. There was no animal injection, new building or crop at migration. The old journal prefix and all 333 Chronicle files matched byte for byte. The paused viewer and Chronicle checks passed. BQ left the replacement process running at 5x with asynchronous decisions after reporting the original PID had changed.

| Rule | Effective setting |
| --- | --- |
| A | 0.62 m/s base, 3x flee (1.86 m/s nominal), unchanged variation and 3x energy and 2x water costs per meter |
| All living species | Full 100 reserve initially, sprint costs 1/s, stationary light recovery 0.5/s, walking neutral, exhaustion ends at 25 |
| B | Eight refuges, three places each, 12 m detection and 1 m entry, four remembered locations, 25 s reentry delay |
| Spawners A / B / C / Human | 21,600 / 21,600 / 86,400 / 3,600 s between successes, minimum populations 3 / 2 / 1 / 3, global limit 60 |
| Placement | Seven animal regions of radius 4 m. A and B require 12 m clearance from compatible predators. Humans remain at First Settlement. |
| Plots | Target max(2, ceiling(inhabitants / 2)), validated footprint within 1.75 settlement radii. Two seeds, 172,800 s growth, 48 vegetables and four seeds per future sowing. Existing commitments retain 12. |
| Well | Water farther than 3 m from center can motivate one well within 1.5 settlement radii. 16 stone, eight wood, 900 work-seconds, 1.5 m interaction, unlimited ordinary eight-second drinks of up to 100 hydration. |

For a spawner with a prior success, the new deadline is the saved deadline plus the change in interval. An overdue deadline permits one ordinary attempt. A never-used spawner keeps its existing deadline. Deferrals retry on the existing decision cadence. The first successful placement starts a fresh interval. The human deadline is unchanged.

[Download the recovery World Review](http://127.0.0.1:5272/api/export/review?range=recovery). The baseline is [4346114.9, 5555714.9) s and observation is [5555714.9, 6765314.9) s. An exact endpoint metric is due at tick 67,653,149. The review labels partial coverage until then and compares against the full baseline. The endpoint neither pauses nor changes the simulation. The historical [first month](http://127.0.0.1:5272/api/export/chronicle?id=d9f342595b6cd2c6bc9686a4c39bf59fe1eb7d90ce2e16e965c63d79db4865a8&revision=1) and [second month](http://127.0.0.1:5272/api/export/chronicle?id=3c05118fe95b8eea7ea858cf99e8c33d92f2063c93bb945dd3c6e0302a723885&revision=1) remain original records.

## Survival and Resource Intelligence

Release `1.0.0-forever.20` migrated format 13 to 14 at tick **16,905,944**, elapsed **1690594.4000000001 s** on Day 20. The world ID is `e423f55c-b478-4664-897b-e5a8ba14c8c6` and the timeline remains `dd91f207-9411-4e05-9ee8-367cac36c644`. The matched rollback pair is in `artifacts/forever/upgrade-survival-20261213T103254036Z/before`. The old deployment is separately retained under `previous`. Use the controlled procedure below and a paused working copy only. The migration command for this release was

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:PreviousVersion=1.0.0-forever.19 --World:IntroduceSurvival=true --World:DataDirectory="$working"
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory="$working"
~~~

The migration added ApplicationUpgraded, SurvivalConfigurationChanged, a WorldMetrics sample and SaveMigrated (sequences 4782 through 4785). All existing spawners started a full cooldown from cutover because their last successful spawn time was unavailable in the checkpoint. The next eligible attempt still requires an observed population deficit and room under the existing global ceiling of 60. Decisions remain asynchronous at 5x.

| Species | Awareness / avoidance / immediate escape (m) | Minimum living | Decision interval (s) | Cooldown (s) |
| --- | --- | ---: | ---: | ---: |
| Species A | 9 / 9 / 6 | 3 | 8 | 1,800 |
| Species B | 7 / 7 / 4.667 | 2 | 10 | 1,800 |
| Species C | No perceived predators | 1 | 30 | 21,600 |
| Human | 15 / 6 / 2 | 3 | 30 | 3,600 |

Below 10% of either maximum reserve, non-immediate danger can be tolerated. Humans started with empty general memory and kept their settlement knowledge. They retain up to 64 local observations for 172,800 s. The preferred reserve is twice the sowing cost for existing and planned cultivation, initially eight seeds for two plots. The 100-unit material store allows new seed deposits up to 25 seeds. All 97 existing seeds remain withdrawable. The two plots continue their original 172,800 s growth intervals.

### Seven-day follow-up

[Download the exact comparison once the end is reached](http://127.0.0.1:5272/api/export/review?range=custom&from=1690594.4000000001&to=2295394.4&compareFrom=1070395.2000000002&compareTo=1675195.2000000002). The new interval is `[1690594.4000000001, 2295394.4)` s, ending at tick 22,953,944. The baseline is the original `artifacts/exports/projectsim-world-review-day-013-to-020.md` selection `[1070395.2000000002, 1675195.2000000002)`. The gap between baseline and upgrade is excluded. The comparison uses those historical journal bounds. The original export retains the contemporary snapshot. Future exports label live state, configuration and living biographies separately. Custom `compareFrom` and `compareTo` override the default preceding interval.

The checkpoint carries a one-time metric deadline at the end of day seven after upgrade. Playback and the existing 600-second cadence continue unchanged. Events use half-open bounds and a sample exactly at the end closes cumulative counter deltas. Earlier periods lack the new dimensions. Compare lifecycle deaths, age and cause cohorts, time fleeing, critical physiology, births and spawns, predator and prey trajectories, stock, recovery, cultivation and memory visit outcomes. Review findings do not trigger any automatic change.

## World Review and Chronicle export

Release `1.0.0-forever.19` retains format 13. Use the controlled upgrade procedure below with `--World:PreviousVersion=1.0.0-forever.18` and no migration or feature switches. Only ApplicationUpgraded is appended by preparation. The matched pre-upgrade backup is under `artifacts/forever/upgrade-review-20261213T094000861Z/before`.

**Restore caveat** — the original .18 validator can reject long-lived individuals because accumulated fractional ticks drift from the multiplication-based clock. Animal 1841 exceeded the former absolute tolerance by about nine microseconds during rehearsal. Release .19 allows bounded floating-point drift on restore without changing any recorded measurement. For an authorized .18 rollback, use a separate working copy of the matched backup and the validated fallback at `artifacts/review-check/rollback` (original .18 application with only the tolerance-corrected simulation DLL). Revalidate before startup. Preserve the original backup unchanged.

## The First Farmers

Release `1.0.0-forever.18` uses save format 13. Apply the [controlled upgrade procedure](#deliberate-upgrade-and-rollback) to a separate copy of the stopped format 12 data.

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.17 --World:IntroduceAgriculture=true
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

| Parameter | Setting |
| --- | --- |
| Wild sources | Six seed plants, four seeds each, 20 simulated seconds to gather one, one seed replenished per 7,200 simulated seconds |
| Placement | World-seeded positions, three plants within 15 m of First Settlement's center, all outside its radius |
| Plot establishment | Two by two meters, 180 simulated work-seconds and zero materials |
| Cultivation | Two seeds, 30 simulated seconds to sow, 172,800 simulated seconds to mature, 12 food and four seeds per crop |
| Harvest | 10 simulated seconds per unit, with uncollected yield held on the plot |
| Root vegetable meal | 40 energy and five hydration, one simulated second |
| Storage | Roots in the existing 50-unit food store and seeds in the 100-unit material store |
| Farming preference | 0.45 per eligible decision, with a target of one plot per two living inhabitants and one active farm project per settlement |

Preparation adds only the six seed source identities. The same human inventories and stores retain all stock, while humans gain root vegetables as compatible food and the stores accept the new types. Agriculture starts with zero plots. The journal appends `AgricultureIntroduced` and a boundary metric. Later ordinary activities can record `FirstFarmPlotEstablished`, `FirstCropSown` and `FirstCultivatedCropHarvested` with the responsible individual's ID and name.

Agricultural work sums simulated time spent gathering wild seeds, preparing plots, sowing and harvesting. World food production counts matured yield. Harvest tracks successful inventory transfers separately. Maturation and its produced food also credit the sower's lifetime statistics while that individual remains alive. The same crop's yield remains harvestable if the sower dies.

## The First Builders

Release `1.0.0-forever.17` introduces format 12. Use the controlled upgrade procedure with a separate copy of the stopped format 11 data.

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.16 --World:IntroduceBuilders=true
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

Preparation preserves the saved identity, timeline, tick, elapsed simulated time, playback speed, both RNGs, existing entities, activities, reservations, inventories and metric deadline. It appends 31 new identities for the material store and 30 sources and names the existing living humans. Their histories and diagnostics keep existing coverage. Earlier lifecycle records retain their original contents.

| Deployed parameter | Setting |
| --- | --- |
| Wood trees | 18 trees, eight units each, 30 simulated seconds per unit |
| Wood replenishment | One unit per 3,600 simulated seconds per tree |
| Stone deposits | 12 deposits, 12 finite units each, 45 simulated seconds per unit |
| Source placement | World-seeded placement. Five wood trees and four stone deposits are seeded within 16 m of First Settlement's center, outside its 6 m radius |
| Material storage | 100 units of wood and stone at (85, 54) |
| Stone axe | Two wood and two stone, 120 simulated seconds, wood gathering reduced to 15 seconds |
| Shelter | Twelve wood, four stone and 600 simulated work-seconds, with two occupant slots |
| Shelter rest | Basal energy and water consumption multiplied by 0.5 during rest inside |
| Production behavior | 0.65 builder preference per eligible decision, 0.35 seed-and-ID axe preference, 30-second work bouts, dawn and daytime |
| Planned capacity | Living home inhabitants, counting active projects and completed shelter capacity. One active project per settlement |

Paused preparation starts with zero axes, projects and shelters. The original shared food store remains associated with First Settlement beside the new material store. Validation checks the old checkpoint fields, byte-for-byte journal prefix, Chronicle archive and scheduler, and the new sources and names. The introduction produces a `BuildersIntroduced` event and a metric sample at the upgrade boundary. The first ordinary tool, project and building produce `FirstToolCrafted`, `FirstConstructionProjectInitiated` and `FirstBuildingCompleted` with contributing human names and stable IDs.

## Individual observability

The observability release uses save format 11. Prepare an independent copy of the format 10 data using the [controlled upgrade procedure](#deliberate-upgrade-and-rollback).

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.15 --World:IntroduceObservability=true
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

Preparation carries forward the existing identities, origins and birth times derived from saved ages. Parentage, spawn source and birth location are unavailable for pre-upgrade lives where the previous format never stored them. Each living individual starts a partial-life measurement window at the migration boundary. New individuals receive full-life coverage. Earlier deceased individuals and earlier quantities remain unavailable as biographies. The prior statistics, timeline, reports and schedule are preserved. An observability introduction event and an initial metric sample document the new definition at the cutover. The existing periodic sample deadline carries forward.

The detailed viewer opens living biographies from an animal's inspector and deceased biographies from the registry or a carcass. `GET /api/individuals/{id}` returns the biography when known. `GET /api/individuals?search=Species%20A&limit=30` searches deaths by ID, species or cause. Pass the returned `nextBefore` as `before` to continue a search. The latest entries appear first. `GET /api/history?category=lifecycle` provides structured birth, spawn and death records on the visible timeline. A death includes the last physiology, intention and activity, attacker and carcass identities where applicable, home, cumulative measurements and diagnostic window.

### Measurement definitions

| Measurement | Definition |
| --- | --- |
| Observed, intention and activity seconds | Individual-seconds of simulated execution. Each elapsed interval contributes to the current intention. The running activity accumulates only when executed. The two distributions overlap. |
| Hungry, thirsty and critical reserve seconds | Time below the configured hunger or thirst threshold, or below a diagnostic fraction of maximum satiety or hydration. Basal decline is integrated to the threshold crossing. Movement, nutrition and reproduction change reserves at their existing execution boundaries. |
| Distance and home presence | Actual movement in meters. Home and away seconds use the position at the start of each interval with an assigned home. |
| Food and drink | Completed resource units by food type, completed drinks and effective hydration gained from drinks after the reserve cap. Food's hydration is excluded from the drink measure. |
| Hunting | A rejected attempt records the first failed existing validation. A valid attempt records a probability miss or a kill. The existing aggregate failure counters retain their prior meaning. |
| Resources | Gathered, deposited and withdrawn units by type in each biography. World transfer counters group completed transfers by storage entity, direction, food type and daylight phase. |
| Population and turnover | Per-species sampled living counts and cumulative natural births, artificial spawns and deaths. Turnover between consecutive samples is births plus spawns plus deaths, alongside the sampled net population change. Death series with both species and cause start at instrumentation. |
| Daylight | Elapsed exposures split at dawn, day, dusk and night boundaries. Completed events and quantities belong to their completion phase. Sampled population, food stock and reserves are arithmetic summaries of instantaneous observations grouped by the sample's recorded phase. |

Set `diagnostics` in the ecosystem configuration for Lab experiments. The defaults retain up to 128 entries from the last 300 simulated seconds, sample every 10 seconds, and mark critical reserves below ten percent of maximum. Entries capture position, reserves, intentions, activity starts, ends and reasons, and up to eight detected threats. Intervening activity records share the same bound, so a busy individual can retain a shorter span. Living diagnostic windows persist in the checkpoint. Deaths keep a frozen window in the timeline journal. Full deceased biographies load from disk on demand.

## Settlements and the day/night cycle

The settlement release uses save format 10. Prepare the backed-up format 9 world on a separate working copy using the controlled upgrade procedure below.

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.10 --World:IntroduceSettlements=true
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

Preparation creates **First Settlement** with one new stable entity identity at the existing shared storage position (82, 55), radius 6 m. It associates the existing storage identity, retaining its contents and reservations. Existing humans receive the settlement as their home and human spawners receive settlement index zero. Offspring inherit the parent's home. The migration starts time-away tracking at the upgrade boundary for humans currently outside the settlement, since earlier departure times were never recorded. It preserves existing humans, animals, resources, activities, inventories, statistics, random states, world identity, timeline, tick and elapsed simulated time.

The world clock derives its day and phase directly from elapsed simulated seconds. Default days last 86,400 simulated seconds. Dawn runs from 05:00 to 07:00, day from 07:00 to 18:00, dusk from 18:00 to 20:00, and night from 20:00 to 05:00. Day one begins at elapsed time zero. Playback speed scales advancement in real time independently of these settings. Both viewers display the clock and gradual lighting transitions.

Human spontaneous behavior uses relative Rest, Wander, Socialize and ReturnHome weights of 35/25/25/15 by day and dawn, 40/10/20/80 at dusk, and 80/5/10/100 at night. Home seeking has a global multiplier of 1. Excess distance beyond the settlement and time away each add a capped preference term, scaled by 30 m and 3,600 simulated seconds respectively. Urgent needs and fleeing can interrupt returning home. New optional resource errands pass a 15% gate at night. Ongoing errands, meals and drinks can finish. Home knowledge is limited to the home settlement's identity and location. The existing ordinary perception rules apply to surrounding resources and entities.

Preparation records `ApplicationUpgraded`, `SettlementEstablished`, `DayNightCycleIntroduced` and `SaveMigrated` at the preserved boundary and writes a paused checkpoint with the previous playback speed. Periodic metrics retain their existing interval and next deadline. New settlement metrics are `settlement.population.human`, `settlement.humans.at_home`, `settlement.humans.away` and `settlement.humans.returning_home`, each with a `settlementId` dimension. Significant history records the introduction once. Routine daylight transitions and individual home arrivals remain ordinary simulation behavior.

Release `1.0.0-forever.11` cut over at tick 645,158, 64,515.8 simulated seconds into Day 1. The world ID remained `e423f55c-b478-4664-897b-e5a8ba14c8c6` and the timeline remained `dd91f207-9411-4e05-9ee8-367cac36c644`. First Settlement received ID 635, with storage 629 and its four apples intact. Humans 631, 632 and 633 and spawner 630 received home assignments. All 16 living animals, 16 active activities, 553 cumulative deaths and the prior journal were preserved. Upgrade events used sequences 595–598. The matched backup is under `artifacts/forever/upgrade-settlements-20261209T161027558Z/before/`.

Paused API and browser checks passed before playback resumed at 5×. The first upgraded metric at the preserved deadline of tick 645,638 recorded three inhabitants away from home, zero at home and zero returning at that sampling instant. The next sample at tick 651,638 recorded all three at home. Post-resume manual saves succeeded in dusk on the same timeline. The deployment script attempted to restore the previous BQ process snapshot after accepting the replacement. BQ left the new process in place, and the subsequent readiness check confirmed that both managed services were ready.

## The first humans

Release `1.0.0-forever.10` migrates save format 8 to 9. Forever World expands from 64 × 48 m to 96 × 72 m with 28 apple trees, 20 berry bushes and seven water sources. The migration appends twelve apple trees and eight berry bushes using seed `worldSeed XOR 0x31C82A57`, sampled independently in the eastern and southern extensions. Existing source definitions, available food, production deadlines, entities, plans, activity reservations, random state and cumulative statistics carry forward. New plants begin with four units of food and inherit their existing food type's production and nutrition settings. The population limit carries forward.

Shared food storage at (82, 55) holds 50 apple or berry units and has a 1.5 m interaction range. A new water source at (78, 53) serves the same area. Other new water sources are at (75, 18) and (29, 61). The enabled Human spawner at (80, 56) has a 4 m radius, a minimum population of three, a 30 simulated-second decision interval and one spawn per successful activity. Migration creates zero living humans. The first human arrives through an ordinary asynchronous decision and records `FirstHumanSpawned` in persistent history.

Humans reuse animal metabolism, hydration, aging, reproduction, movement, limited perception and the unified carcass lifecycle. Their configured lifespan is four simulated weeks, with individual variation, and reproductive maturity and cooldown are each one week. Speed is 0.65 m/s, maximum satiety is 200, initial satiety is 160, hunger begins below 120, basal energy consumption is 0.035 per simulated second and movement energy is 0.08 per meter. Hydration uses a maximum of 100, a thirst threshold of 45, basal water consumption of 0.02 per second and 0.04 per meter. Food detection reaches 18 m, water 20 m, other humans 14 m and threats 15 m. Human reproduction requires satiety above 135, costs 70 energy and creates offspring with 60 energy. Species C remains configured to hunt Species A and Species B, while humans perceive Species C as a threat. Human carcasses remain compatible meat sources.

Each human carries up to ten apple or berry units, aims to retain three food units and contributes toward a designated shared storage target of twenty. Gathering takes three simulated seconds, reserves source food and inventory capacity, and supplies nutrition only after later consumption. Consumption retains the original food definition's energy, hydration and duration. Deposit and withdrawal validate range, resource quantities, compatibility and capacity and commit atomically at the serialized simulation boundary. On death, activity compensation completes before remaining carried resources enter a spatial dropped-resource container. Empty dropped containers are removed.

The designated storage identity and position are known to its humans. Current contents are observed within ordinary limited perception. Humans prioritize danger and urgent needs, maintain personal reserves, sometimes contribute to storage and otherwise reuse resting, wandering and socializing. Storage targets and personal reserves bound collection and withdrawal. Transfer units accumulate in periodic metrics, while significant history records introduction and the first spawn. The existing 600 simulated-second metrics deadline and interval carry forward.

Prepare a copy of the stopped, backed-up format 8 world using the controlled upgrade sequence below.

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.9 --World:IntroduceHumans=true
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

Preparation records `ApplicationUpgraded`, `WorldExpanded`, `HumansIntroduced`, `InventoriesIntroduced`, `SharedStorageIntroduced` and `SaveMigrated` at the preserved boundary. It leaves the prepared world paused with the previous playback speed. The Lab preset **The First Humans** supplies a disposable asynchronous scenario for representative verification.

The 2026-12-09 cutover kept world `e423f55c-b478-4664-897b-e5a8ba14c8c6` and timeline `dd91f207-9411-4e05-9ee8-367cac36c644` at tick 585,646 (58,564.6 simulated seconds). It preserved 14 living animals and their active activities, 28 plants with 73 apples and 58 berries, four water sources, three animal spawners, both RNGs and 552 cumulative deaths. The live boundary contained zero reserved meals and zero extant carcasses. Focused tests restored and compensated reservations, and the migration rehearsal preserved an extant carcass. The population ceiling remains 60. The prior journal matched byte for byte and upgrade events used sequences 576 through 581.

Playback resumed at 5× after the paused API and browser checks. Human 631 spawned through spawner 630 at tick 585,648, recorded as event 583. The first upgraded metric at tick 591,638 used the preserved deadline and recorded three humans, 13 units gathered, nine carried and four in storage. A copied running save validated at tick 597,192 with three human inventories and four apples in storage. The world advanced while asynchronous decisions were pending. The matched backup is under `artifacts/forever/upgrade-humans-20261209T154946570Z/before/`. BQ reported that the snapshot's original PID had been replaced and left the new process in place. The deployed service reported ready and its DLL matched the published candidate.

## Targeted behavior refinements

Release `1.0.0-forever.9` migrates save format 7 to 8. Each existing animal keeps its current hydration. Maximum hydration stays at 100 and thirst starts below 45.

| Species | Basal water per simulated second | Base water per meter |
| --- | ---: | ---: |
| Species A | 0.025 | 0.050 |
| Species B | 0.020 | 0.040 |
| Species C | 0.0225 | 0.055 |

Run and Flee still multiply the base distance cost by 1.5 and 2. Apples, berries and meat supply 8, 12 and 15 hydration per meal. Each of the four existing water sources supplies up to 100 hydration on completion of an eight-second drink. The new duration applies to an in-progress drink while retaining its elapsed time and source.

Eligible attacks resolve immediately at activity start within 1 m, using the existing seeded 60% success probability. A hit kills through the shared death and carcass lifecycle. Hits and misses both enter two simulated seconds of uninterruptible recovery. A running attack from format 7 would carry its elapsed time into recovery without a retroactive hit. Queued attacks follow the new start rules. Legacy failure totals carry forward. New metrics distinguish probability misses and range or eligibility failures.

When selecting a new escape, prey vary its heading by up to 30 degrees where the existing bounds and threat clearance allow it. Escape distance, minimum fleeing time, perception and movement settings carry forward. Food and water searches use a seeded initial heading and 8–16 m Forage legs. After completing a leg, animals continue with up to 30 degrees of heading variation or turn inward when the bounds would shorten the leg. Search destinations and headings persist across saves. Detected resources and higher-priority behaviors can interrupt search. Spontaneous Wander uses its existing settings.

Prepare a working copy of the stopped, backed-up format 7 data using the [controlled upgrade sequence](#deliberate-upgrade-and-rollback).

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.8 --World:RefineBehavior=true
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

Preparation records `ApplicationUpgraded`, `HydrationAdjusted`, `PredatorAttacksAdjusted`, `EscapeAndSearchAdjusted` and `SaveMigrated` at the preserved boundary.

The 2026-12-09 cutover kept world `e423f55c-b478-4664-897b-e5a8ba14c8c6` on timeline `dd91f207-9411-4e05-9ee8-367cac36c644` at tick 529,728 (52,972.8 simulated seconds). The paused save preserved 15 animals, 28 plants, four water sources, three spawners, 85 apples, 57 berries, 551 cumulative deaths, 564 historical attack failures and 46 completed drinks. The original journal prefix matched byte for byte. Upgrade events used sequences 559–563. Playback resumed at 5×. The first upgraded metrics sample used the preserved deadline at tick 531,638 and recorded one successful attack, one probability miss and zero range or eligibility failures. The independent backup pair is under `artifacts/forever/upgrade-refinements-20261209T153040449Z/before/`.

## Water, thirst and carcass lifecycle

Release `1.0.0-forever.8` adds hydration and migrates save format 6 to 7. Maximum and initial hydration are 100, offspring start at 80, and thirst begins below 45. Existing animals receive full hydration at cutover.

The 2026-12-09 cutover preserved world `e423f55c-b478-4664-897b-e5a8ba14c8c6` on timeline `dd91f207-9411-4e05-9ee8-367cac36c644` at tick 462,603 (46,260.3 simulated seconds). It retained 16 living animals, 28 plants, three spawners, 68 apples, 59 berries, 550 historical deaths and the existing activity plans and RNG state. Extant carcass count was zero. The rehearsal preserved one pre-existing carcass with five units of meat. The journal prefix matched byte for byte. Upgrade events used sequences 541–545. Playback resumed at 5× and the first upgraded metrics sample used the preserved deadline at tick 465,638. The independent backup pair is under `artifacts/forever/upgrade-water-20261209T150609176Z/before/`.

| Species | Basal water per simulated second | Water per meter | Detection range |
| --- | ---: | ---: | ---: |
| Species A | 0.05 | 0.10 | 14 m |
| Species B | 0.04 | 0.08 | 16 m |
| Species C | 0.045 | 0.11 | 17 m |

Run and Flee multiply the distance cost by 1.5 and 2, respectively. Other modes use 1. Apples, berries and meat supply 8, 12 and 15 hydration per completed meal. In release 1.0.0-forever.8, water at (10, 10), (47, 7), (18, 36) and (52, 32) supplied 40 hydration per completed four-second drink within 1.5 m. The second source was moved from (48, 8) to keep it clear of plant 581.

Every animal death creates a carcass with the animal's ID, species and cause. All three species use the six-unit base setting. Default yields are six meat for predation, five for old age or dehydration, and two for starvation. Yields are rounded to the nearest unit with halves rounded up and a minimum of one unit. Existing carcasses carry forward with their original capacity and available or reserved meat. Format 6 lacked original-animal metadata, so those fields can be unknown. Historical deaths carry forward in the existing counters and journal.

Prepare a working copy of the stopped, backed-up format 6 data using the [controlled upgrade sequence](#deliberate-upgrade-and-rollback).

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.7 --World:IntroduceWater=true
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

Preparation preserves the saved boundary and records `ApplicationUpgraded`, `HydrationIntroduced`, `WaterSourcesIntroduced`, `CarcassLifecycleUnified` and `SaveMigrated`. Periodic history keeps the existing 600-second interval and next deadline. New samples include `animal.average_hydration`, `animal.thirsty`, `animal.behavior.seeking_water`, `animal.activity.drinking`, dehydration deaths, water source counts and `water.drinks_completed`.

## Behavior adjustment

Release `1.0.0-forever.7` migrated Forever World from save format 5 to 6 on 2026-12-09 at tick 417,670 (41,767 simulated seconds). It preserved world ID `e423f55c-b478-4664-897b-e5a8ba14c8c6` and timeline `dd91f207-9411-4e05-9ee8-367cac36c644`. The paused checkpoint kept all 16 living animals, 28 plants, three spawners, one carcass, 77 apples, 52 berries and five meat units. Activity progress and the next metrics deadline carried over. The journal prefix matched byte for byte. `ApplicationUpgraded`, `BehaviorAdjusted` and `SaveMigrated` were recorded as sequences 527–529. Playback resumed at 5×. The rollback pair is under `artifacts/forever/upgrade-behavior-20261209T145022900Z/before/`.

| Species | Escape clearance | Minimum fleeing duration |
| --- | ---: | ---: |
| Species A | 18 m | 10 simulated seconds |
| Species B | 14 m | 15 simulated seconds |

Species C’s spontaneous Wander uses 3–6 successive legs of 10–25 m where the world bounds allow. Below 230 satiety, its spontaneous wandering weight increases. Below 210, a detected compatible carcass can interrupt a rest or excursion. Active food seeking and hunting begin below 150.

Prepare a working copy of the stopped, backed-up format 5 data with the published candidate. Follow the [controlled upgrade sequence](#deliberate-upgrade-and-rollback).

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.6 --World:UpdateBehavior=true
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

Any format 5 Flee intention retains its movement plan and starts the minimum duration at cutover. Format 5 did not store the threat observation, so its first updated observation establishes that position when a threat is detected. Any in-progress Wander leg carries over and completes as originally planned. New excursions draw their configured leg count when selected.

## Predator introduction

Release `1.0.0-forever.6` migrated Forever World from save format 4 to 5 on 2026-12-09. The paused cutover preserved tick 336,499 (33,649.9 simulated seconds), world ID `e423f55c-b478-4664-897b-e5a8ba14c8c6` and timeline `dd91f207-9411-4e05-9ee8-367cac36c644`. The checkpoint carried forward 17 living animals, 28 plants, both herbivore spawners, 65 apples and 53 berries. The journal prefix matched byte for byte. The pre-upgrade application and data are paired under `artifacts/forever/upgrade-predators-20261209T142157456Z/before/`.

| Detection distance | Species A | Species B | Species C |
| --- | ---: | ---: | ---: |
| Compatible plant food | 10 m | 12 m | Disabled |
| Same species | 8 m | 12 m | 8 m |
| Predators | 9 m | 7 m | Disabled |
| Living prey | Disabled | Disabled | 10 m |
| Carcasses | Disabled | Disabled | 15 m |

Species C eats meat and hunts Species A and B. It moves at a nominal 0.55 m/s, or 1.65 m/s in Run mode. Nominal basal cost is 0.025 energy/s and base movement cost is 0.04 energy/m. Run multiplies movement cost by 1.8. The existing ±8% variation applies to movement speed, basal cost and lifespan. Spawn satiety is 250 out of 300. Active food seeking starts below 150, and spontaneous wandering has four times its base relative weight below 230. Base selection weights are 90 rest and 10 wander. Rests last 120–300 simulated seconds. Before the behavior adjustment, spontaneous wander legs spanned 2–8 m. That release also used this range for food search. The decision interval is one simulated second.

Species C reaches reproductive age at three simulated days, has a five-day cooldown and a nominal ten-day lifespan. Reproduction requires satiety above 260, costs 150 and gives the offspring 140. Attacks require detection and range of 1 m at the start and end of a one-second activity. An eligible completion rolls a 60% chance of success. Range loss before completion counts as a failed attack. A fresh carcass has six 90-energy meat units, decays after 3,600 simulated seconds and uses a five-second consumption activity within 1 m. All animal deaths leave carcasses in this world.

Playback resumed at 5× and the population cap stayed at 60. The new spawner was entity 596. It spawned the first predator, animal 597, at tick 336,501. Upgrade events are sequences 506–508 and `FirstSpeciesSpawned` is sequence 510. The first upgraded metrics sample used the preserved deadline at tick 339,638 and recorded 66 series, including predator population, births and spawns, meat, carcasses, predation, attacks, hunting and fleeing. The sampling interval stays at 600 simulated seconds.

## Aquarium and plant production

Release `1.0.0-forever.5` adds [Aquarium Mode](http://127.0.0.1:5272/aquarium/). It is designed for passive fullscreen observation. The [detailed viewer](http://127.0.0.1:5272/) remains available for inspection and administration.

| Food | Sources | Capacity per source | Current production interval | Energy / eating duration |
| --- | ---: | ---: | ---: | ---: |
| Apples | 16 | 6 | 256 ± 43 s | 32 / 5 s |
| Berries | 12 | 6 | 245 ± 37 s | 28 / 4 s |

Combined nominal output is about 6.69 units per simulated minute, down about 25% from 8.91, while stock is below capacity. Each source retains its pending production deadline. The new intervals apply when scheduling the subsequent deadlines.

The controlled cutover on 2026-12-09 kept the world ID and timeline at tick 279,638 (27,963.8 simulated seconds). The paused save preserved 17 living animals, both spawners, 78 apples and 54 berries. Events 492–494 recorded the upgrade, food production and metrics interval changes. Playback resumed at 5×. The rollback pair is at `artifacts/forever/upgrade-aquarium-20261209T140234469Z/before/`.

The upgrade sets persistent metrics sampling to 600 simulated seconds and schedules the first new sample 600 simulated seconds after the cutover. Prior measurements and cumulative counters carry forward. Significant events are recorded at their own simulation boundaries and immediately appear in recent world events. Running-world history becomes durable on a successful save. Live viewer updates, runtime diagnostics and 60-second wall-clock autosaves have independent cadences.

## Expanded world

Release `1.0.0-forever.4` expanded Forever World on 2026-12-09 at tick 203,319 (20,331.9 simulated seconds). The paused restore preserved the world ID, timeline and all 17 living animals. The original plant IDs 1–7 and both spawner IDs were retained. New plant IDs are 575–595. Of the 47 apples and 33 berries available at cutover, 23 apples and 15 berries moved to new plants. All available food was preserved. The upgrade recorded events 355–359 and resumed at 5×. The rollback pair is at `artifacts/forever/upgrade-expansion-20261209T134113016Z/before/`.

Forever World covers 64 × 48 meters. The original seven plants and both spawners remain at their prior positions. Seeded placement adds 21 plants across the four regions. New plants are at least 2.5 m from other plants. Food in excess of an original plant's new capacity moves to new plants of the same type.

| Food | Sources | Capacity per source | Production interval | Energy / eating duration |
| --- | ---: | ---: | ---: | ---: |
| Apples | 16 | 6 | 192 ± 32 s | 32 / 5 s |
| Berries | 12 | 6 | 184 ± 28 s | 28 / 4 s |

Combined nominal output is about 8.91 units per simulated minute, or 4.49 energy per simulated second while food stocks are below capacity. Maximum aggregate stock rises from 84 to 168 units as food spreads across the larger area. Each original source keeps its production phase with the remaining wait multiplied by four. New sources have independent seeded first deadlines within their nominal interval.

| Movement mode | Speed multiplier | Energy per meter multiplier |
| --- | ---: | ---: |
| Socialize | 0.50 | 0.80 |
| Wander | 0.65 | 0.90 |
| Forage | 1.00 | 1.00 |
| Run | 1.50 | 1.80 |
| Flee | 2.00 | 3.00 |

Both species use these initial multipliers. Existing movement requests gain the mode appropriate to their behavior. Source-linked movement and historical requests with no specific movement purpose use Forage. Movement progress, reserved meals and sampled animal traits are carried across the upgrade. The standard controller uses Socialize, Wander and Forage.

## Deployed ecology

On 2026-12-09, Forever World was rebalanced at tick 52,964 (5,296.4 simulated seconds). The live checkpoint takes precedence over the original initialization preset. The rebalance used seed 42, 0.1-second ticks, a population limit of 60 and the original 32 × 24 m layout. At that time the four apple trees and three berry bushes each held up to 12 units. The expansion supersedes the original counts and capacities. The current production intervals are listed above.

| Species parameter | Species A, previous → deployed | Species B, previous → deployed |
| --- | ---: | ---: |
| Movement speed (m/s) | 3 → 0.62 | 1.8 → 0.40 |
| Basal energy per second | 0.65 → 0.105 | 0.35 → 0.075 |
| Movement energy per meter | 0.15 → 0.12 | 0.08 → 0.07 |
| Maximum satiety | 90 → 100 | 140 → 150 |
| Initial satiety | 70 → 81 | 110 → 116 |
| Hunger threshold | 75 → 58 | 115 → 92 |
| Minimum reproductive age | 24 s → 18 h | 45 s → 27 h |
| Reproduction cooldown | 30 s → 32 h | 55 s → 48 h |
| Reproduction satiety threshold | 65 → 82 | 100 → 113 |
| Reproduction energy cost | 30 → 49 | 45 → 78 |
| Offspring initial satiety | 25 → 48 | 40 → 75 |
| Nominal maximum lifespan | 180 s → 2 days | 300 s → 3 days |

| Food parameter | Apples, previous → deployed | Berries, previous → deployed |
| --- | ---: | ---: |
| Production interval and variation | 10 ± 1.5 s → 48 ± 8 s | 12 ± 1.8 s → 46 ± 7 s |
| Energy per unit | 24 → 32 | 18 → 28 |
| Consumption duration | 1 s → 5 s | 0.7 s → 4 s |

Species A eats apples. Species B eats either food, has lower basal and movement costs, and matures later. At the hunger threshold there is headroom for a whole unit of either compatible food. Near that threshold, a meal covers roughly 5.1 minutes of basal metabolism for A and 6.2–7.1 minutes for B before travel, individual variation and reproduction. A 10-meter trip costs 1.2 movement energy for A or 0.7 for B, in addition to basal metabolism during travel. At their nominal intervals the four trees and three bushes together produce about 4.5 energy per simulated second when stock is below capacity. Local competition affects availability.

The cutover paused and saved the existing world, validated a staged checkpoint and journal with the deployed binary, backed up the stopped data directory, restored at the same tick, and resumed at 1×. It recorded `EcologyRebalanced` as event 93 on the existing timeline. The backup is at `artifacts/ecology-rebalance/cutover-20261209T124737816Z/before/`. The save format and application version stayed at 2 and `1.0.0-forever.2`, respectively.

All existing animals kept their chronological ages, positions, origins and IDs. Speed, basal metabolism and lifespan were multiplied by the ratio of new to old species values, preserving sampled individual variation. Satiety was scaled by capacity. The 11 animals below half their previous hunger threshold received a tapered reserve of up to 18 energy to bridge regrowth while staying hungry. Three Species B animals had active reproductive cooldowns. Their remaining time was scaled by the new-to-old cooldown ratio, with the new minimum age as the earliest possible date. Food stock, reserved meals, current plans, and the next scheduled food production carried across the boundary. Ongoing meals use the new energy and durations. Subsequent plant production uses the new intervals.

| Enabled spawner | Position | Radius | Global minimum | Decision interval |
| --- | --- | ---: | ---: | ---: |
| Species A | (8, 8) | 4 | 3 | 8 simulated seconds |
| Species B | (24, 16) | 4 | 2 | 10 simulated seconds |

Each spawn creates one animal at a seeded random position within the spawner's radius and world bounds. Radius zero places the animal at the spawner. Spawners appear on the map and are selectable. The viewer shows world identity, version, history, population and save status. Use Pause, Resume, speed and Save world to administer it. The loopback API exposes `GET /api/state`, `POST /api/control` (`start`, `pause`, `speed`) and `POST /api/save`.

Forever World requires Asynchronous decisions for every actor. Controller computation runs off the simulation worker. While it runs, activities progress on the simulation worker, which applies valid results at a later boundary. The coordinator allows up to 128 outstanding controller invocations. When capacity is full, actors keep their existing activities and retry at their normal interval. An invocation that ignores cancellation keeps its slot until it exits. The save records decision timings and counters, and any outstanding computation or unapplied result is discarded and requested again from a fresh observation after restore. Lab supports Asynchronous, Scheduled and Synchronous modes.

## Spontaneous behavior

Release `1.0.0-forever.3` introduced these settings on 2026-12-09 at tick 127,844 (12,784.4 simulated seconds). The format 2 to 3 migration kept the world ID and timeline. The paused restore matched all 17 living animals and their plans. The service resumed at 5×. The cutover wrote `ApplicationUpgraded`, `ContentIntroduced` and `SaveMigrated` as events 225–227. The matched rollback pair is at `artifacts/forever/upgrade-behavior-20261209T131540127Z/before/`.

| Parameter | Species A | Species B |
| --- | ---: | ---: |
| Rest weight | 55 | 45 |
| Wander weight | 35 | 10 |
| Socialize weight | 10 | 45 |
| Rest duration (s) | 60–180 | 90–240 |
| Wander distance (m) | 2–7 | 1–4 |
| Socialize duration (s) | 60–180 | 120–360 |
| Maximum social neighbors | 2 | 4 |
| Maximum social distance (m) | 8 | 12 |
| Desired social proximity (m) | 3 | 2 |

Existing animals with running or queued food plans begin with the Forage intention. Other animals gain an intention at their next applicable decision. Existing plan requests, progress and food reservations carry across the migration, along with the rebalanced ecology. The viewer separates behavior from activity and highlights the last social observation only for the selected animal.

## Save and recovery

The running service writes `world.json` every 60 wall-clock seconds, on manual save, and during controlled shutdown. Each write captures one serialized simulation boundary. The application appends and flushes history through that boundary, then writes and flushes a temporary checkpoint file before atomically replacing the primary. `world.json.bak.1` and `world.json.bak.2` retain the two preceding saves. The `.world.lock` file is used for exclusive access while the service owns the directory. Copy or replace world files while their service is stopped. Keep separate release backups for upgrades.

The versioned typed JSON includes the world identity and metadata, application version, tick and simulated time, world and species configuration, entity IDs and allocation state, living entities and individual state, both RNGs, schedules, active and queued plans with movement modes, reserved meals, animal intentions and social observations, totals, the metrics sampling schedule and a durable history cursor. An active meal already owns the unit deducted from its source. Restore reinstates that reservation without taking another unit or feeding the animal. An orderly stop preserves the running or paused intent and playback speed. An unexpected stop can lose progress since the latest successful save.

Automatic restore requires a readable and compatible primary save. For diagnosis, use the deployed binary with `--World:Operation=validate --World:DataDirectory=<directory>`. Validation reads an existing save and restores it in memory. An invalid primary blocks startup. To recover, preserve the original data directory, validate a copy of the selected backup as `world.json` alongside the history directory with the corresponding binary, and restore it with owner authorization. Keep the current history files when rolling back a checkpoint so the new branch can identify the abandoned segment. A save from an older time will rewind the world to that boundary.

## History and metrics

The `data/history/` directory holds one append-only JSON Lines file and one parent descriptor per timeline. Each metrics or event record carries `schemaVersion`, `worldId`, `timelineId`, `sequence`, `tick`, `simulatedSeconds`, `atUtc`, `category`, `type` and a structured `payload`. `description` is optional. The world snapshot holds its cursor and current aggregate state. The journal stores previous samples and significant changes separately.

- **Periodic metrics.** The first sample is at creation. The initialization default is 60 simulated seconds and the current Forever World interval is 600. Set `World:MetricsIntervalSeconds` at initialization, upgrade preparation or startup to a value from 1 to 86,400 simulated seconds. The configured interval persists with the checkpoint, and a startup override records the change. The `WorldMetrics` payload contains stable metric IDs, dimensions and values. It includes `population.living`, `population.natural_births`, `population.spawned`, `population.deaths`, `food.available`, `animal.average_satiety`, `animal.average_age_seconds` and `entity.count`. Population totals include species dimensions, deaths also include cause totals, and food and entity counts use food and entity types. Satiety and age averages use living animals and omit empty groups. Since save format 3, per-species metrics include `animal.behavior.resting`, `animal.behavior.wandering`, `animal.behavior.socializing`, `animal.behavior.foraging` and `animal.activity.eating`. Eating is counted from the running consumption activity and can overlap with Forage. Older journal samples retain the metrics recorded when they were written.
- **Significant world events.** Creation, introduction of content, species falling to zero or returning at a tick boundary, configuration, playback changes, upgrades, migrations and timeline forks use structured event types.
- **Lifecycle records.** Routine births, deaths and artificial spawns use the lifecycle category and contribute to cumulative metrics. The deceased registry follows the visible timeline.
- **Runtime diagnostics.** The viewer's 720 rolling chart samples, 200 recent simulation messages and 1,000 recent dead-animal snapshots are bounded in memory and start fresh after a restart. Individual diagnostic windows and death biographies have their own persistence.

For retrieval, `GET /api/history` returns `timelineId`, `records` and `nextCursor`. Use `category=event`, `category=metric` or `category=lifecycle` to select a stream, and inclusive `from` and `to` simulated seconds to restrict the range. `limit` accepts 1–1,000 and defaults to 200. Pass `after=<timelineId>:<sequence>` from the last nonempty response to continue. Keep a cursor per filter. An empty page has a null next cursor, so keep the previous one for subsequent polling. Sample queries:

~~~text
/api/history?category=metric&from=600&to=3600&limit=100
/api/history?category=event&after=00000000-0000-0000-0000-000000000001:42
~~~

History is visible after a successful journal append, normally on the next save. A normal restart continues the same timeline. If a restored snapshot predates its journal tail, the application creates a new timeline with the saved cursor as its fork point. The API returns the ancestor prefix and the active branch. A cursor that points into an abandoned suffix returns HTTP 409 with the current timeline and head, so a consumer can re-query the active history. The abandoned records remain on disk. A missing or unreadable required history prefix blocks startup. A sustained write failure bounds the pending queue and records a `HistoryGap` when it can write again. Long-term journals grow with sampled history and are backed up with world data.

## AI World Historian

Open the [Chronicle](http://127.0.0.1:5272/chronicle/) from the detailed viewer. Reporting periods begin at simulated Day 1, 00:00 and use the world's configured day length. Their exclusive end must be reached by a successfully saved checkpoint. Pauses and playback speed have no effect on interval boundaries. UTC timestamps on a report describe the available journal observations and generation time. The exact wall time of a boundary is unavailable when the journal has no record there.

| Level | Simulated interval | Lower reports | Model | Output token limit |
| --- | --- | --- | --- | --- |
| Period | 6 hours | None | gpt-6-luna | 2,400 |
| Daily | 1 day | Four period reports | gpt-6-luna | 4,800 |
| Weekly | 7 days | Seven daily reports | gpt-6-luna | 6,000 |
| Monthly | 30 days | Complete weeks and daily reports at the edges | gpt-6-luna | 7,500 |

All levels enable metrics and events and default to Swedish with reasoning effort `none`. A report waits for its required sources. Monthly uses complete, non-overlapping weekly intervals inside the month and daily reports at the edges. Chronicle lists missing, failed, disabled and outdated dependencies. A whole required interval with no saved journal observations is recorded as unavailable and can be passed over. That gap is carried into higher reports.

Each level independently aggregates its complete journal range. Counter deltas describe their observed sample boundaries. Samples at an exact end can close a counter interval. Missing dimensions, history gaps, sampling intervals and resets are disclosed in the evidence. Each selected source contributes its structured narrative when it fits. The request keeps at least an excerpt and the exact source revision within the configured input limit, or fails locally if required inputs cannot fit.

Reports include population turnover, daylight summaries, configuration and instrumentation boundaries, and compact recorded death cohorts and lifecycle examples. Measurements from older periods keep their original definitions and coverage. Within a period that crosses a definition change, the evidence lists the boundary for comparison. An immediately preceding report of the same level can supply up to 6,000 characters of background when available and within the request budget. Its revision is tracked separately from required sources. Hypotheses must state their supporting evidence, plausible mechanisms and missing information.

### Credentials and configuration

Create the **ProjectSim** project and a dedicated historian API key in the OpenAI Platform. In the Windows account that runs Forever World, run this from ProjectSim and enter the key at the masked prompt.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\projectsim-openai-key.ps1 -Action Provision
~~~

The script uses BQ's owner-only DPAPI CLIXML convention at `%LOCALAPPDATA%\BQ\OpenAI\ProjectSim.clixml`. It accepts `Validate` and `Rotate` as well. Forever World detects a provisioned key on a subsequent worker poll. Chronicle shows when the credential is missing, unreadable or malformed. For a malformed credential, run the provisioning command with `-Action Rotate` and paste the full key using the terminal Paste command. The historian uses only the dedicated key. The direct Responses requests disable response storage and carry their own instructions, structured output schema and evidence.

`Historian` in the published `appsettings.json` sets the operating defaults. Each level supports `Enabled`, `IntervalWorldHours`, `Model`, `ReasoningEffort`, `Instructions`, `MaxOutputTokens`, `IncludeMetrics` and `IncludeEvents`. Intervals must increase by level. The daily interval must be a multiple of the period interval, and weekly and monthly must be multiples of daily. The hierarchy determines required sources. The worker reads these settings at startup. Applying changes to Forever World requires an owner-approved restart. The published instructions request at most five daily, seven weekly or nine monthly observations across all sections, including hypotheses. Disabling a level pauses its generation, so higher reports need an existing usable source or an unavailable journal span there. Use an empty `ReasoningEffort` for models that do not accept this option. `Language` applies to all reports. Existing report revisions retain their original content and settings.

The default request controls allow one in-flight request, a 90-second timeout, at least 60 seconds between starts, a 5-minute retry delay, three attempts per report and up to 80 requests per UTC day. The worker polls every 15 seconds. `BackfillLimit` defaults to four requests per batch. `MaxInputCharacters` limits each request to 1,000,000 characters of evidence and source material by default. If the facts alone exceed the limit, shortening source narratives cannot help. This fails locally before an API request. An output-token failure occurs after submission and counts toward the daily request cap. Chronicle estimates aggregate USD cost only when metered usage and configured model pricing are available. `Historian:Pricing:<model>` accepts `InputPerMillion` and `OutputPerMillion` in USD.

### Backfill, storage and recovery

On first activation for a timeline and level interval, automatic scheduling starts from the latest completed period and remembers where to continue. It can pick up earlier available prerequisites of a scheduled period. An exhausted source retry needs a manual retry, and independent ready periods continue. After correcting the cause, retry each failed interval with Chronicle or POST its level and start in simulated seconds to `/api/chronicle/generate`. The worker automatically picks up scheduled reports once their dependencies are ready. Manual generation and backfill use the same dependency checks. **Preview batch** shows the ready requests in the proposed batch and the missing report count. Obtain owner approval before a substantial backfill. The preview incurs no API usage.

Chronicle lists existing reports with missing or outdated source revisions. Once the dependencies are ready, **Regenerate affected report** queues a new revision. Regeneration is explicit. The report keeps its period ID and all prior revisions. Every source reference identifies its exact revision, and readers can open that revision from the parent report. Report retries and queued work resume after a restart.

Reports live under `artifacts/forever/data/chronicle/<world ID>/<timeline ID>/<report ID>.json`, with IDs in compact GUID form for the world and timeline directories. The original file is revision 1. Later revisions use `<report ID>.r2.json` and so on. `scheduler.json` inside the world directory holds scheduling, retry and usage state. Back up the entire chronicle along with the journal. A fork starts a separate report archive. Its factual history follows the active journal lineage up to the fork and along the new branch. Prior timeline reports remain on disk. A process failure after sending a request but before saving its result can consume an additional request on retry. The per-day cap counts reserved attempts before sending them.

Historian releases with an unchanged world format use `prepare-upgrade` with the prior version and the existing [deliberate upgrade procedure](#deliberate-upgrade-and-rollback). Include the Chronicle browser check in paused validation.

## Explicit publication and initialization

From `D:\SC\BQ`, enter `ProjectSim` to publish a candidate. Use a fresh release label for each published application. The label is the version shown in the viewer and written into saves.

~~~powershell
Set-Location ProjectSim
$release = '1.0.0-forever.4'
$candidate = "artifacts/forever/releases/$release"
dotnet publish src/ProjectSim.Web -c Release -o $candidate -p:InformationalVersion=$release -p:IncludeSourceRevisionInInformationalVersion=false
~~~

For the **first deployment only**, place the candidate contents in a new `artifacts/forever/app/` directory. From `ProjectSim`, initialize a new empty data directory explicitly and validate the resulting save.

~~~powershell
dotnet artifacts/forever/app/ProjectSim.Web.dll --World:Operation=initialize --World:DataDirectory=artifacts/forever/data
dotnet artifacts/forever/app/ProjectSim.Web.dll --World:Operation=validate --World:DataDirectory=artifacts/forever/data
Set-Location ..
.\bq.ps1 start projectsim-world
.\bq.ps1 status projectsim-world -Json
~~~

Use a separate data directory for disposable test worlds. Initialization refuses a directory that already contains world files. Release `1.0.0-forever.2` uses its original initialization preset, which starts with four Species A animals, three Species B animals and four food units per plant.

## Deliberate upgrade and rollback

1. Develop and verify the feature in ProjectSim Lab.
2. Obtain explicit owner authorization for the Forever World upgrade.
3. Pause Forever World and manually save. Confirm a successful save and record the world ID, tick and application version.
4. Stop `projectsim-world` through BQ.
5. Copy both `artifacts/forever/app/` and `artifacts/forever/data/` to a timestamped backup directory as a matched pair. Preserve the rollback pair independently of the working copy.
6. Publish the new application to a fresh release directory with a unique informational version.
7. Make a separate working copy of the backed-up data. Apply any required schema transformation through the explicit migration for that release. Preserve the world ID, meaningful state and prior application version. Keep the old binary and data paired.
8. Use the candidate to prepare the working copy for its new application version. This validates the restored state before recording the upgrade and any migration or content events, then writes a paused primary save. Validate it again against the new version and check the recorded identity and tick.
9. Set aside the existing deployment and data directories and place the candidate application and validated data in `artifacts/forever/app/` and `artifacts/forever/data/`. Carry forward the journal files for the same world, including any archived timeline segments.
10. Start `projectsim-world` through BQ. The prepared save starts paused.
11. Inspect identity, tick, application version, entities, plans and save status in the viewer.
12. Confirm the new configuration and significant history events written during upgrade preparation.
13. Resume at the pre-upgrade speed once the authorized paused checks pass.

From `ProjectSim`, for the format 3 to 4 expansion on a working copy:

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.3 --World:ExpandWorld=true
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

The explicit expansion accepts a format 3 save and writes a paused format 4 save. It records `ApplicationUpgraded`, `WorldExpanded`, `FoodProductionChanged`, `ContentIntroduced` and `SaveMigrated` on the existing timeline. Normal startup validates the published binary's own application version and save format. For a future already transformed copy, use `--World:Migration="description of the applied transformation"` to record the change. The archived release 1.0.0-forever.3 binary has the earlier format 2 to 3 behavior migration.

From `ProjectSim`, for the format 4 aquarium and metrics upgrade on a working copy:

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.4 --World:ReduceFoodProduction=true --World:MetricsIntervalSeconds=600
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

The explicit food adjustment accepts the expanded world's existing plant counts and production settings. Save format stays at 4. Preparation records `ApplicationUpgraded`, `FoodProductionChanged` and `ConfigurationChanged` on the existing timeline and writes a paused checkpoint.

## Predator upgrade

The predator release uses save format 5. Prepare a separate copy of the stopped, backed-up format 4 data with the published candidate. Follow the controlled upgrade sequence above, including the matched application and data backup and paused validation.

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.5 --World:IntroducePredators=true
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

Preparation preserves world identity, timeline, tick, simulated time, playback speed, the metrics interval and next sampling deadline. Existing animal physiology, individual variation, identities, positions, intentions, active and queued activities, reserved meals, plant placement, food stock, production deadlines, statistics and history carry across. Existing social parameters carry across. Each existing animal gains its species perception settings. Species A detects plant food at 10 m, same-species individuals at 8 m and predators at 9 m. Species B uses 12 m, 12 m and 7 m respectively.

The migration appends Species C and one enabled spawner at (56, 40), radius 4 m, minimum living population one, decision interval 30 simulated seconds. The new spawner receives a new entity identity and asynchronous scheduling. Preparation adds zero living predators. Its first ordinary spawn is recorded as `FirstSpeciesSpawned` with the animal and spawner identities. The persisted spawn counter keeps that first-spawn event unique across save and restore. Ordinary attacks and individual deaths contribute to metrics and runtime diagnostics.

Preparation records `ApplicationUpgraded`, `ContentIntroduced` and `SaveMigrated` at the preserved boundary and writes a paused format 5 primary save. Validate world identity, tick, existing entities, activities, resources and statistics against the pre-upgrade checkpoint. Confirm the new spawner has zero spawns and no living Species C before resuming at the prior speed. Normal startup requires the candidate application version and format 5. The archived prior binary remains paired with its format 4 backup for rollback.
For rollback, pause and stop the upgraded instance with authorization. Preserve its app and data as a pair for diagnosis. Restore the previous application and its matched pre-upgrade checkpoint together. Preserve journal files from before and after the upgrade, and keep the latest complete copy of each compatible append-only segment. If a future upgrade changes the journal schema, use its designated rollback copy and retain the other history separately. Validate with the restored binary and start through BQ. Inspect the restored world while paused and resume after approval. Keep the only copy of each world save away from any incompatible binary.
