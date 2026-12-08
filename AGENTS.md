## Subagent usage

Make small, well-scoped changes directly. Delegate substantial implementation, focused investigation, independent review, or verification when useful.

- Select `explorer` for read-only investigation, `implementer` for scoped edits, `reviewer` for independent review, and `tester` for established verification. Use the configured default for general-purpose delegation.
- Pass `agent_type` when the spawn tool supports named roles. Use a fresh context when selecting a different role, model, or reasoning effort if the tool supports it. Give the subagent the relevant context, scope, and expected result.
- Run independent tasks in parallel when useful. Agree on shared interfaces before starting dependent work and assign disjoint write scopes. Avoid duplicate work and concurrent checks that use the same build output or shared resource.
- Follow the concurrency limit in `.codex/config.toml`. Reuse or close completed agents when supported. The lead agent reviews and integrates the results and verifies the combined changes.
