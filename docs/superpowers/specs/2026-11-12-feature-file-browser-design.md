---
title: Feature File Browser editor window
date: 2026-11-12
reporter: Ruben Hamers
status: design
---

# Feature File Browser editor window

## Intent and why

Pickle test suites accumulate `.feature` files scattered across `Assets/` and
multiple `Packages/` (embedded, local, and registry-resolved). There is
currently no single place to see what Gherkin specs exist in a project. This
window is a read-only exploration tool: pick a spec in a tree on the left, read
its contents on the right, and jump out to an external editor/terminal when you
want to act on it. It is purely for browsing/auditing - it does not edit, run,
or validate specs.

## Goals

- Discover every `.feature` file that Unity's own `AssetDatabase` can see,
  under `Assets/` and `Packages/` (including registry-resolved packages, which
  Unity exposes under the virtual `Packages/<name>/...` path).
- Show them in a folder-hierarchy tree (left pane), not a flat list.
- Show the selected file's raw text, scrollable, with lightweight Gherkin
  keyword highlighting, read-only (right pane).
- Three actions on the selected file: open in the user's configured external
  script editor, reveal in the OS file browser, open in Neovim (icon-only
  button).
- Keep the tree live: adding/removing/renaming a `.feature` file updates the
  window without a manual refresh.

## Non-goals

- Not an editor - no writing/saving `.feature` content from this window.
- Not a runtime tool - `EditorWindow` only.
- No full Gherkin parsing/validation (no step-binding checks, no scenario
  execution). Highlighting is line-based keyword coloring only, not a real
  parse.
- No toggle (yet) to include folders Unity itself hides, e.g. `Samples~`
  (tilde-suffixed) or dot-prefixed folders. Deferred as a documented future
  option (see Open Questions in the tracking card, which this design
  resolves) - **tracked as a quick follow-up card after this one ships**, not
  silently dropped.

## Anti-goals

- Any IMGUI (`EditorGUI`/`EditorGUILayout`/`SplitterState` etc.) anywhere in
  this feature. UI Toolkit only - `VisualElement`, UXML/USS,
  `TwoPaneSplitView`, UI Toolkit `TreeView`. This is a hard constraint carried
  over from the tracking card.
- Vendoring the Neovim logo without attribution.

## Constraints

- UI Toolkit only (see Anti-goals).
- Must work on Windows, macOS, and Linux for both the Neovim presence check
  and the "open a terminal running nvim" action.
- The Neovim logo is CC BY 3.0 ("Neovim logo by Jason Long"), per
  https://neovim.io's footer - not covered by neovim/neovim's Apache-2.0 LICENSE
  or neovim/neovim.github.io's MIT LICENSE (checked directly; neither repo's
  license file mentions the logo). Vendoring it requires an attribution line.
  Ruben confirmed: credit goes in a `THIRDPARTY.md` the package needs anyway
  (for the Gherkin parser), not scattered inline comments.

## Decisions made (Ruben's, in conversation)

- **Scope of the tool**: browsing/exploring existing specs, not an editing
  surface. Left = tree, right = scrollable read-only preview.
- **Neovim launch**: always open a *new* OS terminal window running
  `nvim <path>`. No attempt to reuse an existing terminal/tmux pane.
- **Discovery scope**: only what `AssetDatabase` itself indexes (confirmed by
  checking the repo - every real `.feature` file has a `.meta`, except the one
  under `Samples~`, which Unity hides from the Editor by the `~` convention).
  Raw filesystem walk was considered and rejected for v1: it would surface
  hidden folders this window is explicitly not meant to show yet.
- **Hidden folders** (`~`-suffixed, `.`-prefixed): excluded for now; a future
  toggle is a known, separate follow-up, not part of this scope.
- **Logo**: use the real Neovim logo (CC BY 3.0, Jason Long), vendored into the
  package, credited in `THIRDPARTY.md`.
- **Auto-refresh**: yes - the tree updates live when `.feature` files are
  added/removed/edited, no manual refresh button needed as the primary
  mechanism.
- **Preview highlighting**: yes - Gherkin keywords (`Feature:`, `Background:`,
  `Scenario:`, `Scenario Outline:`, `Examples:`, `Given`, `When`, `Then`,
  `And`, `But`, `Rule:`) get distinct coloring in the preview.

## What's left to the builder (my calls, stated so Ruben can correct them)

These are implementation decisions that don't change what Ruben asked for;
flagging them so they're visible rather than silently assumed.

