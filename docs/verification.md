# Verification

Run the complete deterministic and headless checks:

```powershell
./scripts/verify.ps1
```

This builds the solution, executes the dependency-free C# test harness and runs each checked-in experiment for 2,000 ticks. Change duration with `-Ticks`. Each experiment writes an inspectable JSON snapshot, recent history and events to `artifacts/`. Tests and commands return a nonzero exit code on failure.

For browser checks, start the web host in another terminal, then run:

```powershell
npm ci --ignore-scripts
npm run test:browser
```

The browser suite uses Playwright with the installed Microsoft Edge channel; it requires Node 22+ and Edge. No browser binary download is needed. Set `PROJECTSIM_URL` to test a different local host URL. It changes the test server's world and resets to the abundant preset when complete. Use a disposable local session. Screenshots are saved under `artifacts/`.

The HTTP-only integration checks can also be run with `./scripts/api-smoke.ps1` against the running host.

The web host provides `GET /api/state`, `GET /api/presets`, `POST /api/control` (`command`: `start`, `pause`, `step`, `speed`; optional numeric `speed` from 0.1 to 100), and `POST /api/reset` (a configuration object). Reset and step pause. All commands are synchronized with the worker and snapshots. Invalid parameters return HTTP 400 without replacing the world.

The C# checks cover seeded replay, production scheduling/capacity, energy use/recovery, range and compatibility, simultaneous competition, lifecycle, boundaries and session controls. Browser checks cover rendered world and inspection, transport controls, parameter editing and reset, speed, historical charts and page errors. See the [experiment report](experiment-results.md) for measured outcomes and the final verification record.
