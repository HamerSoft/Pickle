# 0013. New Editor windows are UI Toolkit only, no legacy IMGUI

**Status:** Accepted
**Date:** 2026-11-12

## Context

Unity supports two UI systems for Editor windows: legacy IMGUI (`EditorGUI`/`EditorGUILayout`,
`UnityEditor.IMGUI.Controls.SplitterState`, etc.) and the newer UI Toolkit
(`UnityEngine.UIElements`/`UnityEditor.UIElements` - `VisualElement`, `UXML`/`USS`,
`TwoPaneSplitView`, `TreeView`, etc.). The Feature File Browser window was the first
substantial Editor UI built in this package.

## Decision

Explicit, repo-wide mandate: new Editor windows are built with UI Toolkit only. No IMGUI code
in this feature, or by extension any future Editor window, unless a specific case is raised
and an exception explicitly agreed.

## Consequences

- UI Toolkit's own layout quirks become the cost of entry - e.g. `TwoPaneSplitView` has no
  implicit height (collapses to its header row's height until given an explicit `flexGrow: 1`),
  and `TreeView` resets its own `flex-basis` to 0 when added directly as a split-view pane
  (fixed by wrapping it in a plain container that *is* the pane). Both were only discovered
  once a human actually opened the window - structurally-correct unit tests don't catch
  render-time layout bugs.
- A consistent, modern UI stack across every Editor window Pickle ships, instead of a mix of
  two UI paradigms depending on when a given window was written.

## References

- Done card: `feature-file-browser-editor-window.md`
- `docs/superpowers/specs/2026-11-12-feature-file-browser-design.md`
- `Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindow.cs`.
