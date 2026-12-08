# Experiment 001 results

Executed on 2026-12-08 with .NET SDK 10.0.401, .NET runtime 10.0.12, Windows x64. Each checked-in configuration used seed **42**, **2,000 ticks**, and **1 simulated second per tick**. These are controlled examples, not a statistical study.

| Configuration | Living / dead at tick 2000 | Apples | Final animal satiety (ID order) | Lowest recorded animal satiety |
| --- | --- | --- | --- | --- |
| [Abundant](../experiments/abundant.json) | 3 / 0 | 79 | 94.39, 93.54, 93.94 | 66.54 |
| [Starvation](../experiments/starvation.json) | 0 / 3 | 5 | 0, 0, 0 | 0 |
| [Clustered trees](../experiments/clustered.json) | 3 / 0 | 79 | 92.60, 93.80, 94.22 | 64.60 |
| [Ring of trees](../experiments/ring.json) | 3 / 0 | 79 | 94.20, 92.66, 94.40 | 64.66 |
| [Costly travel](../experiments/costly-travel.json) | 3 / 0 | 80 | 85.00, 94.00, 77.00 | 37.50 |
| [Fast travel](../experiments/fast-travel.json) | 3 / 0 | 78 | 94.85, 94.63, 94.75 | 68.63 |

The abundant world produces far more energy than three animals need, so trees tend toward capacity. In the starvation world, the first apple appears at tick 400, after all animals exhaust their initial 70 energy at tick 70. Food produced afterward remains unused.

Clustered and ring layouts change travel and feeding timing without threatening survival in these runs. At 0.5 m/s and 4 energy/m, costly travel produces a much deeper initial energy dip than abundant settings (2 m/s and 0.2 energy/m). Animals still reach food and survive. With 5 m/s and 0.05 energy/m, the lowest observed energy is higher. Once near productive trees, ongoing travel costs are small. These outcomes do not establish that every seed or configuration is viable.

Reproduce with `./scripts/verify.ps1`. The CLI exports configuration, final entities, recent events and the last 2,000 history samples to `artifacts/*-result.json`. At 2,000 ticks that history covers ticks 1 through 2000; initial state is available by running zero ticks. Numeric values in this table are rounded to two decimals.

## Verification record

- `dotnet build ProjectSim.sln`: passed, zero warnings and errors.
- `dotnet run --project tests/ProjectSim.Tests`: **16/16 passed**, including deterministic trajectories and simultaneous final-apple competition.
- `./scripts/verify.ps1`: passed; all six configurations completed 2,000 ticks with the outcomes above.
- `./scripts/api-smoke.ps1`: passed pause, step, start, speed, deterministic reset and invalid-configuration handling.
- `npm run test:browser`: passed in headless Microsoft Edge through Playwright. Verified map/counters/charts, entity inspection, start/pause/step, speed, parameter/seed edits, preset reset, starvation and death counters, desktop (1440 px) and narrow (900 px) rendering, and absence of uncaught browser exceptions. Screenshots were inspected and text encoding corrected before the final passing run.

The viewer was left on the abundant preset, paused at tick zero with speed 5 ticks/s. Browser checks reproduce this state on completion. Screenshots are generated at `artifacts/viewer-desktop.png` and `artifacts/viewer-narrow.png`.
