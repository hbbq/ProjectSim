# Experiment 001: activities and decisions

Representative runs on 2026-12-09 used seed **42**, **0.1 simulated seconds per tick**, **2,000 ticks / 200 simulated seconds**, Synchronous immediate foraging decisions, a 2-second periodic decision interval and 2-second eating duration. These replace the earlier one-action-per-tick results.

| Configuration | Living / dead | Available apples | Final satiety in actor ID order | Completed meals per animal |
| --- | --- | --- | --- | --- |
| [Abundant](../experiments/abundant.json) | 3 / 0 | 78 | 94.56, 93.72, 94.12 | 5, 5, 5 |
| [Starvation](../experiments/starvation.json) | 0 / 3 | 0 | 0, 0, 0 | 0, 0, 0 |
| [Competition](../experiments/competition.json) | 3 / 0 | 2 | 85.52, 85.96, 85.88 | 18, 18, 18 |

Abundant food sustains all three animals. In Starvation, the first production deadline is 400 seconds, after the animals exhaust their initial 70 energy; none survive to the end of the run.

Competition uses **one tree**, initially **one apple**, capacity **two**, ongoing production every **3 +/- 0.5 simulated seconds**, and 12 energy per apple. Three animals share this limited ongoing supply. All three repeatedly reserve/eat food and survive; each completes 18 meals. This demonstrates recovery and continuing foraging under limited shared availability, alongside the focused final-apple contention test. These examples do not establish viability for every seed/configuration.

The abundant actors requested 118, 118 and 119 decisions over 2,000 ticks: movement and eating no longer require a new decision every tick. Completion-triggered reconsideration can occur sooner than the ordinary periodic interval. Meals were counted from positive satiety transitions in retained history; displayed energy values are rounded to two decimals.

The three demonstration presets use artificial wall-clock delays to expose policy differences. Asynchronous playback advances during pending work; Scheduled late results hold at their designated simulated boundary; Synchronous requests hold at the request boundary. No LLM is involved.

## Verification record

- `dotnet build ProjectSim.sln`: passed, zero warnings/errors.
- Focused C# harness: **16/16 passed**, including controlled concurrent requests, fractional Scheduled boundaries, stale results, activity cleanup and deterministic-mode trajectories.
- Browser workflow: all three policies and ordinary controls/configuration/inspection passed in Playwright/Edge against the **shared BQ-managed instance**. An initial configuration-submit defect was corrected before the successful run.
- The three headless runs above completed successfully; inspect configuration, final entities, history and recent events in `artifacts/*-result.json`.

Final HTTP controls/reset/validation checks and the six-group Playwright workflow passed. Screenshots were inspected. The shared BQ manager reports ProjectSim managed, running and ready; the world is left on Abundant, paused at tick zero with speed 1x. There is no exhaustive timing matrix or persistence/replay implementation.
