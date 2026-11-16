---
title: Update README to mention Pickle supports both Mono and CoreCLR
reporter: Ruben Hamers
priority: low
---

## Behaviour

`README.md` doesn't currently say anything about which Unity scripting runtime Pickle
supports. The only mention of CoreCLR is the docs link near the bottom:

> [`docs/CORECLR_SUPPORT.md`](docs/CORECLR_SUPPORT.md) — tracking Pickle's compatibility with
> Unity's upcoming CoreCLR scripting runtime.

That phrasing ("tracking... compatibility," "upcoming") is now stale: as of
`feat/core-clr-support` (merged), all five tracked topics in that doc are resolved and
verified against a real Unity 7 alpha (`7000.0.0a12`) alongside the still-current Unity
`2022.3.16f1`/Mono - every `#if UNITY_7000_0_OR_NEWER`-gated change was proven to compile to
nothing extra on Mono, so Pickle genuinely supports both today, not "is tracking compatibility
with an upcoming runtime."

The `## Requirements` section (`Unity 2021.3 or later`) also says nothing about runtime at
all, which is probably where a reader would look first.

## Open Questions

- Where exactly should this live - a line in `## Requirements`, a bullet in `## Why`, or just
  rewording the existing `docs/CORECLR_SUPPORT.md` link? (Probably more than one of these.)
- Should the README name the specific Unity versions this was verified against
  (`2022.3.16f1`, `7000.0.0a12`), or keep it version-range-agnostic ("Mono and CoreCLR")
  since `docs/CORECLR_SUPPORT.md` already has the exact verified versions?