1. **Discovery mechanism**: `AssetDatabase.GetAllAssetPaths()`, filtered to
   paths ending in `.feature` whose path starts with `Assets/` or `Packages/`.
   This is simpler than `AssetDatabase.FindAssets` glob filters and naturally
   excludes anything Unity itself doesn't index (tilde/dot-hidden folders),
   matching the agreed discovery scope. Group results into the `TreeView` by
   splitting each path into folder segments.
2. **Auto-refresh mechanism**: an `AssetPostprocessor.OnPostprocessAllAssets`
   hook (asset-pipeline callback, not IMGUI) that checks whether any
   imported/deleted/moved asset has a `.feature` extension, and if so notifies
   any open browser window instances to re-run discovery and rebuild the tree,
   preserving the current selection by path where possible.
3. **Preview rendering**: a `ScrollView` containing one `Label` per line
   (rich text enabled, Unity's `TextElement` supports `<color=#RRGGBB>` tags)
   rather than a read-only multiline `TextField`. A `TextField` can't color
   individual tokens, so it can't satisfy the "highlight Gherkin keywords"
   decision above; per-line rich-text `Label`s inside a `ScrollView` can, and
   `ScrollView` gives the required scrolling directly. This is a deliberate
   departure from the tracking card's "TextField or Label" suggestion, made
   once syntax highlighting was in scope.
4. **Neovim presence check**: run once in the window's `CreateGUI()`/`OnEnable`
   (not per-repaint), resolve via `PATH` (e.g. `where nvim` on Windows,
   `which nvim` on macOS/Linux, or manual `PATH` segment scanning), cache the
   boolean for the window's lifetime. Disable the Neovim button when false.
5. **Terminal launch per OS** (new window every time, per Ruben's decision):
   - Windows: `cmd.exe /c start "" nvim "<path>"`.
   - macOS: `osascript -e 'tell application "Terminal" to do script "nvim \"<path>\""'`.
   - Linux: try common terminal emulators in order (`x-terminal-emulator`,
     `gnome-terminal`, `konsole`, `xterm`) via `Process.Start`, first one that
     launches successfully wins.
6. **Icon vendoring**: pull the SVG from `neovim/neovim.github.io`'s
   `static/logos/` (e.g. `neovim-logo.svg`) and rasterize it to PNG at
   vendoring time, stored under `Editor/Tooling/FeatureBrowser/Icons/`,
   referenced from USS as a button background image. Ruben chose PNG over
   adding `com.unity.vectorgraphics` as a new package dependency (stock Unity
   can't import `.svg` as a texture without it) - not worth a new dependency,
   with its own `THIRDPARTY.md` entry and version floor, for a single icon.
   The `THIRDPARTY.md` credit line notes the PNG is rasterized from the
   original CC BY 3.0 SVG (Jason Long), not the original file itself. That
   entry sits alongside the Gherkin parser's attribution - pre-existing
   housekeeping, not new scope added by this card.
7. **Code placement**: new code lives in the existing
   `Editor/com.hamersoft.pickle.Editor.asmdef` assembly, under a new
   `Editor/Tooling/FeatureBrowser/` folder (namespace
   `HamerSoft.Pickle.Editor.Tooling.FeatureBrowser`, following this package's
   existing folder-to-namespace convention). Reusing the existing asmdef
   (rather than a new, unconstrained one) is fine here: that assembly's
   `UNITY_INCLUDE_TESTS` define constraint will be satisfied whenever Unity
   Test Framework is present, which is true for any project actually using
   Pickle (Pickle's entire purpose is driving that framework).
8. **Menu item**: `Pickle/Feature File Browser`, matching the existing
   `Pickle/Add Gherkin Suite Marker` convention in
   `Editor/Tooling/GherkinSuiteScaffolder.cs`.
9. **Button placement**: header row of the right pane, above the preview.
   Exact placement was left open by the tracking card; header keeps the
   actions visible regardless of scroll position in a long feature file.
10. **"Edit" button implementation**: call `CodeEditor.CurrentEditor.OpenProject(path)`
    directly, not `AssetDatabase.OpenAsset`. `.feature` is an unrecognized
    extension, so `OpenAsset` would hand it to the OS's default file handler
    instead of the user's configured external script editor.
11. **UI Toolkit `TreeView` version floor**: confirmed `TreeViewItemData<T>`/
    `SetRootItems` is available from Unity 2021.2 onward, so it's fine on both
    this package's 2021.3 floor and CI's pinned 2022.3.16f1 - no version
    conflict to flag.

## Open items intentionally deferred (not blocking this card)

- A toggle to include tilde/dot-hidden folders in discovery - explicitly
  pushed to a later card per Ruben.
