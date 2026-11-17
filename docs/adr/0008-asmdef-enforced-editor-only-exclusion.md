# 0008. Enforce Editor-only exclusion via asmdef, not folder convention

**Status:** Accepted
**Date:** 2026-11-05

## Context

Unity's own convention - anything under a folder named `Editor` is automatically excluded from
player builds - does not cover Pickle's generated PlayMode test assembly, which legitimately
needs to run inside the Editor (to use the Test Runner) but must never ship inside a player
build, and does not live in a folder named `Editor`.

## Decision

Pickle's own `Editor.asmdef` and the generated `Tests.PlayMode.asmdef` both carry
`"defineConstraints": ["UNITY_INCLUDE_TESTS"]` plus `"autoReferenced": false`, so test-only
assemblies (which reference `UnityEditor.TestRunner`/`UnityEngine.TestRunner` and NUnit) are
never pulled into a player build, regardless of folder name.

## Consequences

- Exclusion is enforced by the asmdef compiler/define-constraint mechanism, not by convention
  or by developer discipline about folder names.
- Any new test-only or Editor-only assembly Pickle generates or ships must carry the same
  constraint explicitly - it is not inherited for free from where the files happen to live.

## References

- `docs/ARCHITECTURE.md` - "Editor-only exclusion is enforced by `.asmdef`, not convention."
- `Editor/com.hamersoft.pickle.Editor.asmdef`.
