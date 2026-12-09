# ProjectSim agent instructions

- Read `D:/SC/BQ/AGENTS.md`. Modify only ProjectSim unless explicitly asked to update the shared BQ registry. Preserve unrelated changes. Commit, push or change global configuration only on request.
- ProjectSim Lab is the experimental environment and BQ service `projectsim` on port 5271. It is freely modifiable and resettable and has no backward compatibility requirements. Replace obsolete experimental APIs, schemas, tests and documentation directly.
- Forever World is the persistent deployed instance and BQ service `projectsim-world` on port 5272. It runs the published `artifacts/forever/app/` binary with independent data in `artifacts/forever/data/`. Normal BQ lifecycle commands use the deployed binary and perform no build, publication, initialization or migration.
- Forever World deployments, migrations and disruptive lifecycle operations require explicit owner authorization. Preserve world identity and meaningful state. Reset or overwrite persistent state only under an explicitly authorized recovery or migration procedure. Backward compatibility is achieved through deliberate world-state migration. Develop new features in Lab and add migration support when a feature is selected for deployment.
- Keep Core and Mechanisms independent of Apple World. Entities may independently have living, spatial and actor capabilities. Controllers receive detached observations and authoritative state is mutated only by serialized simulation execution.
- Keep simulated time, decision frequency and latency, computation time and activity duration distinct. Preserve documented deterministic boundary and ID ordering in Scheduled and Synchronous modes. Forever World requires Asynchronous decisions for every actor and advances while controller computations are pending. Lab retains all three policies.
- Use ordinary typed C# and minimal dependencies. Avoid speculative systems, DSLs, ECS/plugin frameworks and exhaustive verification matrices.
- Use focused semantic tests and a few representative experiments. A clean build, focused automated tests and practical runtime/browser verification are normally enough. Report known failures honestly.
- Build with `dotnet build ProjectSim.sln`. Run tests with `dotnet run --project tests/ProjectSim.Tests`. Run `npm run test:browser` against the appropriate BQ-managed instance. Use a disposable world for destructive or failure-oriented verification.
- From `D:/SC/BQ`, use the shared `./bq.ps1 start|stop|restart|show|hide|status SERVICE` for lifecycle. Codex has standing authorization to stop, start or restart Lab only, and losing Lab's in-memory world is acceptable. Leave Lab running and ready after successful work. Keep Forever World operations within the authorized scope.
- Keep README, architecture, verification and experiment results current. See `docs/forever-world.md` for deployment, recovery and migration.
- Use subagents sparingly for substantial disjoint work or focused review when useful, using configured defaults and roles where supported. Respect session concurrency limits.
- On Windows, execute from `D:/SC/BQ`, then change into `ProjectSim` inside the command. Do not bypass sandbox denials or alter unrelated services.


## Experimental World Development

ProjectSim is an experimental simulation platform, not a simulator designed to produce predetermined desirable outcomes.

- Prefer introducing simple mechanisms and observing their interactions over attempting to predict or engineer emergent outcomes.
- Verify technical correctness, not ecological, economic or social desirability.
- Choose reasonable initial parameters without extensive balancing, optimization or parameter sweeps.
- Unexpected, unstable, inefficient or seemingly irrational emergent behavior is not automatically a defect.
- Do not introduce corrective mechanisms for hypothetical problems before they have been observed.
- When the owner observes undesirable or interesting behavior, investigate its causes and experiment with targeted changes.
- Use Forever World as an evolving experimental environment, not as a finished or balanced product.
- Perform focused technical verification before deployment, but do not require prolonged observation or proof of ecological balance.
- Preserve world identity, state and history through controlled upgrades.
- Prioritize development velocity, experimentation and discovery over speculative correctness and premature optimization.

We define the rules. We observe the consequences. We change the rules when we have a reason to do so.
