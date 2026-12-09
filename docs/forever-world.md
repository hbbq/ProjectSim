# Forever World operations

| Environment | BQ service | Viewer |
| --- | --- | --- |
| ProjectSim Lab | `projectsim` | [localhost:5271](http://127.0.0.1:5271) |
| Forever World | `projectsim-world` | [localhost:5272](http://127.0.0.1:5272) |

Both environments share the application source. Lab runs the development build and can be reset freely. Forever World runs `artifacts/forever/app/ProjectSim.Web.dll`. Its data lives in `artifacts/forever/data/`, outside the publish directory and the development build outputs. The shared BQ registry starts the published DLL directly. BQ never invokes a build, publication, initialization, upgrade or migration when starting it.

Run BQ commands from `D:\SC\BQ`. `status projectsim-world` checks readiness, and `show` and `hide` control the service console. Owner authorization is required for disruptive Forever World actions, including deployments, migrations, stops and restarts. On systems with restricted script execution, run BQ through `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\bq.ps1` with the same arguments.

## Deployed ecology

On 2026-12-09, Forever World was rebalanced at tick 52,964 (5,296.4 simulated seconds). The live checkpoint takes precedence over the original initialization preset. The world has seed 42, dimensions 32 × 24, 0.1-second ticks and a population limit of 60. Its four apple trees and three berry bushes each have capacity for 12 units.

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

## Save and recovery

The running service writes `world.json` every 60 wall-clock seconds, on manual save, and during controlled shutdown. Each write captures one serialized simulation boundary. The application appends and flushes history through that boundary, then writes and flushes a temporary checkpoint file before atomically replacing the primary. `world.json.bak.1` and `world.json.bak.2` retain the two preceding saves. The `.world.lock` file is used for exclusive access while the service owns the directory. Copy or replace world files while their service is stopped. Keep separate release backups for upgrades.

The versioned typed JSON includes the world identity and metadata, application version, tick and simulated time, world and species configuration, entity IDs and allocation state, living entities and individual state, both RNGs, schedules, active plans and reservations, totals, the metrics sampling schedule and a durable history cursor. An active meal already owns the unit deducted from its source. Restore reinstates that reservation without taking another unit or feeding the animal. An orderly stop preserves the running or paused intent and playback speed. An unexpected stop can lose progress since the latest successful save.

Automatic restore requires a readable and compatible primary save. For diagnosis, use the deployed binary with `--World:Operation=validate --World:DataDirectory=<directory>`. Validation reads an existing save and restores it in memory. An invalid primary blocks startup. To recover, preserve the original data directory, validate a copy of the selected backup as `world.json` alongside the history directory with the corresponding binary, and restore it with owner authorization. Keep the current history files when rolling back a checkpoint so the new branch can identify the abandoned segment. A save from an older time will rewind the world to that boundary.

## History and metrics

The `data/history/` directory holds one append-only JSON Lines file and one parent descriptor per timeline. Each metrics or event record carries `schemaVersion`, `worldId`, `timelineId`, `sequence`, `tick`, `simulatedSeconds`, `atUtc`, `category`, `type` and a structured `payload`. `description` is optional. The world snapshot holds its cursor and current aggregate state. The journal stores previous samples and significant changes separately.

- **Periodic metrics.** The first sample is at creation, then every 60 simulated seconds by default. Set `World:MetricsIntervalSeconds` at initialization or startup to a value from 1 to 86,400 simulated seconds. The configured interval persists with the checkpoint, and a startup override records the change. The `WorldMetrics` payload contains stable metric IDs, dimensions and values. It includes `population.living`, `population.natural_births`, `population.spawned`, `population.deaths`, `food.available`, `animal.average_satiety`, `animal.average_age_seconds` and `entity.count`. Population totals include species dimensions, deaths also include cause totals, and food and entity counts use food and entity types. Satiety and age averages use living animals and omit empty groups. Future domains can contribute through the web history layer.
- **Significant world events.** Creation, introduction of content, species falling to zero or returning at a tick boundary, configuration, playback changes, upgrades, migrations and timeline forks use structured event types. Routine births, deaths and spawns contribute to cumulative metrics.
- **Runtime diagnostics.** The viewer's 720 rolling chart samples, 200 recent simulation messages and 1,000 recent dead animals are bounded in memory and start fresh after a restart. High-frequency activity and decision messages stay in this category.

For retrieval, `GET /api/history` returns `timelineId`, `records` and `nextCursor`. Use `category=event` or `category=metric` to select a stream, and inclusive `from` and `to` simulated seconds to restrict the range. `limit` accepts 1–1,000 and defaults to 200. Pass `after=<timelineId>:<sequence>` from the last nonempty response to continue. Keep a cursor per filter. An empty page has a null next cursor, so keep the previous one for subsequent polling. Sample queries:

~~~text
/api/history?category=metric&from=600&to=3600&limit=100
/api/history?category=event&after=00000000-0000-0000-0000-000000000001:42
~~~

History is visible after a successful journal append, normally on the next save. A normal restart continues the same timeline. If a restored snapshot predates its journal tail, the application creates a new timeline with the saved cursor as its fork point. The API returns the ancestor prefix and the active branch. A cursor that points into an abandoned suffix returns HTTP 409 with the current timeline and head, so a consumer can re-query the active history. The abandoned records remain on disk. A missing or unreadable required history prefix blocks startup. A sustained write failure bounds the pending queue and records a `HistoryGap` when it can write again. Long-term journals grow with sampled history and are backed up with world data.

## Explicit publication and initialization

From `D:\SC\BQ`, enter `ProjectSim` to publish a candidate. Use a fresh release label for each published application. The label is the version shown in the viewer and written into saves.

~~~powershell
Set-Location ProjectSim
$release = '1.0.0-forever.2'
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
7. Make a separate working copy of the backed-up data. If the schema changes, apply a reviewed one-off migration to the copy and preserve the world ID, meaningful state and prior application version. Keep the old binary and data paired.
8. Use the candidate to prepare the working copy for its new application version. This validates the restored state before recording the upgrade and optional migration entry, then writes a paused primary save. Validate it again against the new version and check the recorded identity and tick.
9. Set aside the existing deployment and data directories and place the candidate application and validated data in `artifacts/forever/app/` and `artifacts/forever/data/`. Carry forward the journal files for the same world, including any archived timeline segments.
10. Start `projectsim-world` through BQ. The prepared save starts paused.
11. Inspect identity, tick, application version, entities, plans and save status in the viewer.
12. Introduce selected new content through its reviewed upgrade operation and record the change in world history.
13. Resume simulation after approval.

From `ProjectSim`, for an already migrated or format-compatible working copy:

~~~powershell
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=prepare-upgrade --World:DataDirectory=artifacts/forever/upgrade-copy --World:PreviousVersion=1.0.0-forever.2
dotnet "$candidate/ProjectSim.Web.dll" --World:Operation=validate --World:DataDirectory=artifacts/forever/upgrade-copy
~~~

Supply `--World:Migration="description of the applied transformation"` when preparing migrated data. The helper validates the candidate's current schema. A schema transformation is an explicit step on the copy. The deployed binary accepts its own application version and save format.

For rollback, pause and stop the upgraded instance with authorization. Preserve its app and data as a pair for diagnosis. Restore the previous application and its matched pre-upgrade checkpoint together. Preserve journal files from before and after the upgrade, and keep the latest complete copy of each compatible append-only segment. If a future upgrade changes the journal schema, use its designated rollback copy and retain the other history separately. Validate with the restored binary and start through BQ. Inspect the restored world while paused and resume after approval. Keep the only copy of each world save away from any incompatible binary.
