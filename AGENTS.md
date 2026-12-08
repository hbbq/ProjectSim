# ProjectSim agent instructions

- Read `D:/SC/BQ/AGENTS.md` for workspace rules. Modify only ProjectSim; preserve unrelated changes. Do not commit or change global configuration unless requested.
- Keep Core and Mechanisms free of Apple World concepts. Entities need not be alive, spatial or actors. Controllers propose actions; the simulation validates and mutates state.
- Preserve seeded determinism and documented tick/ID ordering. Keep the simulation independent of presentation and wall time.
- Use ordinary typed C# and minimal dependencies. Avoid speculative systems and dynamic plugins.
- Build with `dotnet build ProjectSim.sln`; run `dotnet run --project tests/ProjectSim.Tests`. Run `scripts/verify.ps1` for the representative experiments. Verify viewer changes in a browser when available.
- Keep README, architecture, verification and experiment results consistent with behavior.
- Make small changes directly. Delegate substantial, disjoint implementation or verification when useful, using configured defaults. Use named explorer/implementer/reviewer/tester roles when supported. Respect `.codex/config.toml` and the session concurrency limit. Avoid redundant delegation.
- On this Windows workspace, execute from `D:/SC/BQ` and change into `ProjectSim` inside the command. Do not work around sandbox denials or alter unrelated services.
