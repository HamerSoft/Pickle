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

## Open Questions

- Does the thread's actual content change that read at all?
