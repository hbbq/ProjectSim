# Verification

From `D:/SC/BQ/ProjectSim`:

~~~powershell
dotnet build ProjectSim.sln
dotnet run --project tests/ProjectSim.Tests
./scripts/verify.ps1
~~~

The dependency-free executable test harness covers timed activities and plans, compatible food selection, periodic foraging decisions, reservation and abort, starvation and natural death, pending-decision cleanup, newborn timing and identity, reproduction cost, the population limit, seeded contention, all three decision timing policies, seeded variation and sampled history.

The depletion scenario starts two foragers toward one apple. One takes it while the other is still moving. At the next decision the second forager stops and waits, then resumes foraging when the source replenishes. The harness also checks movement, wait and rest progress across retained decisions, retargeting to a newly available closer source, and a Scheduled replacement arriving during a meal.

`verify.ps1` builds, runs the harness and executes Abundant ecosystem, Limited ecosystem, Apple competition and Mixed food sources for 3,000 ticks each. It writes results to `artifacts/*-result.json`. Use `-Ticks` to change the run length.

Use the BQ-managed instance for viewer checks:

~~~powershell
# From D:/SC/BQ
./bq.ps1 restart projectsim
./bq.ps1 status projectsim -Json
# From ProjectSim
npm ci --ignore-scripts
npm run test:browser
./scripts/api-smoke.ps1
~~~

The Playwright check uses installed Microsoft Edge. It exercises both experiments, the map and historical graphs, source and animal inspection, births during accelerated playback, editable world/species/resource parameters, and pausing and resetting during a Scheduled decision wait. It writes `artifacts/viewer-population.png`. Both smoke scripts leave Mixed food sources paused at tick zero and 1×. Use `PROJECTSIM_URL` for the browser check or `-BaseUrl` for the API check to override the loopback address.

The API exposes `GET /api/state`, `GET /api/presets`, `POST /api/control` (start, pause, step and speed) and `POST /api/reset` (typed ecosystem config). An invalid config returns HTTP 400 and preserves the active world.

See the [experiment results](experiment-results.md) for the observed outcomes and verification record.
