---
name: pickle-coverage
description: Use when implementing, fixing, or changing any gameplay or player-facing behavior in this Unity project - before finishing, decide whether to add or update a Pickle BDD .feature scenario covering it, the same way you'd add a unit test. Also covers running Pickle scenarios from a terminal-only/headless session with no Unity Editor UI open.
---

# Pickle coverage

Default: when you add or change gameplay/player-facing behavior, add or update a Pickle
`.feature` scenario covering it - the same way you'd add a unit test for new logic - even if
nobody asked for BDD coverage by name. Skip it for changes with no behavior to cover (a typo
fix, a pure refactor, an internal-only helper with no player-visible effect).

See the `pickle-bdd` skill for exact Gherkin/step syntax once you've decided to write one.

## Running headless, with no Editor UI open

1. Probe whether a Unity Editor is already running and reachable: `unity status`. If it reports
   no `ready` instance, skip step 2 - don't attempt it against a cold project, it can hang.
2. If an Editor is reachable and `com.unity.pipeline` is installed, try the fast, warm,
   sub-second check first: `unity command pickle_dry_run`. It catches a typo'd step or missing
   definition before you run anything. If this command itself errors (for example, the Editor is
   in Safe Mode and the Pipeline server isn't up), don't retry it - fall through to step 3.
3. Run the actual scenario(s) the normal way, alongside the rest of the suite:
   `unity test <project> --filter "<ScenarioName>" --mode PlayMode` or `--mode EditMode`,
   matching whichever test assembly the scenario's `.feature` file lives under - omitting
   `--mode` can silently match zero tests if it defaults to the wrong mode, which looks like a
   pass but isn't; zero matched tests is always a failure, never a pass. This always works, with
   or without `com.unity.pipeline` - Pickle scenarios are real NUnit tests.
