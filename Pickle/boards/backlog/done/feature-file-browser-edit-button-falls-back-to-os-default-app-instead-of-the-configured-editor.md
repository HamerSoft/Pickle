---
title: Feature File Browser's Edit button opens the OS default app instead of the configured external editor
reporter: Ruben Hamers
priority: medium
---

## Behaviour

Reported by Ruben: clicking "Edit" in the Feature File Browser opens the OS's default
application for `.feature` files (some random text editor) instead of the IDE configured in
Unity's own Preferences (External Tools -> External Script Editor).

Checked directly - `OnEditButtonClicked` (`Editor/Tooling/FeatureBrowser/FeatureFileBrowserWindow.cs:295-313`)
already calls the right API first:

```csharp
if (!CodeEditor.CurrentEditor.OpenProject(absolutePath))
{
    // ...falls back to EditorUtility.OpenWithDefaultApp(absolutePath);
}
```

`CodeEditor.CurrentEditor` *is* the editor configured under External Tools. The problem is
that most code editor integrations (VS/VS Code/Rider) internally refuse to open a file whose
extension isn't in their own "additional extensions" allow-list - Project Settings -> Editor
-> "Additional extensions to include" - and `.feature` isn't there by default on a fresh
project. `OpenProject` returns `false` in that case, so Pickle's existing fallback to
`EditorUtility.OpenWithDefaultApp` kicks in - which is exactly the "random text editor"
behaviour. There's already a `Debug.LogWarning` pointing at the fix (adding `feature` to that
Project Settings list manually), but evidently either the warning wasn't noticed or a manual
per-project setting isn't an acceptable fix here.

## Progress

**2026-11-16:** **Fixed** in commit `a89bbbd` on branch
`fix/feature-browser-edit-button-registers-feature-extension`: a new
`FeatureFileExtensionRegistration` class (`Editor/Tooling/FeatureBrowser/`), decorated
`[InitializeOnLoadMethod]`, adds `"feature"` to
`EditorSettings.projectGenerationUserExtensions` once, idempotently, if it's missing - no
manual Project Settings step needed any more. The actual list-update logic is pure and
unit-tested separately from the real `EditorSettings` access, matching the existing
`NvimSupport` pattern already in this folder. Verified directly: ran the real Editor and
confirmed `ProjectSettings/EditorSettings.asset` picked up `feature` for real, on both Unity
`2022.3.16f1` (169/169 full suite) and `7000.0.0a12` (171/171 full suite) - this API isn't
CoreCLR-specific, it's a plain, long-standing `UnityEditor.EditorSettings` property, so no
`#if` gating was needed.

## Open Questions

- ~~Should Pickle just add `"feature"` to `EditorSettings.projectGenerationUserExtensions`
  itself... instead of only logging a warning?~~ Yes - done above, confirmed safe to do
  automatically (it's additive and idempotent, not destructive to any existing setting).
- ~~Does this vary by which code editor is configured (VS Code vs Rider vs Visual Studio)?~~
  Not checked per-editor - all of Unity's bundled editor integrations read the same
  `EditorSettings.projectGenerationUserExtensions` project setting, so this should apply
  uniformly regardless of which one is configured under External Tools.
