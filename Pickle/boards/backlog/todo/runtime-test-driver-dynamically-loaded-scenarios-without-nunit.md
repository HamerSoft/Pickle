---
title: 'Runtime test driver: dynamically-loaded scenarios without NUnit'
reporter: Ruben Hamers
priority: low
links:
    - type: relates-to
      card: plan-phase-2-ai-agent-driven-step-implementations
---

## Behaviour

Ruben's insight: Pickle's EditMode/PlayMode support currently works entirely through NUnit's
`IFixtureBuilder` pipeline (`GherkinSuiteAttribute`), which only exists in the Editor. But the
actual execution engine - `ScenarioRunner`, `StepRegistry`, `ArgumentExtractor`,
`CoroutinePump`, `HookRegistry`, `GherkinDocumentLoader`, `PickleDocumentModel`,
`ScenarioStepListBuilder` - has **no `UnityEditor` dependency at all** (checked directly
against the current code). Only the discovery/orchestration layer
(`GherkinSuiteAttribute`/`FeatureFileLocator`/`PrettyReportCallbacks`) is Editor-only, because
it currently delegates entirely to NUnit/Unity Test Runner for test discovery and execution.

**The idea:** a runtime driver that replaces that orchestration layer in an actual built
Player - picking up `.feature` content dynamically (through some API, startup args, or
whatever loading mechanism fits - unspecified on purpose, see Open Questions) and running it
through the *same* core engine, driven by a `MonoBehaviour`'s `StartCoroutine` instead of
NUnit's `WorkItemFactory`.

**Scope (confirmed by Ruben):** Unity does not allow dynamic code injection at runtime (no
loading new assemblies via asset bundles or otherwise - this is the actual constraint driving
the whole idea, not an incidental detail). The way around that limitation is to only ever
inject Gherkin *specification* files - plain data - that exercise step definitions already
compiled into the build. Never new C# step logic. That distinction is what makes this
tractable even under IL2CPP:

- New `.feature` text flowing into `MethodInfo.Invoke` on already-compiled methods is just
  data - not remote code execution, even if the `.feature` content itself comes from a web
  request.
- Loading genuinely new step *logic* at runtime would require a new .NET assembly or an
  embedded scripting layer - flatly impossible under IL2CPP's full-AOT model, and a real RCE
  concern if sourced from the network. Out of scope here unless Ruben says otherwise.

**What a runtime driver needs that NUnit currently provides:**
- Finding `.feature` content without `CompilationPipeline` (Editor-only) - pluggable by
  design: a configured StreamingAssets path, a `UnityWebRequest`, `Resources`, a command-line
  startup arg, some custom API call, or anything else. Not prescribed to one mechanism.
- Finding step/hook methods without `Assembly.GetTypes()` over `CompilationPipeline`-known
  test assemblies - a Player has no notion of "test assemblies" at all, so this needs an
  explicit, user-configured list of assemblies to scan (or a runtime-safe discovery
  convention).
- Driving the resulting `IEnumerator` across frames without NUnit's `WorkItemFactory` - a
  `MonoBehaviour.StartCoroutine(ScenarioRunner.Run(...))` should just work, since
  `ScenarioRunner.Run` doesn't know or care who's pumping it.
- Reporting without `TestRunnerApi` (Editor-only UI) - needs its own sink: a log file, an
  in-game overlay, sending results over the network, etc.

**Known technical risk:** step/hook methods are only ever called via reflection - no direct
call site exists anywhere in code. IL2CPP's managed stripping will see that as "unused" and
can strip it from a release build. Will need a `link.xml` preserving rule for
`[Given]`/`[When]`/`[Then]`-attributed methods (and hooks) before this works in an actual
IL2CPP build, not just the Mono/CoreCLR Editor.

**Relationship to other cards:** related to, but distinct from, "Plan Phase 2:
AI-agent-driven step implementations" - a runtime driver that accepts dynamically-supplied
`.feature` content is exactly the kind of plumbing an agent-driven testing loop would need,
but this card is just the driver, not the agent integration.

## Open Questions

- What's the actual loading mechanism for the `.feature` content - an API call, a startup
  arg, StreamingAssets, a web request, something else? Deliberately left open; needs a
  decision (or a pluggable abstraction covering more than one) before implementation.
- Where should step/hook assemblies to scan be configured for a runtime driver, given there's
  no `CompilationPipeline` to ask in a Player?
- What's the reporting sink in a real deployment - local log file, on-screen overlay, a
  network callback, something else entirely?
- Does this want its own package-internal API surface, or is it a separate optional module
  (e.g. its own asmdef, since IL2CPP/`link.xml` concerns are specific to this path and
  shouldn't leak into the Editor-only core)?
