# Move Claude Code Skill Content to Real `.md` Files Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the Claude Code skill's content (`SKILL.md` + `references/*.md`) real, directly-editable markdown files in the Pickle package that `AgentDocsScaffolder` copies verbatim into a consumer project, replacing the current C#-string-constant generation.

**Architecture:** A new `~`-suffixed folder (`ClaudeSkillTemplate~/pickle-bdd/`) at the package root holds the real files, invisible to Unity's AssetDatabase. `AgentDocsScaffolder` resolves the package's on-disk path at runtime via `PackageInfo.FindForAssembly` and hands it to a new pure-file-I/O copy routine in `AgentDocsWriter`. `AgentDocsContent.SkillFiles` and its C#-content tests are deleted.

**Tech Stack:** C#, Unity Editor (`UnityEditor.PackageManager.PackageInfo`), NUnit (EditMode tests).

**Spec:** `docs/superpowers/specs/2026-12-03-skill-template-files-on-disk-design.md`

## Global Constraints

- Never hand-author `.meta` files - the `~`-suffixed folder sidesteps the need entirely.
- `AgentDocsMerge`'s merge semantics, the CLI entry point (ADR 0039), and `AgentDocsContent.AgentsSectionBody`/the `AGENTS.md` flow are out of scope - do not modify them.
- Re-running the scaffolder must still overwrite skill files with current content (idempotent upgrade path, ADR 0038).
- `AgentDocsScaffolder.ScaffoldInto` stays `internal` (CLI entry point is `Scaffold()`, already public per ADR 0039) and test-visible via the existing `InternalsVisibleTo("com.hamersoft.pickle.Tests.Editor")`.

## Review Focus

- **Package can't be resolved** (e.g. assembly not actually part of an installed UPM package in some edge test context): `ResolveSkillTemplateSourceDir()` must throw a clear `InvalidOperationException` rather than returning null/empty and letting `Directory.GetFiles` throw an opaque `DirectoryNotFoundException` later. No dedicated failing test for this branch - `PackageInfo.FindForAssembly` is a static Unity API that can't be made to return null from an EditMode test without mocking the Editor itself, so this is covered by the explicit null-check in Task 2's implementation, not a test, same as the rest of this line item's class of "can't force this from a test" guards.
- **Nested `references/` subfolder**: the copy routine must recreate subdirectories, not flatten all files into `destDir`'s root.
- **Re-running the scaffold** after a template file's content changed: the destination file must be overwritten with the new content, not left stale (`File.Copy` needs `overwrite: true`).
- **A previously-copied skill file that's no longer part of the template** (e.g. a reference file later removed from `ClaudeSkillTemplate~/pickle-bdd/`): out of scope for this task - the copy routine only adds/updates, it doesn't need to prune the destination, matching today's behavior (the dictionary-based writer never pruned either).
- **Empty template file**: `AllSkillFiles_AreNonEmpty`-style regression coverage must survive the move from dictionary values to real files, or a future accidental empty-file commit goes unnoticed.

---

## Task 1: Add the real skill template files on disk

**Files:**
- Create: `ClaudeSkillTemplate~/pickle-bdd/SKILL.md`
- Create: `ClaudeSkillTemplate~/pickle-bdd/references/step-definitions.md`
- Create: `ClaudeSkillTemplate~/pickle-bdd/references/hooks-and-dependency-injection.md`
- Create: `ClaudeSkillTemplate~/pickle-bdd/references/parameter-types.md`

**Interfaces:**
- Produces: four markdown files whose content is `AgentDocsContent.SkillFiles`'s current four values, unescaped (`""` → `"`) back to plain markdown. Task 4 reads these files; nothing consumes them before then.

