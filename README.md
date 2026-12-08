# ProjectSim

ProjectSim is a C#/.NET foundation for agent-based simulations. Its long-term scope includes ecosystems, evolution, economies, societies and games with rule-based, human or LLM controllers. **Experiment 001: Apple World** is the complete initial implementation: trees produce apples, animals forage, spend energy and may starve.

## Run

Requires the .NET 10 SDK. The application has no external .NET package dependencies or frontend build. Optional browser verification uses Playwright.

```powershell
dotnet build ProjectSim.sln
dotnet run --project tests/ProjectSim.Tests
dotnet run --project src/ProjectSim.Web
```

Open **http://127.0.0.1:5271**. The world starts paused. Use Start, Pause, Single step, speed, entity selection and the configuration editor. Applying parameters resets the world and history; the seed determines initial placement and production timing. Speed means **ticks per wall-clock second**; `tickSeconds` controls the duration of a simulated tick independently.

Headless execution uses the same simulation without a web server or real-time waits:

```powershell
dotnet run --project src/ProjectSim.Cli -- --preset Abundant --ticks 2000
dotnet run --project src/ProjectSim.Cli -- --config experiments/starvation.json --ticks 2000 --output result.json
./scripts/verify.ps1
```

The executable test harness returns nonzero on any failed check. It deliberately requires no NuGet test framework; use the command above rather than `dotnet test`. `verify.ps1` builds, runs tests and executes every checked-in experiment. Results are written to ignored `artifacts/`.

## Configure Apple World

Configuration is the ordinary typed `AppleWorldConfig` record. JSON files deserialize into that type; omitted properties use its defaults. The viewer exposes the same configuration. Invalid settings are rejected before replacing the current world. `experiments/` contains the six representative configurations; the viewer also provides presets.

| Parameters | Meaning |
| --- | --- |
| `seed`, `width`, `height`, `tickSeconds` | Seed, inclusive world bounds in meters, seconds per tick |
| `treeCount`, `animalCount` | Initial entity counts; defaults 10 and 3 |
| `initialApples`, `appleCapacity` | Initial apples per tree and maximum count |
| `productionIntervalTicks`, `productionVariationTicks` | Nominal interval plus inclusive uniform integer jitter; variation must be less than interval |
| `appleEnergy` | Immediate satiety recovery per picked apple |
| `animalSpeed` | Meters per simulated second |
| `initialSatiety`, `maxSatiety`, `hungerThreshold` | Initial energy, cap and threshold below which animals forage |
| `basalEnergyPerSecond`, `movementEnergyPerMeter` | Energy lost per second alive and additional energy per actual meter moved |
| `interactionRange` | Maximum picking distance, configurable from zero through one meter |
| `treeDistribution` | `Uniform`, `Clustered` (central 20% rectangle), or `Ring` (80% world span) |

Animals are identical initially. Animal positions are uniform; trees follow the selected distribution. When hungry, animals choose the nearest tree currently containing apples, breaking equal distances by entity ID. They move toward the tree, pick on a subsequent tick once in range, and reevaluate every tick. With no available apples they wait. Eating caps energy; excess is discarded. Apples are counts rather than entities.

See [architecture and execution](docs/architecture.md), [experiment results](docs/experiment-results.md), and [verification](docs/verification.md).
