---
title: Feature File Browser editor window
reporter: Ruben Hamers
priority: medium
---

## Behaviour

A Unity Editor window (not a runtime tool) that browses every `.feature` file in the
project.

**Hard constraint: UI Toolkit only.** The whole window must be built with UI Toolkit
(`UnityEngine.UIElements`/`UnityEditor.UIElements` - `VisualElement`, `UXML`/`USS`,
`TwoPaneSplitView`, etc.), not legacy IMGUI (`EditorGUI`/`EditorGUILayout`,
`UnityEditor.IMGUI.Controls.SplitterState`, etc.). This is explicit per Ruben - no IMGUI code
in this feature at all.

- **Discovery:** query `AssetDatabase` for all `.feature` files (likely
  `AssetDatabase.FindAssets` with a custom filter, or a project-wide search by extension -
  `.feature` is not a Unity-native type, so this needs checking against how AssetDatabase
  indexes non-asset-type files).
- **Layout:** UI Toolkit's `TwoPaneSplitView` (`UnityEditor.UIElements`) inside the
  `EditorWindow`'s `rootVisualElement`, with:
  - **Left pane:** a folder/file hierarchy - ideally UI Toolkit's `TreeView`
    (`UnityEngine.UIElements.TreeView`) showing the directory structure of wherever
    `.feature` files live in the project, not a flat list.
  - **Right pane:** the selected `.feature` file's contents, read-only - for inspection only,
    not an editor (e.g. a read-only multiline `TextField`, or a plain `Label`).
- **Three buttons** on the right side (header or footer, exact placement open):
  1. **Edit** - opens the file in the user's configured external script editor (Unity
     Preferences -> External Tools -> "External Script Editor").
  2. **Show in Explorer/Finder** - reveals the file in the OS file browser (there's likely
     already a Unity API for this, e.g. `EditorUtility.RevealInFinder`).
  3. **Open in Neovim** - opens the file directly in `nvim` (needs a concrete invocation
     strategy - e.g. a new terminal running `nvim <path>`, since nvim itself is terminal-only).
     - Shows the Neovim logo as its icon instead of text.
     - Disabled when `nvim` isn't installed/on `PATH` - needs a presence check (e.g.
       `where`/`which nvim`, or attempting resolution and caching the result) run when the
       window opens, not re-checked on every repaint.

**Explicitly not to start yet** - this card is tracking only, per Ruben's instruction.

## Details

Brainstormed with Ruben and written up as a full design:
`docs/superpowers/specs/2026-11-12-feature-file-browser-design.md`, then an implementation
plan: `docs/superpowers/plans/2026-11-12-feature-file-browser.md`. Built via
Subagent-Driven Development (8 tasks, each with its own implementer + task review, plus a
final whole-branch review) on branch `worktree-feature-file-browser`:
[PR #4](https://github.com/HamerSoft/Pickle/pull/4).

Shipped: `AssetDatabase`-only discovery (confirmed it indexes `.feature` files fine - no
raw filesystem walk needed), a folder-hierarchy `TreeView` (UI Toolkit, no IMGUI) on the
left, a scrollable rich-text preview with Gherkin keyword highlighting on the right, live
auto-refresh via `AssetPostprocessor`, and the three action buttons (Edit via
`CodeEditor.CurrentEditor.OpenProject` with an `OpenWithDefaultApp` fallback, Show in
Explorer/Finder, and Open in Neovim - new terminal window per OS, cached `PATH` presence
check run once at window open). The Neovim logo is the real one (CC BY 3.0, Jason Long),
rasterized to PNG, credited in a new `THIRDPARTY.md`.

Also added, beyond the original design: an `Assets/Create > Pickle > Feature File` context
menu item that scaffolds a new `.feature` file with inline rename (same flow as a new C#
script - the typed name becomes the `Feature:` title too). Both top-menu items (`Feature
File Browser` and the pre-existing `Add Gherkin Suite Marker`) were moved from a bare
`Pickle/...` root to `Tools/HamerSoft/Pickle/...`, matching the common
`Tools/<Company>/<Tool>/<Action>` convention; the `Assets/Create` entry is unaffected.

Two real bugs found only once a human actually opened the window (structurally-correct in
tests, but UI Toolkit layout quirks only show up when rendered): `TwoPaneSplitView` has no
implicit height, so it collapsed to the header button row's height until given an explicit
`flexGrow: 1`; and `TreeView` resets its own `flex-basis` to 0 when added directly as a
split-view pane, collapsing the tree to zero width regardless of
`fixedPaneInitialDimension` - fixed by wrapping the `TreeView` in a plain container that
*is* the pane, with the `TreeView` just filling it.

Verified: EditMode suite green except one pre-existing, unrelated `FeatureFileLocatorTests`
failure (confirmed identical on `main`, not introduced by this work).

## Open Questions

All resolved during implementation:
- `AssetDatabase` does index `.feature` files - confirmed directly, no raw filesystem walk
  needed.
- `TwoPaneSplitView` + `TreeView`, both UI Toolkit - no IMGUI, per Ruben's explicit
  constraint.
- Neovim launch: always a brand-new OS terminal window running `nvim <path>`, never an
  existing terminal/tmux session - per-OS command building (`cmd.exe /c start`, `osascript`,
  and a Linux terminal-emulator fallback chain).
- Neovim logo: the real mark, CC BY 3.0 (Jason Long, per neovim.io's footer), rasterized
  from SVG to PNG rather than adding `com.unity.vectorgraphics` as a dependency for one
  icon; credited in `THIRDPARTY.md`.
- Cross-platform `nvim` presence check: one shared `PATH`-scanning implementation
  (`NvimSupport.IsOnPath`), not three separate per-OS checks; evaluated once and cached at
  window open, never re-checked per repaint.
