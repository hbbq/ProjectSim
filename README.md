# ProjectSim

ProjectSim is a small .NET simulation sandbox. The same viewer and command-line runner support **Experiment 001 · Apple World**, a foraging and decision-timing demonstration, and **Experiment 002 · Population Dynamics**, an ecosystem with renewable food, water, reproduction, limited perception and predation. Both share the animal controller for searching for food, resting, wandering, socializing, hunting, scavenging and fleeing.

## Environments

[ProjectSim Lab](http://127.0.0.1:5271) runs resettable experiments through BQ service `projectsim`. [Forever World](http://127.0.0.1:5272) is a persistent deployed world running through `projectsim-world`. It shares the viewer and simulation code with Lab and uses a separate published binary and save directory. Forever World resumes at its saved playback speed and uses Asynchronous decisions for every actor. Its 96 × 72 m world has 28 apple trees, 20 berry bushes, seven natural water sources, eight burrows, four species with population spawners, 18 wood trees, 12 stone deposits, and shared food and material storage at First Settlement. See the [Forever World operations guide](docs/forever-world.md) for initialization, saving, deployment, migration and rollback.

Choose **Ecological Recovery** in Lab to try sprint endurance, local burrow discovery, distributed animal spawns and cooperative well construction. In this preset and Forever .21, new sowings yield 48 vegetables. The [release notes](docs/forever-world.md#ecological-recovery-and-agricultural-expansion) document the preserved crops and spawner deadlines. The [14-day World Review](http://127.0.0.1:5272/api/export/review?range=recovery) compares the observation window with the previous fortnight.

## Markdown exports

Open **World Review** in the [detailed viewer](http://127.0.0.1:5272/) for a Swedish UTF-8 review of the last seven simulated days. Select sections, another interval or detailed records as needed. Custom bounds are seconds since creation, inclusive at the start and exclusive at the end. The snapshot and living biographies always describe the current world. **Since previous review** starts at the last downloaded review’s end in this browser on this timeline. **Preview size** prepares the exact file for download. Change a filter to refresh it.

In [Chronicle](http://127.0.0.1:5272/chronicle/), download a specific revision or use **Export archive** for all levels or the selected level, optionally filtered by overlapping periods. Archive exports include full reports at their latest revision. Reviews prefer complete higher-level reports inside the interval and fill gaps with smaller reports. Both tools read existing evidence without sending prompts or scheduling reports.

## Aquarium Mode

Open [Forever World Aquarium](http://127.0.0.1:5272/aquarium/) or [Lab Aquarium](http://127.0.0.1:5271/aquarium/) for a read-only display. The aspect-fitted meadow shows animals, humans, water sources, spawners, inventories on the ground, construction sites and shelters. Resource entities show available quantities and shelter occupants remain visible at their entrance. The display includes world age, playback status and speed, population and food totals, and fullscreen. Thought bubbles identify foraging, searching, water seeking, scavenging, hunting, fleeing, resting, gathering and hauling food. They can be turned off from the top bar.

Both viewers share original local sprites and client-side position interpolation. Use the detailed viewer to inspect entities, activities, charts and history. Forever World's apple trees produce at intervals of 256 ± 43 simulated seconds and its berry bushes at 245 ± 37 simulated seconds. Persistent metrics are sampled every 600 simulated seconds.

## Forever World Chronicle

The [Chronicle](http://127.0.0.1:5272/chronicle/) presents Swedish reports, factual statistics and significant journal events for completed simulated periods. Its historian works from saved history and shows its schedule, missing periods, backfill preview and API usage. It uses a dedicated OpenAI key in the Windows BQ credential store. See [historian operations](docs/forever-world.md#ai-world-historian) for configuration and provisioning.

## Individual histories

Select an animal or its carcass in the detailed viewer and open **Individual history**. The biography shows origin, family links, distance traveled, time in each intention and activity, physiological needs, food, drinks, hunting and resource handling. Search the historical registry by name, stable ID, species or death cause to find deceased individuals and their final state and recent diagnostics.

Forever World preserves the registry across restarts. Lives already in progress at the observability upgrade show measurements since the upgrade boundary. Lab keeps the registry for the current run. See the [metric definitions and retention settings](docs/forever-world.md#individual-observability).

## The first humans

Humans carry up to ten units of food, material and tools. They aim to keep three units of food for themselves and sometimes deliver surplus food to shared storage. Gathering takes three simulated seconds, and a carried meal uses the food's normal duration, energy and hydration. Humans know the location of their designated storage and discover food and water through local perception. They remember locally observed resources and assess Species C at 15 m for awareness, 6 m for avoidance and 2 m for escape. They can recover useful drops and combine seed holdings through the shared store. On death, the carcass and any carried resources remain at the death site.

Select **The First Humans** in Lab to watch three humans arrive through the asynchronous spawner. Their home is **First Settlement**, centered on the shared storage at (82, 55). Select the settlement to see its storage and inhabitants. Human inspection includes home distance, time away and active return plans.

Both viewers show the simulated day and time. Lighting changes gradually around dawn and dusk. Humans are more inclined to return home at dusk and rest at night, while urgent needs and fleeing can interrupt a trip home.

## The first builders

Select **The First Builders** in Lab to watch named humans gather wood and stone and build shelters through ordinary activities. First Settlement shares a separate 100-unit material store. Humans protect their food reserve and take on production errands during dawn and daylight. A stone axe costs two wood and two stone and halves wood gathering time.

Select a construction site to inspect required and delivered materials and cumulative work. A completed shelter has room for two inhabitants and halves basal energy and water use during shelter rest. The detailed viewer and Aquarium distinguish construction sites from shelters and show occupants beside the entrance. Chronicle records the first tool, project and completed building.

## The first farmers

Select **The First Farmers** in Lab to watch inhabitants gather wild seeds, prepare plots, sow and harvest. A crop takes two simulated days to mature. Each planting takes two seeds and yields twelve root vegetables and four seeds. Root vegetables go into shared food storage, and seeds go into shared material storage.

Select a farm plot in the detailed viewer to inspect its settlement, state, time to maturity and available harvest. Aquarium Mode shows the same plots with growth-stage sprites.

## Start Lab with BQ

Requires the .NET 10 SDK. From the shared workspace:

~~~powershell
Set-Location D:\SC\BQ
dotnet build .\ProjectSim\ProjectSim.sln
.\bq.ps1 restart projectsim
.\bq.ps1 status projectsim -Json
~~~

Open [ProjectSim Lab](http://127.0.0.1:5271). It starts paused on **Population Dynamics → Mixed food sources**. If the running process locks build output, use BQ to stop ProjectSim, build, and restart it.

## Explore the experiments

1. Choose an **Experiment** and **Preset** under **Experiment setup**. Expand the world, species or food-source groups to edit parameters. Use **Apply configuration & reset** to create the edited world. **Reset world** recreates the active configuration.
2. Select **Start** or **Single step**. Speed is simulated seconds per wall-clock second. At 20×, about 20 simulated seconds elapse per real second when computation permits. Tick duration is a separate setting.
3. Click an entity on the map or choose one in the inspector. Animals show behavioral intention and physical activity alongside age, satiety, hydration, reproduction and decision timing. A moving animal shows its movement mode and effective speed. Inspect a socializing animal to see its neighbors, their center and the desired proximity on the map. New carcasses show the original animal's identity, species and cause of death.
4. Follow the five charts for living populations, cumulative births and deaths, deaths by cause, available food and average satiety of living animals. Hover over a chart for sample values.

| Population Dynamics preset | What to explore |
| --- | --- |
| The First Builders | Autonomous material gathering, crafting and shelter construction |
| The First Farmers | Wild seed gathering, cultivation and reusable farm plots |
| Ecological Recovery | Asynchronous endurance, refuge, distributed spawners, expanded cultivation and wells |
| Abundant ecosystem | Rapid growth and later food pressure |
| Limited ecosystem | Slow food renewal and starvation |
| Apple competition | Two species seeking the same apples |
| Mixed food sources | Berry access for Species B |
| Seasonal preparation | Slow production with larger energy reserves |
| Predators and perception | Local search, pursuit, escape and scavenging |

Species A moves faster and reaches reproductive age sooner. It has higher energy costs, lower reserves and a shorter lifespan. Species B lives longer, can consume berries as well as apples, and reproduces more slowly. **Individual variation** varies speed, basal consumption and lifespan by the configured fraction. Set it to zero to disable variation.

Apple World includes Asynchronous, Scheduled and Synchronous demonstration presets. Try them at 1× to see how artificial wall-clock computation delays affect decision application, pausing and single-stepping. Ordinary foraging controllers respond immediately.

Animals lose hydration over simulated time and during movement. Finished meals supply some water. Thirsty animals can seek detected water, search for it, or drink at an unlimited source. A completed eight-second drink supplies up to 100 hydration. When both hunger and thirst are active, the lower fraction of reserve relative to its need threshold takes priority. Predators can interrupt prey meals and drinks by triggering an escape.

Animals search for food or water in successive 8–16 m Forage legs, retaining each destination and varying the next heading by up to 30 degrees. A detected resource can interrupt the search. Immediate danger can interrupt meals and trigger an escape that continues past the detection boundary. Critical hunger or thirst allows an earlier return to survival tasks once immediate danger clears. Species A aims for 18 m of clearance and flees for at least 10 simulated seconds. Species B aims for 14 m and flees for at least 15 simulated seconds. New escapes vary up to 30 degrees around the direction away from threats. World bounds can limit the achievable clearance.

Species C takes opportunities to scavenge detected carcasses below 210 satiety. Active food seeking and hunting begin below 150, and spontaneous Wander gains weight below 230. A spontaneous excursion spans 3–6 Wander legs of 10–25 m each where space permits. Hunger and visible carcasses can interrupt an excursion at normal decision opportunities.

Expand a species’ **Spontaneous behavior** settings in Lab to edit weights, timing, distances, flee and search angles, social limits and any configured excursion. The species summary reports current intentions and active meals. **Movement modes** sets speed and energy cost per meter. **Perception**, **Hunting** and **Carcasses** expose detection distances, scavenging and wandering thresholds, attack parameters and meat availability. Attacks resolve in range at activity start and alternate with two simulated seconds of recovery.

## Run headlessly

From `D:/SC/BQ/ProjectSim`:

~~~powershell
dotnet run --project src/ProjectSim.Cli -- --preset "Mixed food sources" --ticks 3000 --output artifacts/mixed-result.json
dotnet run --project src/ProjectSim.Cli -- --config experiments/custom-ecosystem.json --ticks 3000
dotnet run --project src/ProjectSim.Cli -- --help
~~~

The CLI uses the same typed configuration and simulation as the viewer. JSON uses camelCase names and string enum values. The [sample configuration](experiments/custom-ecosystem.json) sets explicit positions and species parameters. Configurations can also be taken from the `config` property in CLI output or the viewer API. Use Scheduled or Synchronous mode for deterministic runs.

See [architecture and tick ordering](docs/architecture.md), [verification commands](docs/verification.md) and [measured experiment results](docs/experiment-results.md).
