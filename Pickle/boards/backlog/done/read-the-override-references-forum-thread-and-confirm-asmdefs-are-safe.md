---
title: Read the Override References forum thread and confirm asmdefs are safe
reporter: Ruben Hamers
priority: low
---

## Behaviour

Tracked in `docs/CORECLR_SUPPORT.md`, open question. Unity's CoreCLR upgrade guide links a
thread titled "Asmdefs that don't check 'Override References' are ticking time bombs" -
only the title was read, not the content. By title alone it sounds like the OPPOSITE of
Pickle's own pattern: every asmdef in this package (`Editor.asmdef`, `Tests.PlayMode.asmdef`,
the Samples asmdef) already sets `overrideReferences: true` with explicit
`precompiledReferences`, which reads as the recommended-safe pattern - but that's an
inference from a title, not a confirmed read of the actual content.

## Progress

**2026-11-15:** Read in full:
https://discussions.unity.com/t/asmdefs-that-dont-check-override-references-are-ticking-time-bombs/1722680
Author reports an asmdef with Override References unchecked gets auto-compiled against
every other auto-referenced asmdef/DLL in the project - this caused a real CS0234 name
collision between an internal `UnityUtil` class in Unity IAP and a user's own `UnityUtil`
type. The thread is a **general asmdef/csproj reference-resolution footgun, unrelated to
CoreCLR** (only a passing remark about whether asmdefs survive the upgrade at all).
Most of Pickle's own asmdefs use exactly the configuration the thread recommends
(`overrideReferences: true` + explicit `precompiledReferences`) - correcting this card's
own opening paragraph, `Tests.Editor.asmdef` is the one exception
(`overrideReferences: false`), low exposure since it's test-only and never shipped, but
worth knowing if this is ever revisited. If anything the risk runs the other way for the
shipped package: a *consumer* project that leaves Override References unchecked could
auto-pick-up Pickle's vendored `Gherkin.dll`/`CucumberExpressions.dll` - worth a doc note,
not a code change. Resolved. See
`docs/superpowers/plans/2026-11-15-coreclr-support.md` (Task 5/6).

## Open Questions

- ~~Does the thread's actual content change that read at all?~~ Answered above - no, it confirms the existing pattern is correct.
