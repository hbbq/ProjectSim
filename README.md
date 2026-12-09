# ProjectSim

ProjectSim is an experimental C#/.NET platform for agent-based simulations. Its longer-term interests include ecosystems, evolution, economies, societies and mixed rule-based, human or LLM actors. **Experiment 001: Apple World** is the current implementation. No LLM integration is included.

## Build and run through BQ

Requires the .NET 10 SDK. The application has no external .NET package dependencies or frontend build.

From the shared workspace:

```powershell
Set-Location D:\SC\BQ
dotnet build .\ProjectSim\ProjectSim.sln
.\bq.ps1 start projectsim
.\bq.ps1 status projectsim -Json
.\bq.ps1 show projectsim
```

Open **http://127.0.0.1:5271**. The world starts paused. Use the same shared manager for `stop`, `restart` and `hide`, for example `./bq.ps1 restart projectsim`. ProjectSim is registered directly in `D:/SC/BQ/bq.services.json`; there is no project-local manager or service registry. BQ does not build the application. If a build reports locked output, stop ProjectSim, build, then start it again.

Codex has standing authorization to stop, start and restart **ProjectSim only**, without asking. Losing the current in-memory experiment is acceptable. Leave the BQ-managed instance running and ready after successful work; do not start extra manual instances for routine verification.

## Experiment with decisions and activities

The viewer exposes tick duration, playback speed, decision interval, timing policy, scheduled latency, eating duration and the existing Apple World parameters. **Speed is simulated seconds per wall-clock second**: 1x is real time; 20x advances approximately twenty simulated seconds per wall second when computation permits. Tick duration is independent of playback speed.

Choose a starting scenario, then **Apply configuration & reset**. Presets include Abundant, Starvation, Competition and three delayed-decision demonstrations. Configuration edits always reset; **Reset world** recreates the currently applied configuration. Select an animal to inspect activity status, elapsed time/progress, target/destination, remaining plan, pending request, policy, scheduled application time and computation time. The status badge distinguishes Paused, Running and Waiting for decisions. Pause, reset and inspection remain available during decision waits. Single step may itself wait for a required decision, then advances exactly one tick and pauses.

Try these presets with playback at 1x:

| Preset | What to observe |
| --- | --- |
| Async demonstration | Three computations run concurrently with a 2-second wall delay. Simulated time and any existing activities continue. Results apply when ready at a later boundary. |
| Scheduled demonstration | Latency is 1 simulated second and computation delay is 3 wall seconds. The world reaches t=1, waits there, then applies results at t=1. Try making computation faster than the scheduled latency: early results are held. |
| Synchronous demonstration | The world waits at the request boundary (initially t=0) for concurrent computations, then resumes. |

Use a positive **Demo computation delay** to wrap the ordinary foraging controller in an artificial wall-clock delay. It introduces no new actor type. Reset during any demonstration to discard outstanding work. Only Scheduled and Synchronous modes promise reproducible semantic state for deterministic successful controllers; Asynchronous mode intentionally depends on computation timing.

Trees produce apples at seeded, variable intervals in **simulated seconds**. Animals use basal energy continuously while simulated time advances, move persistently, reserve an apple when eating starts and receive nutrition only after the configured eating duration. Death or interruption aborts eating and returns the apple if the tree has room. No inventory is involved.

## Configure and verify headlessly

From `D:/SC/BQ/ProjectSim`:

```powershell
dotnet run --project tests/ProjectSim.Tests
dotnet run --project src/ProjectSim.Cli -- --config experiments/abundant.json --ticks 2000 --output artifacts/result.json
./scripts/verify.ps1
npm ci --ignore-scripts
npm run test:browser
```

The CLI uses the same simulation without presentation or playback sleeps. It waits only when decision policy requires it. `--help` lists presets/options. Configuration is the ordinary typed `AppleWorldConfig` record; JSON uses camelCase names. Domain durations (`productionIntervalSeconds`, `productionVariationSeconds`, `eatingDurationSeconds`, `restDurationSeconds`, `waitDurationSeconds`, decision interval/latency) are simulated seconds. `demoDecisionDelaySeconds` and `decisionTimeoutWallSeconds` are explicitly wall-clock durations. Omitted fields use record defaults; invalid settings are rejected.

The dependency-free executable C# tests return nonzero on failure; use the command above rather than `dotnet test`. `verify.ps1` runs focused tests and three representative headless configurations. Browser checks use Playwright with installed Microsoft Edge against the BQ-managed instance; no browser download is needed. They change/reset that world's in-memory state.

See [architecture and extension examples](docs/architecture.md), [verification](docs/verification.md) and [experiment results](docs/experiment-results.md).
