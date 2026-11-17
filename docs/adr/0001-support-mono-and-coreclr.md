# 0001. Support both Mono and CoreCLR; verify every change against both

**Status:** Accepted
**Date:** 2026-11-15 (reinforced 2026-11-17)

## Context

Unity is migrating its scripting backend from Mono to CoreCLR. The two runtimes differ in ways
that matter to Pickle: CoreCLR no longer fully unloads and resets the managed code space on a
script recompile, so static state that used to be reset for free by "the domain reload" no
longer is, and can even block an assembly from unloading. Five separate cards tracked this one
risk at a time: `PickleFeatureRun.Cache` blocking assembly unload, `PrettyReportCallbacks`'s
static constructor possibly running off the main thread, `ScenarioRunner`'s pending-cleanup
statics surviving a mid-run recompile, vendored-DLL target-framework compatibility, and an
asmdef reference-resolution footgun. Each was fixed and then verified against a real CoreCLR
alpha build, not just reasoned about from Unity's own migration guide (which itself turned out
to be already stale on lifecycle-attribute names by the time a real alpha shipped).

A later, unrelated feature (the missing-step-definition-snippet generator) was verified only on
the Mono-default editor and shipped without CoreCLR verification - caught after the fact, not
before.

## Decision

Pickle supports both Mono and the newer CoreCLR runtime, and this is permanent, not a
migration waypoint. Any code path that behaves differently between the two is gated behind
`#if UNITY_7000_0_OR_NEWER`, compiling to nothing extra on Mono. Every claim that "tests pass"
must name pass counts from **both** a Mono editor (`2022.3.16f1`, the project's current
default) and a CoreCLR-capable editor (`7000.0.0a12` as of this writing) - a single-runtime run
is not a complete verification, regardless of whether the change looks runtime-agnostic.

## Consequences

- Every feature's verification step costs two full suite runs instead of one, minimum - two
  EditMode and two PlayMode invocations via `unity test --editor-version <version>`.
- CoreCLR-specific fixes carry real, non-obvious constraints discovered only by testing against
  a real build - e.g. `[ClearCacheBetweenCodeLoads]` requires its containing class to be
  `partial` (analyzer rule `UAC0031`, undocumented in the attribute's own XML summary).
- `README.md`'s requirements section and `## A note on CoreCLR` exist specifically so a
  consumer of the package knows this is a supported, not experimental, combination.
- A change that skips this (as happened once) is a process gap to correct immediately when
  caught, not a precedent.

## References

- `docs/CORECLR_SUPPORT.md` - the living tracking document, all five original topics resolved.
- `docs/superpowers/plans/2026-11-15-coreclr-support.md`
- Done cards: `coreclr-picklefeaturerun-cache-may-block-assembly-unload.md`,
  `coreclr-prettyreportcallbacks-static-ctor-may-run-off-main-thread.md`,
  `coreclr-scenariorunner-pending-cleanup-statics-across-mid-run-recompile.md`,
  `coreclr-verify-vendored-dll-target-framework-compatibility.md`,
  `read-the-override-references-forum-thread-and-confirm-asmdefs-are-safe.md`,
  `update-readme-to-mention-mono-and-coreclr-support.md`.
- Commits `4c2ff16`, `64a612e`, `d5858d2` on branch `feat/core-clr-support`.
