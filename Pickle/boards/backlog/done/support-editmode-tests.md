---
title: Support EditMode Tests
subtitle: Currently we only support Runtime tests with pickle. I want to support edit-mode tests too.
description: Edit mode tests do not have access to the Unity3D update loop. We nede to find a different solution to running for example coroutines. We can bind to the EditorApplication.update or something, and worst case scenario we can pull in an external dependency for editorcoroutines, but I rather not. There are possibly other constraints we nede to fix that are available in runtime tests compared to editmode. We do however need to make a clear separation between what we want to support in editor vs. runmode. For example; we will not do integration tests e.g. gameplaytests in edit mode, but we could make pickle scenario's to do tests similar to unit tests. The example we have for collecting gold might as well be an edit mode test e.g. givine I have N money and it is added to my accound I get currentmoney+N. That would be a fine editmode test since its just logic and doesnt need runtime capabilities.
---

## Behaviour

- EditMode Gherkin suites are supported through the existing `[UnityTest]`-shaped path: `GherkinSuiteAttribute` builds scenarios as real NUnit tests wrapping `PickleScenarioTestMethods.RunPickleScenario(...) : IEnumerator`, and Unity's own test runner pumps them in both EditMode and PlayMode.
- No custom editor coroutine pump (`EditorApplication.update`) and no external editor-coroutine dependency. `CoroutineRunner` only flattens nested yields / normalizes failures and yields back to Unity's runner.
- Boundary: EditMode is for deterministic logic/unit-style scenarios (state, calculations, rules) in an Editor-only test assembly. PlayMode is for gameplay/scene/physics/frame-timing behavior. `yield return null` / frame skips are fine in EditMode; runtime-loop-dependent waits (e.g. `WaitForSeconds`/scene/physics timing) belong in PlayMode.

## Open Questions

- (resolved) Coroutine pumping in EditMode: Unity's EditMode test runner pumps the `IEnumerator` scenario the same as `[UnityTest]`, so no Pickle-owned pump is needed.

## Done / Evidence

- Added an EditMode end-to-end smoke suite (nested Editor-only asmdef, isolated from `Tests/Editor/Fixtures` so the abstract marker/fixtures remain intact):
  - `Tests/Editor/EndToEnd/com.hamersoft.pickle.Tests.Editor.EndToEnd.asmdef`
  - `Tests/Editor/EndToEnd/PickleEditModeSmokeTests.cs` (concrete `[GherkinSuite]` marker)
  - `Tests/Editor/EndToEnd/SampleFeatures/Wallet.feature` (logic-only wallet example from the card)
  - `Tests/Editor/EndToEnd/SampleSteps/WalletSteps.cs` (includes a `yield return null` step)
- Verified via Unity CLI: `unity test . --mode EditMode --filter "Wallet" --format json --timeout 300` (project `/home/plcbo/Projects/Unity/Pickle`) => Passed (1/1). `test-results.xml` shows `HamerSoft.Pickle.Tests.Editor.EndToEnd.PickleEditModeSmokeTests.Wallet (EditMode smoke).Adding money to an empty wallet updates the balance` passed.
- Docs clarified: `README.md`, `docs/ARCHITECTURE.md`, `Editor/Tooling/AgentDocsContent.cs`.
