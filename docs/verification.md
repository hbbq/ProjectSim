# Verification

Use proportionate semantic checks and a few practical experiments; this is an experimental project without backward compatibility requirements.

```powershell
# From D:/SC/BQ/ProjectSim
dotnet build ProjectSim.sln
dotnet run --project tests/ProjectSim.Tests
./scripts/verify.ps1
```

The executable C# harness uses no external test packages. It checks lifecycle effects once, persistent movement/energy, eating reservation/completion/refund, death/removal, plan transitions/failure, deterministic contention, independent decision intervals, all three timing policies, stale results after reset/replacement, faults/cancellation, deterministic modes, production, boundaries and pending single-step controls. Asynchronous gates use `TaskCompletionSource`; assertions concern simulated boundaries rather than narrow wall-clock deadlines.

`verify.ps1` builds, runs focused tests and executes Abundant, Starvation and Competition for 2,000 ticks (200 simulated seconds at their configured 0.1-second resolution). Results overwrite `artifacts/*-result.json`. Delayed demonstration presets are intentionally excluded from batch runs; their wall delays are for interactive exploration.

For the viewer, use **the shared BQ-managed instance**:

```powershell
# From D:/SC/BQ
./bq.ps1 start projectsim
./bq.ps1 status projectsim -Json
# From ProjectSim
npm ci --ignore-scripts
npm run test:browser
./scripts/api-smoke.ps1
```

Playwright uses installed Microsoft Edge and Node 22+, without downloading browsers. `PROJECTSIM_URL` can override the default loopback URL. Checks cover normal playback/inspection/configuration and all three delayed policies, including concurrent requests, scheduled late-result waiting, inspection/pause/reset while waiting, and a synchronous single step that waits then advances once. Screenshots overwrite `artifacts/viewer-activities.png` and `artifacts/viewer-decisions.png`. The browser suite resets the world to the abundant preset, paused at tick zero with speed 1x.

The API is `GET /api/state`, `GET /api/presets`, `POST /api/control` (`start`, `pause`, `step`, `speed`; optional multiplier 0.1..100), and `POST /api/reset` with typed configuration. `executionState`, `stepPending` and `isWaitingForDecisions` distinguish user pause from decision synchronization. Parameter edits/reset replace the world and invalidate pending work. Invalid configuration returns HTTP 400 without replacing it.

See [experiment results](experiment-results.md) for measured outcomes and the final verification record.
