# ProjectSim

ProjectSim is a small .NET simulation sandbox. The same viewer and command-line runner support **Experiment 001 · Apple World**, a foraging and decision-timing demonstration, and **Experiment 002 · Population Dynamics**, an ecosystem with renewable food, water, reproduction, limited perception and predation. Both share the animal controller for searching for food, resting, wandering, socializing, hunting, scavenging and fleeing.

## Environments

[ProjectSim Lab](http://127.0.0.1:5271) runs resettable experiments through BQ service `projectsim`. [Forever World](http://127.0.0.1:5272) is a persistent deployed world running through `projectsim-world`. It shares the viewer and simulation code with Lab and uses a separate published binary and save directory. Forever World resumes at its saved playback speed and uses Asynchronous decisions for every actor. Its 64 × 48 m world has 16 apple trees, 12 berry bushes, four water sources and three species with population spawners. The deployed ecology spaces meals by minutes and lifespans by days. See the [Forever World operations guide](docs/forever-world.md) for initialization, saving, deployment, migration and rollback.

## Aquarium Mode

Open [Forever World Aquarium](http://127.0.0.1:5272/aquarium/) or [Lab Aquarium](http://127.0.0.1:5271/aquarium/) for a read-only display. The aspect-fitted meadow shows living animals, water sources, spawners and the exact available count on each plant and carcass, including zero. The display includes world age, playback status and speed, population and food totals, and fullscreen. Thought bubbles identify foraging, searching, water seeking, scavenging, hunting, fleeing and resting. They can be turned off from the top bar.

Both viewers share original local sprites and client-side position interpolation. Use the detailed viewer to inspect entities, activities, charts and history. Forever World's 16 apple trees produce at intervals of 256 ± 43 simulated seconds and its 12 berry bushes at 245 ± 37 simulated seconds. Persistent metrics are sampled every 600 simulated seconds.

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
| Abundant ecosystem | Rapid growth and later food pressure |
| Limited ecosystem | Slow food renewal and starvation |
| Apple competition | Two species seeking the same apples |
| Mixed food sources | Berry access for Species B |
| Seasonal preparation | Slow production with larger energy reserves |
| Predators and perception | Local search, pursuit, escape and scavenging |

Species A moves faster and reaches reproductive age sooner. It has higher energy costs, lower reserves and a shorter lifespan. Species B lives longer, can consume berries as well as apples, and reproduces more slowly. **Individual variation** varies speed, basal consumption and lifespan by the configured fraction. Set it to zero to disable variation.

Apple World includes Asynchronous, Scheduled and Synchronous demonstration presets. Try them at 1× to see how artificial wall-clock computation delays affect decision application, pausing and single-stepping. Ordinary foraging controllers respond immediately.

Animals lose hydration over simulated time and during movement. Finished meals supply some water. Thirsty animals can seek detected water, search for it, or drink at an unlimited source. A completed eight-second drink supplies up to 100 hydration. When both hunger and thirst are active, the lower fraction of reserve relative to its need threshold takes priority. Predators can interrupt prey meals and drinks by triggering an escape.

Animals search for food or water in successive 8–16 m Forage legs, retaining each destination and varying the next heading by up to 30 degrees. A detected resource can interrupt the search. Detected predators can interrupt meals and trigger an escape that continues past the detection boundary. Species A aims for 18 m of clearance and flees for at least 10 simulated seconds. Species B aims for 14 m and flees for at least 15 simulated seconds. New escapes vary up to 30 degrees around the direction away from threats. World bounds can limit the achievable clearance.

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
