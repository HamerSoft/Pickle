# 0014. Never hand-author Unity `.meta` files

**Status:** Accepted
**Date:** 2026-11-06

## Context

A plan draft once included hand-writing `.meta` files for vendored DLLs as a task step.
Unity's `AssetDatabase` owns `.meta` generation and assigns GUIDs itself on import; a
hand-authored `.meta` risks a wrong or colliding GUID and is redundant work the Editor already
does for free the moment it sees a new asset.

## Decision

Never manually create or write a `.meta` file for any asset (scripts, folders, feature files,
etc.) added to this package - let Unity's `AssetDatabase` generate it on import. The one
exception is a vendored DLL's import *settings*: Unity still auto-generates the `.meta` itself,
but its platform-compatibility flags (which platforms/architectures the plugin is active on)
are real configuration that needs setting, either by hand in the Inspector or via
`AssetImporter.GetAtPath(...) as PluginImporter` and `SetCompatibleWithPlatform`/
`SetCompatibleWithEditor`.

## Consequences

- A plan or task that involves adding any asset never lists a `.meta` file as something to
  create - only the import-settings configuration needed for binaries.
- After changing a DLL's import settings, the Editor needs a restart before the change takes
  effect - a compile or test run against that DLL immediately after changing its import
  settings cannot be trusted until after that restart.
- A `.meta` file genuinely missing from git (as opposed to never having existed) is a real
  packaging bug, not something to paper over by writing one by hand - the fix is to let Unity
  generate it (e.g. by running `unity test` against the project once) and commit what it
  produces.

## References

- Memory: `feedback_unity_meta_files.md`.
