# ProjectSim agent instructions

- Read `D:/SC/BQ/AGENTS.md`. Modify only ProjectSim, preserve unrelated changes, and do not commit, push or change global configuration unless requested.
- ProjectSim is an experimental, non-critical hobby/research project. Prefer working demonstrations, understandable code and development velocity over production process.
- There are no backward compatibility requirements. Replace obsolete APIs, schemas, tests and documentation directly. Do not retain legacy modes, migration layers or adapters without a current requirement.
- Keep Core and Mechanisms independent of Apple World. Entities need not be alive, spatial or actors. Controllers receive detached observations; only serialized simulation execution mutates authoritative state.
- Keep simulated time, decision frequency/latency, computation time and activity duration distinct. Preserve documented deterministic boundary/ID ordering in Scheduled and Synchronous modes.
- Use ordinary typed C# and minimal dependencies. Avoid speculative systems, DSLs, ECS/plugin frameworks and exhaustive verification matrices.
- Use focused semantic tests and a few representative experiments. A clean build, focused automated tests and practical runtime/browser verification are normally enough; do not repeatedly run full suites without a reason. Report known failures honestly.
- Build: `dotnet build ProjectSim.sln`. Tests: `dotnet run --project tests/ProjectSim.Tests`. Browser: `npm run test:browser` against the BQ-managed instance.
- From `D:/SC/BQ`, use the shared `./bq.ps1 start|stop|restart|show|hide|status projectsim` for ProjectSim lifecycle. ProjectSim is registered directly in `D:/SC/BQ/bq.services.json`. Codex has standing authorization to stop/start/restart **ProjectSim only**, without asking. Losing its in-memory world is acceptable. Leave it running and ready after successful work; do not launch unnecessary manual instances.
- Keep README, architecture, verification and experiment results current; remove obsolete descriptions.
- Use subagents sparingly for substantial disjoint work or focused review when useful, using configured defaults and roles where supported. Respect session concurrency limits.
- On Windows, execute from `D:/SC/BQ`, then change into `ProjectSim` inside the command. Do not bypass sandbox denials or alter unrelated services.
