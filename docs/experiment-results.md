# Experiment 002 · Population Dynamics

All runs below started with six animals of each species. They used seed 42, Synchronous decisions and 3,000 ticks of 0.1 simulated seconds. Peaks are from samples taken every simulated second. The living population limit of 300 was never reached in these runs.

| Preset | Peak living | Final living A / B | Births A / B | Deaths A / B | Starvation / old age | Final apples / berries |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Abundant ecosystem | 257 | 91 / 160 | 355 / 158 | 270 / 4 | 228 / 46 | 2 / 2 |
| Limited ecosystem | 21 | 4 / 2 | 10 / 4 | 12 / 8 | 15 / 5 | 1 / 0 |
| Apple competition | 33 | 3 / 20 | 22 / 23 | 25 / 9 | 27 / 7 | 1 / 0 |
| Mixed food sources | 60 | 3 / 53 | 33 / 56 | 36 / 9 | 39 / 6 | 2 / 2 |
| Seasonal preparation | 28 | 2 / 6 | 13 / 7 | 17 / 7 | 14 / 10 | 1 / 2 |
| Mixed food sources, B eats apples only | 33 | 9 / 18 | 33 / 18 | 30 / 6 | 32 / 4 | 0 / 60 |

Both species reproduced in the abundant ecosystem. As the population grew, starvation accounted for 228 of the 274 deaths. Limited food sustained six animals by 300 seconds, after a peak of 21. Natural deaths occurred in every run.

Apple competition uses four trees and no bushes. Both species competed for apples and Species B grew while Species A declined. Mixed food sources adds five bushes. In the paired mixed run, the only configuration change was Species B's compatible food list. Access to berries increased B's final population from 18 to 53 and left Species A at 3 instead of 9. With berry access disabled, all 60 units of berry capacity were full at the end. This is one seed and a 300-second window. Seasonal preparation uses slow food renewal and larger reserves throughout.

To reproduce the table, run each preset for 3,000 ticks with the CLI. For the paired run, save the mixed result's `config` as a separate JSON file, set `species[1].compatibleFoodTypes` to `["Apple"]`, and pass it with `--config`.

## Verification record

- Solution build passed with zero warnings and errors. The previous BQ process held a DLL lock, so it was stopped before the successful build.
- The focused C# harness passed 20/20 checks. The cap was verified by configured contention at the limit.
- Five preset runs, the paired diet run and the example JSON configuration ran successfully.
- Playwright in Microsoft Edge passed against the BQ-managed instance. The HTTP smoke check passed playback, pause, single-step, reset replay and invalid config handling.
- BQ reported ProjectSim managed and ready. The viewer was left on Mixed food sources at tick zero, paused at 1×.
