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
`docs/superpowers/specs/2026-11-12-feature-file-browser-design.md`. Covers discovery
(AssetDatabase-only, no raw filesystem walk), the TreeView/ScrollView+rich-text-Label
layout, auto-refresh via AssetPostprocessor, the three action buttons (including
per-OS Neovim terminal launch and a cached presence check), and the Neovim logo
(CC BY 3.0, rasterized to PNG, credited in a new THIRDPARTY.md). Next step: an
implementation plan (superpowers:writing-plans) once Ruben gives the go-ahead to
actually start building.

## Open Questions

- Does `AssetDatabase` actually index `.feature` files at all (non-Unity-recognized
  extension), or does discovery need a raw filesystem walk under `Assets`/`Packages` instead?
- Resolved: `TwoPaneSplitView` + `TreeView`, both UI Toolkit - no IMGUI, per Ruben's explicit
  constraint.
- How to launch Neovim in a way that makes sense from a GUI Editor window (new terminal
  window per OS, vs. requiring an already-running terminal/tmux session)?
- Where does the Neovim logo asset come from, and under what license - the official mark is
  trademarked/guidelines-restricted, so it needs importing as a proper icon asset (e.g. a
  Texture2D/EditorGUIUtility icon), not just dropped in without checking usage terms.
- Cross-platform `nvim` presence check: same approach on Windows/macOS/Linux, or does it need
  per-platform handling?
