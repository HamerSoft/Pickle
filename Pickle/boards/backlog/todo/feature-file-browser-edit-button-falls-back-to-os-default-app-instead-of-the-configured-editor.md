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

## Open Questions

- Should Pickle just add `"feature"` to `EditorSettings.projectGenerationUserExtensions`
  itself (e.g. once, on package load, or via a button in the browser window) instead of only
  logging a warning and leaving it to the user? That directly removes the manual step, but
  changes a project-wide Editor setting as a side effect of installing a package - worth
  confirming that's acceptable before doing it silently/automatically.
- Does this vary by which code editor is configured (VS Code vs Rider vs Visual Studio), or
  do they all honor the same "Additional extensions to include" project setting the same way?
