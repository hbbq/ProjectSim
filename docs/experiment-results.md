# Experiment 002 · Population Dynamics

All runs below started with six animals of each species. They used seed 42, Synchronous decisions and 3,000 ticks of 0.1 simulated seconds. Peaks are from samples taken every simulated second. The living population limit of 300 was never reached in these runs.

| Preset | Peak living | Final living A / B | Births A / B | Deaths A / B | Starvation / old age | Final apples / berries |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Abundant ecosystem | 252 | 63 / 189 | 356 / 186 | 299 / 3 | 273 / 29 | 4 / 3 |
| Limited ecosystem | 23 | 2 / 2 | 7 / 6 | 11 / 10 | 16 / 5 | 0 / 0 |
| Apple competition | 38 | 5 / 17 | 38 / 16 | 39 / 5 | 36 / 8 | 2 / 0 |
| Mixed food sources | 59 | 11 / 46 | 43 / 47 | 38 / 7 | 37 / 8 | 0 / 1 |
| Seasonal preparation | 29 | 0 / 10 | 11 / 11 | 17 / 7 | 14 / 10 | 0 / 1 |
| Mixed food sources, B eats apples only | 34 | 7 / 20 | 30 / 21 | 29 / 7 | 29 / 7 | 1 / 60 |

Both species reproduced in the abundant ecosystem. Starvation accounted for 273 of the 302 deaths. Limited food sustained four animals by 300 seconds, after a peak of 23. Natural deaths occurred in every run.

Apple competition uses four trees and no bushes. Both species competed for apples. Species B grew while Species A declined. Mixed food sources adds five bushes. In the paired mixed run, the only configuration change was Species B's compatible food list. With berry access, Species B finished with 46 animals versus 20 with an apple-only diet. Species A finished with 11 versus 7. When Species B ate only apples, all 60 units of berry capacity were full at the end. This is one seed and a 300-second window. Seasonal preparation uses slow food renewal and larger reserves throughout.

To reproduce the table, run each preset for 3,000 ticks with the CLI. For the paired run, save the mixed result's `config` as a separate JSON file, set `species[1].compatibleFoodTypes` to `["Apple"]`, and pass it with `--config`.

## Verification record

- Solution build passed with zero warnings and errors. The BQ-managed viewer held a DLL lock and was stopped for the rebuild.
- The C# harness passed 24/24 checks, including two foragers competing for the last apple, retargeting to a closer source and preserving a meal when a delayed decision arrives. The cap was verified by configured contention at the limit.
- Five preset runs, the paired diet run and the example JSON configuration ran successfully.
- Playwright in Microsoft Edge passed against the BQ-managed instance. The HTTP smoke check passed playback, pause, single-step, reset replay and invalid config handling.
- BQ reported ProjectSim managed and ready. The viewer was left on Mixed food sources at tick zero, paused at 1×.

## Forever World foundation verification

A disposable BQ-managed instance of release `1.0.0-forever.2` ran at 75×. At 3,210.4 simulated seconds it had recorded 352 natural births, four spawns, 202 starvation deaths and 145 old-age deaths. Sixteen living animals remained. Species A triggered replenishment during this run. A separate disposable population drop verified that the Species B spawner reintroduced its species and that both transitions appeared as structured journal events.

- The solution built with zero warnings and errors. The C# harness passed all 29 checks, including active movement and meal restoration, both RNGs, spawn revalidation and nonblocking controller timeouts.
- Browser checks passed against Lab and the disposable Forever viewer. The Forever check exercised map spawners, save controls, timeline identity and event and metric cursor retrieval.
- BQ checks confirmed independent process ownership during the Lab rebuild, controlled-stop saves, paused and running restore, autosave rotation and refusal to recreate missing or invalid saves. The deployed binary hash stayed unchanged across lifecycle operations.
- The history-enabled build retained explicit metrics by simulated-time range and cursor across a normal restart. Restoring an older checkpoint forked the timeline, kept the inherited prefix and returned HTTP 409 for an abandoned cursor. Upgrade preparation on a disposable copy preserved prior journal records, added upgrade and migration events and saved a paused checkpoint.

See the [Forever World operations guide](forever-world.md) for the initial world configuration and procedures.