- [ ] **Step 1: Create the four files** with exactly the current content of `AgentDocsContent.SkillFiles["SKILL.md"]`, `["references/step-definitions.md"]`, `["references/hooks-and-dependency-injection.md"]`, `["references/parameter-types.md"]` respectively (de-escaping the C# verbatim-string `""` back to `"`).
- [ ] **Step 2: Diff-check** each new file against the corresponding dictionary value (e.g. `git show HEAD:Editor/Tooling/AgentDocsContent.cs` plus a manual compare, or just reread the file you just wrote against the earlier `Read` of `AgentDocsContent.cs`) to confirm no content drifted during the copy.
- [ ] **Step 3: Commit**

```bash
git add ClaudeSkillTemplate~
git commit -m "feat: add Claude Code skill content as real markdown files"
```

---

## Task 2: Resolve the package's skill-template source directory

**Files:**
- Modify: `Editor/Tooling/AgentDocsScaffolder.cs`
- Test: `Tests/Editor/Tooling/AgentDocsScaffolderTests.cs`

**Interfaces:**
- Produces: `internal static string ResolveSkillTemplateSourceDir()` on `AgentDocsScaffolder` - returns the absolute path to `ClaudeSkillTemplate~/pickle-bdd/` inside the installed Pickle package; throws `InvalidOperationException` if the package can't be resolved.
- Consumes: `UnityEditor.PackageManager.PackageInfo.FindForAssembly(System.Reflection.Assembly)`.

- [ ] **Step 1: Write the failing test** in `AgentDocsScaffolderTests.cs`:

```csharp
[Test]
public void ResolveSkillTemplateSourceDir_ReturnsADirectoryContainingSkillMd()
{
    var sourceDir = AgentDocsScaffolder.ResolveSkillTemplateSourceDir();

    Assert.IsTrue(Directory.Exists(sourceDir), $"{sourceDir} does not exist");
    Assert.IsTrue(File.Exists(Path.Combine(sourceDir, "SKILL.md")), "SKILL.md missing from resolved source dir");
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: Unity Test Runner (EditMode) or `unity test -editMode` on this project, filtered to `AgentDocsScaffolderTests`
Expected: FAIL with "ResolveSkillTemplateSourceDir" not found (compile error)

- [ ] **Step 3: Implement `ResolveSkillTemplateSourceDir()` in `AgentDocsScaffolder.cs`**

Add `using UnityEditor.PackageManager;` and `using System.Reflection;` (if not already present via `System`). Implementation:

```csharp
internal static string ResolveSkillTemplateSourceDir()
{
    var packageInfo = PackageInfo.FindForAssembly(typeof(AgentDocsScaffolder).Assembly);
    if (packageInfo == null)
        throw new InvalidOperationException("Pickle: could not resolve the Pickle package's install path to locate the Claude Code skill template.");

    return Path.Combine(packageInfo.resolvedPath, "ClaudeSkillTemplate~", "pickle-bdd");
}
```

- [ ] **Step 4: Run test to verify it passes**

Run: same as Step 2
Expected: PASS

- [ ] **Step 5: Commit**

```bash
git add Editor/Tooling/AgentDocsScaffolder.cs Tests/Editor/Tooling/AgentDocsScaffolderTests.cs
git commit -m "feat: resolve the Claude Code skill template's on-disk source directory"
```

---

## Task 3: Replace dictionary-based skill writing with a file copy

**Files:**
- Modify: `Editor/Tooling/AgentDocsWriter.cs`
- Modify: `Editor/Tooling/AgentDocsScaffolder.cs`
- Test: `Tests/Editor/Tooling/AgentDocsScaffolderTests.cs`

**Interfaces:**
- Consumes: `AgentDocsScaffolder.ResolveSkillTemplateSourceDir()` (Task 2).
- Produces: `AgentDocsWriter.CopySkillFiles(string sourceDir, string destDir)` - replaces `AgentDocsWriter.WriteSkillFiles(string, IReadOnlyDictionary<string,string>)`, which is deleted in this task.

- [ ] **Step 1: Update the existing test and add a regression test** in `AgentDocsScaffolderTests.cs`, replacing the existing `ScaffoldInto_WritesAgentsMdAndAllSkillFiles` body's skill-file assertions (keep the `AGENTS.md` assertion as-is). Note these two tests characterize behavior the old dictionary-based writer already satisfied (it also overwrote unconditionally) - they won't go red on their own; Step 3's deletion of `WriteSkillFiles`/`AgentDocsContent.SkillFiles` usage is what the next steps actually prove, by making the old code path impossible to compile against:

```csharp
[Test]
public void ScaffoldInto_WritesAgentsMdAndAllSkillFiles()
{
    Directory.CreateDirectory(m_TempDir);

    AgentDocsScaffolder.ScaffoldInto(m_TempDir);

    StringAssert.Contains(AgentDocsMerge.BeginMarker, File.ReadAllText(Path.Combine(m_TempDir, "AGENTS.md")));

    var sourceDir = AgentDocsScaffolder.ResolveSkillTemplateSourceDir();
    var skillRoot = Path.Combine(m_TempDir, ".claude", "skills", "pickle-bdd");
    foreach (var sourceFile in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
    {
        var relativePath = sourceFile.Substring(sourceDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        Assert.IsTrue(File.Exists(Path.Combine(skillRoot, relativePath)), $"missing {relativePath}");
    }
}
```

Also add:

```csharp
[Test]
public void ScaffoldInto_RunTwice_OverwritesSkillFilesWithCurrentContent()
{
    Directory.CreateDirectory(m_TempDir);
    var skillMdPath = Path.Combine(m_TempDir, ".claude", "skills", "pickle-bdd", "SKILL.md");

    AgentDocsScaffolder.ScaffoldInto(m_TempDir);
    File.WriteAllText(skillMdPath, "stale content a consumer should not keep seeing");
    AgentDocsScaffolder.ScaffoldInto(m_TempDir);

    StringAssert.DoesNotContain("stale content", File.ReadAllText(skillMdPath));
}
```

- [ ] **Step 2: Run tests to verify they currently pass**

Run: Unity Test Runner (EditMode), filtered to `AgentDocsScaffolderTests`
Expected: PASS - confirms both tests describe real current behavior before the implementation underneath changes, so Step 5's pass afterward proves the refactor preserved it rather than coincidentally matching new assertions.

- [ ] **Step 3: In `AgentDocsWriter.cs`, delete `WriteSkillFiles` and add:**

```csharp
public static void CopySkillFiles(string sourceDir, string destDir)
{
    Directory.CreateDirectory(destDir);

    foreach (var sourceFile in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
    {
        var relativePath = sourceFile.Substring(sourceDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var destFile = Path.Combine(destDir, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(destFile));
        File.Copy(sourceFile, destFile, overwrite: true);
    }
}
```

Remove the `using System.Collections.Generic;` from this file if `CopySkillFiles` is the only thing that used it (check `WriteAgentsSection`'s signature doesn't need it either - it doesn't).

- [ ] **Step 4: In `AgentDocsScaffolder.ScaffoldInto`, replace:**

```csharp
var skillRoot = Path.Combine(projectRoot, ".claude", "skills", "pickle-bdd");
AgentDocsWriter.WriteSkillFiles(skillRoot, AgentDocsContent.SkillFiles);
```

with:

```csharp
var skillRoot = Path.Combine(projectRoot, ".claude", "skills", "pickle-bdd");
AgentDocsWriter.CopySkillFiles(ResolveSkillTemplateSourceDir(), skillRoot);
```

- [ ] **Step 5: Run tests to verify they pass**

Run: Unity Test Runner (EditMode), filtered to `AgentDocsScaffolderTests`
Expected: PASS

- [ ] **Step 6: Commit**

```bash
git add Editor/Tooling/AgentDocsWriter.cs Editor/Tooling/AgentDocsScaffolder.cs Tests/Editor/Tooling/AgentDocsScaffolderTests.cs
git commit -m "feat: copy the Claude Code skill from disk instead of generating it from C# strings"
```

---

## Task 4: Remove the leftover `AgentDocsContent.SkillFiles` dictionary and its C#-content tests

**Files:**
- Modify: `Editor/Tooling/AgentDocsContent.cs`
- Modify: `Tests/Editor/Tooling/AgentDocsContentTests.cs`
- Create: `Tests/Editor/Tooling/SkillTemplateContentTests.cs`

**Interfaces:**
- Consumes: `AgentDocsScaffolder.ResolveSkillTemplateSourceDir()` (Task 2) in the new test file.
- Produces: nothing further downstream - this is the leftover-code cleanup the user asked for.

- [ ] **Step 1: In `AgentDocsContent.cs`, delete the entire `SkillFiles` dictionary** (the `public static readonly IReadOnlyDictionary<string, string> SkillFiles = ...` block and everything inside it), keeping `AgentsSectionBody` untouched. Remove the now-unused `using System.Collections.Generic;` from the top of the file.

- [ ] **Step 2: In `AgentDocsContentTests.cs`, delete every test that references `AgentDocsContent.SkillFiles`**: `SkillFiles_ContainsExpectedKeys`, `SkillMd_HasRequiredFrontmatter`, `AllSkillFiles_AreNonEmpty`, `HooksReference_FeatureAndRunScopedExamples_UseConstructorInjectionNotMethodParameters`, `StepDefinitions_CustomParameterTypeExample_DoesNotUseAReservedBuiltInName`, `StepDefinitions_DoesNotClaimToObjectWorksForBareEnumsOrPrimitives`. Keep `AgentsSectionBody_IsVendorNeutral` and `AgentsSectionBody_MentionsCoreTopics` - they're unaffected by this change.

- [ ] **Step 3: Write the failing (pre-existing-behavior) tests** in new file `SkillTemplateContentTests.cs`, re-pointing the six deleted assertions at the real files:

```csharp
using System.IO;
using HamerSoft.Pickle.Editor.Tooling;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Tooling
{
    public class SkillTemplateContentTests
    {
        private static string ReadSkillFile(string relativePath) =>
            File.ReadAllText(Path.Combine(AgentDocsScaffolder.ResolveSkillTemplateSourceDir(), relativePath));

        [Test]
        public void SkillTemplate_ContainsExpectedFiles()
        {
            var sourceDir = AgentDocsScaffolder.ResolveSkillTemplateSourceDir();
            var relativePaths = Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories)
                .Select(f => f.Substring(sourceDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

            CollectionAssert.AreEquivalent(
                new[] { "SKILL.md", "references/step-definitions.md", "references/hooks-and-dependency-injection.md", "references/parameter-types.md" },
                relativePaths);
        }

        [Test]
        public void SkillMd_HasRequiredFrontmatter()
        {
            var skillMd = ReadSkillFile("SKILL.md");
            StringAssert.StartsWith("---", skillMd);
            StringAssert.Contains("name: pickle-bdd", skillMd);
            StringAssert.Contains("description:", skillMd);
        }

        [Test]
        public void AllSkillFiles_AreNonEmpty()
        {
            var sourceDir = AgentDocsScaffolder.ResolveSkillTemplateSourceDir();
            foreach (var sourceFile in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
                Assert.IsFalse(string.IsNullOrWhiteSpace(File.ReadAllText(sourceFile)), $"{sourceFile} is empty");
        }

        [Test]
        public void HooksReference_FeatureAndRunScopedExamples_UseConstructorInjectionNotMethodParameters()
        {
            var doc = ReadSkillFile("references/hooks-and-dependency-injection.md");

            StringAssert.DoesNotContain("CacheSceneLoad(FeatureContainer feature)", doc);
            StringAssert.DoesNotContain("StartServer(RunContainer run)", doc);
            StringAssert.Contains("public SceneLoadHooks(FeatureContainer feature)", doc);
            StringAssert.Contains("public SuiteSetup(RunContainer run)", doc);
        }

        [Test]
        public void StepDefinitions_CustomParameterTypeExample_DoesNotUseAReservedBuiltInName()
        {
            var doc = ReadSkillFile("references/step-definitions.md");

            StringAssert.DoesNotContain(@"[ParameterType(""color""", doc);
            StringAssert.DoesNotContain(@"Register<Color>(""color""", doc);
        }

        [Test]
        public void StepDefinitions_DoesNotClaimToObjectWorksForBareEnumsOrPrimitives()
        {
            var doc = ReadSkillFile("references/step-definitions.md");

            StringAssert.DoesNotContain("Bare value types/enums do", doc);
            StringAssert.Contains("no properties", doc);
        }
    }
}
```

Add `using System.Linq;` to the top alongside the others.

- [ ] **Step 4: Run tests to verify they pass**

Run: Unity Test Runner (EditMode), filtered to `SkillTemplateContentTests` and `AgentDocsContentTests`
Expected: PASS for both; `AgentDocsContentTests` now only runs the two `AgentsSectionBody` tests

- [ ] **Step 5: Run the full package test suite to confirm nothing else referenced the removed members**

Run: Unity Test Runner (EditMode + PlayMode) for the whole package, or `unity test` per the project's existing CI invocation
Expected: PASS, no compile errors anywhere referencing `AgentDocsContent.SkillFiles` or `AgentDocsWriter.WriteSkillFiles`

- [ ] **Step 6: Commit**

```bash
git add Editor/Tooling/AgentDocsContent.cs Tests/Editor/Tooling/AgentDocsContentTests.cs Tests/Editor/Tooling/SkillTemplateContentTests.cs
git commit -m "refactor: remove the leftover SkillFiles dictionary now that the skill is copied from disk"
```

---

## Task 5: Update ADR and README/docs references

**Files:**
- Create: `docs/adr/0040-skill-template-files-on-disk.md`
- Modify: `README.md` (only if it currently describes `AgentDocsContent.SkillFiles`/the dictionary approach by name - check first; skip this file's edit if it doesn't)

**Interfaces:**
- None - documentation only, no code interface changes.

- [ ] **Step 1: Check whether `README.md` references the dictionary-based approach by name**

Run: `grep -n "SkillFiles\|AgentDocsContent" README.md`
Expected: either no matches (skip the README edit entirely) or a description of the scaffolder that doesn't name internal implementation details (in which case it also needs no edit) - only edit it if it explicitly describes the old C#-dictionary mechanism.

- [ ] **Step 2: Write `docs/adr/0040-skill-template-files-on-disk.md`** following this package's existing ADR format (see `docs/adr/0038-...md` for shape: Status/Date, Context, Decision, Consequences, References). Context: ADR 0038 generated the skill from C# string constants; editing meant editing escaped strings. Decision: summarize this plan's Task 1-4 changes (real files under `ClaudeSkillTemplate~/pickle-bdd/`, `PackageInfo.FindForAssembly`-based resolution, `CopySkillFiles` replacing `WriteSkillFiles`, `AgentDocsContent.SkillFiles` removed). Consequences: editing the skill is now a direct markdown edit; `ClaudeSkillTemplate~` stays invisible to Unity's AssetDatabase. Reference the spec at `docs/superpowers/specs/2026-12-03-skill-template-files-on-disk-design.md` and this plan.

- [ ] **Step 3: Commit**

```bash
git add docs/adr/0040-skill-template-files-on-disk.md README.md
git commit -m "docs: record ADR 0040 for the skill-template-on-disk refactor"
```
