# Scaffold Agent Docs and Claude Code Skill Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a `Tools/HamerSoft/Pickle/Scaffold Agent Docs` Editor menu item that idempotently writes a vendor-neutral Pickle section into a *consumer* project's root `AGENTS.md` and a Claude Code skill at `.claude/skills/pickle-bdd/` with the same content plus Claude-specific triggers/progressive disclosure.

**Architecture:** Split pure logic (marker-based merge) from I/O (file writing) from content (the markdown text) from the Unity entry point (`MenuItem`), the same layering `DryRunMenu`/`PickleDryRun` already uses. The merge/writer logic takes plain paths and strings, so it's testable with ordinary NUnit EditMode tests and real temp directories — no Unity Editor API needed in the logic under test.

**Tech Stack:** C#, NUnit (EditMode tests), Unity Editor `MenuItem`/`Application.dataPath`. No new package dependencies.

**Spec:** `Pickle/boards/backlog/in-progress/scaffold-agent-docs-and-claude-code-skill.md`

## Global Constraints

- New menu item lives under `Tools/HamerSoft/Pickle/` (matches `GherkinSuiteScaffolder`/`DryRunMenu` in `Editor/Tooling`).
- The AGENTS.md section must be creatable (file doesn't exist yet), idempotent (re-running doesn't duplicate it), and vendor-neutral — no Claude-specific wording.
- Claude-specific content (triggers, progressive disclosure) lives only in `.claude/skills/pickle-bdd/`, never in the AGENTS.md section.
- Scope: ship without any content about the `expose-pickle-clicommands-via-unity-pipeline` CliCommands — that card is still in `todo`, undecided, and not yet implemented. Update the docs once it lands.
- Both outputs (`AGENTS.md`, `.claude/skills/`) are written to the *consumer* project root (`Application.dataPath`'s parent), not into Pickle's own package and not under `Assets/` — they are plain files, not Unity assets, so no `AssetDatabase` import/refresh is involved.
- Never hand-author `.meta` files for new assets this plan adds inside Pickle's own package (the new `.cs` files) — leave them for Unity to generate on next Editor open (project convention; see `feedback-unity-meta-files` memory).

## Review Focus

- AGENTS.md doesn't exist yet in the consumer project → must be created with the block, not throw `FileNotFoundException`.
- AGENTS.md exists with the user's own unrelated content before/after the block → that content must be preserved exactly; only the marked block changes.
- Re-running the scaffolder on an AGENTS.md that already has the block → must replace in place, never duplicate it.
- AGENTS.md already contains two or more Pickle-managed blocks (hand-edited/corrupted) → must bail without modifying the file and report it, never guess which one to replace.
- The generated AGENTS.md section body accidentally contains Claude-specific wording → violates "AGENTS.md stays tool-neutral"; must be caught by an automated content check, not left to eyeballing.

---

## File Structure

- Create: `Editor/Tooling/AgentDocsMerge.cs` — pure marker-based merge logic (no file I/O, no Unity API).
- Create: `Editor/Tooling/AgentDocsWriter.cs` — file I/O built on `AgentDocsMerge`, takes explicit paths.
- Create: `Editor/Tooling/AgentDocsContent.cs` — the actual markdown content (AGENTS.md section body, SKILL.md, reference files) as C# string constants, following the `GherkinSuiteScaffolder` precedent of building file content in code rather than shipping separate template assets (avoids adding new Unity asset files/`.meta` entirely for pure content).
- Create: `Editor/Tooling/AgentDocsScaffolder.cs` — the `MenuItem` entry point, thin like `DryRunMenu`.
- Create: `Tests/EditMode/Tooling/AgentDocsMergeTests.cs`
- Create: `Tests/EditMode/Tooling/AgentDocsWriterTests.cs`
- Create: `Tests/EditMode/Tooling/AgentDocsContentTests.cs`
- Modify: `README.md` — one bullet documenting the new menu item, alongside the existing dry-run bullet.
- Create: `docs/adr/0038-scaffold-agent-docs-and-claude-code-skill.md` — follows this repo's one-ADR-per-card convention (see `docs/adr/0030-dry-run-mode.md` for shape); written last, after the real decisions (marker format, content scope) are locked in by the tasks below.
- Modify: `docs/adr/README.md` — add the `0038` row to the index table.

## Task 1: AgentDocsMerge (idempotent block merge, pure logic)

**Files:**
- Create: `Editor/Tooling/AgentDocsMerge.cs`
- Test: `Tests/EditMode/Tooling/AgentDocsMergeTests.cs`

**Interfaces:**
- Produces: `public static class AgentDocsMerge`, `public const string BeginMarker = "<!-- BEGIN PICKLE AGENTS SECTION -->"`, `public const string EndMarker = "<!-- END PICKLE AGENTS SECTION -->"`, `public enum AgentDocsMergeStatus { Created, Updated, Ambiguous }`, `public readonly struct AgentDocsMergeResult { public string Content; public AgentDocsMergeStatus Status; }`, `public static AgentDocsMergeResult Merge(string existingContent, string sectionBody)`.
  - `sectionBody` is the block's inner text (no markers); `Merge` wraps it with `BeginMarker`/`EndMarker` itself.
  - `existingContent` may be `null` or `""` (file missing/empty) — treat both as "no existing content".
  - Behavior: 0 existing marker pairs → `Created`, content = existing content (if any, plus a blank-line separator) followed by the wrapped block. 1 existing pair → `Updated`, that exact span (markers inclusive) replaced with the freshly wrapped block, everything else byte-for-byte unchanged. 2+ pairs → `Ambiguous`, `Content` equals `existingContent` unchanged.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void Merge_NoExistingContent_ProducesJustTheWrappedBlock()
{
    var result = AgentDocsMerge.Merge(null, "Hello.");
    Assert.AreEqual(AgentDocsMergeStatus.Created, result.Status);
    Assert.AreEqual($"{AgentDocsMerge.BeginMarker}\nHello.\n{AgentDocsMerge.EndMarker}\n", result.Content);
}

[Test]
public void Merge_NoExistingBlock_AppendsBlockAfterUnrelatedContent()
{
    var existing = "# My Project\n\nSome notes.\n";
    var result = AgentDocsMerge.Merge(existing, "Hello.");
    Assert.AreEqual(AgentDocsMergeStatus.Created, result.Status);
    StringAssert.StartsWith(existing, result.Content);
    StringAssert.Contains(AgentDocsMerge.BeginMarker, result.Content);
}

[Test]
public void Merge_OneExistingBlock_ReplacesItInPlace_PreservesSurroundingContent()
{
    var existing = $"# Before\n\n{AgentDocsMerge.BeginMarker}\nOld body.\n{AgentDocsMerge.EndMarker}\n\n# After\n";
    var result = AgentDocsMerge.Merge(existing, "New body.");
    Assert.AreEqual(AgentDocsMergeStatus.Updated, result.Status);
    StringAssert.Contains("# Before", result.Content);
    StringAssert.Contains("# After", result.Content);
    StringAssert.Contains("New body.", result.Content);
    StringAssert.DoesNotContain("Old body.", result.Content);
}

[Test]
public void Merge_TwoExistingBlocks_IsAmbiguous_LeavesContentUnchanged()
{
    var existing = $"{AgentDocsMerge.BeginMarker}\nA\n{AgentDocsMerge.EndMarker}\n{AgentDocsMerge.BeginMarker}\nB\n{AgentDocsMerge.EndMarker}\n";
    var result = AgentDocsMerge.Merge(existing, "New body.");
    Assert.AreEqual(AgentDocsMergeStatus.Ambiguous, result.Status);
    Assert.AreEqual(existing, result.Content);
}

[Test]
public void Merge_RunningTwice_IsIdempotent()
{
    var once = AgentDocsMerge.Merge(null, "Hello.");
    var twice = AgentDocsMerge.Merge(once.Content, "Hello.");
    Assert.AreEqual(AgentDocsMergeStatus.Updated, twice.Status);
    Assert.AreEqual(once.Content, twice.Content);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `unity test <project> --filter "AgentDocsMergeTests"` (or open Test Runner and run the fixture)
Expected: FAIL/compile error — `AgentDocsMerge` does not exist yet.

- [ ] **Step 3: Implement `AgentDocsMerge` in `Editor/Tooling/AgentDocsMerge.cs`**

Use a `Regex` (singleline) matching `Regex.Escape(BeginMarker) + ".*?" + Regex.Escape(EndMarker)` to find all existing block spans. One reasonable approach for `Created`/`Updated`/`Ambiguous` branching and span replacement; no algorithmic choice left open by the tests above beyond that.

- [ ] **Step 4: Run tests to verify they pass**

Run: same command as Step 2
Expected: PASS

- [ ] **Step 5: Commit**

```bash
git add Editor/Tooling/AgentDocsMerge.cs Editor/Tooling/AgentDocsMerge.cs.meta Tests/EditMode/Tooling/AgentDocsMergeTests.cs Tests/EditMode/Tooling/AgentDocsMergeTests.cs.meta
git commit -m "feat: add idempotent marker-based merge logic for AGENTS.md sections"
```

(Do not hand-write the `.meta` files staged above — open the Unity Editor once beforehand so it generates them, then stage whatever it produced.)

## Task 2: AgentDocsWriter (file I/O)

**Files:**
- Create: `Editor/Tooling/AgentDocsWriter.cs`
- Test: `Tests/EditMode/Tooling/AgentDocsWriterTests.cs`

**Interfaces:**
- Consumes: `AgentDocsMerge.Merge(string, string)`, `AgentDocsMergeStatus` (Task 1).
- Produces: `public static class AgentDocsWriter`, `public static AgentDocsMergeResult WriteAgentsSection(string agentsMdPath, string sectionBody)` (reads the file at `agentsMdPath` if it exists, delegates to `AgentDocsMerge.Merge`, writes the result back out *unless* `Status == Ambiguous`, in which case it leaves the file untouched; returns the same result either way so the caller can log it), `public static void WriteSkillFiles(string skillRootDir, IReadOnlyDictionary<string, string> relativePathToContent)` (creates any missing directories, then writes/overwrites each file unconditionally — no merge, since the whole skill directory is Pickle-owned).

- [ ] **Step 1: Write the failing tests**

```csharp
[SetUp] public void SetUp() => m_TempDir = Path.Combine(Path.GetTempPath(), "pickle-agentdocs-" + Guid.NewGuid());
[TearDown] public void TearDown() { if (Directory.Exists(m_TempDir)) Directory.Delete(m_TempDir, recursive: true); }
string m_TempDir;

[Test]
public void WriteAgentsSection_FileMissing_CreatesFileWithBlock()
{
    Directory.CreateDirectory(m_TempDir);
    var path = Path.Combine(m_TempDir, "AGENTS.md");
    var result = AgentDocsWriter.WriteAgentsSection(path, "Hello.");
    Assert.AreEqual(AgentDocsMergeStatus.Created, result.Status);
    StringAssert.Contains("Hello.", File.ReadAllText(path));
}

[Test]
public void WriteAgentsSection_FileExistsWithUnrelatedContent_PreservesIt()
{
    Directory.CreateDirectory(m_TempDir);
    var path = Path.Combine(m_TempDir, "AGENTS.md");
    File.WriteAllText(path, "# Notes\n\nDo not remove this.\n");
    AgentDocsWriter.WriteAgentsSection(path, "Hello.");
    StringAssert.Contains("Do not remove this.", File.ReadAllText(path));
}

[Test]
public void WriteAgentsSection_RunTwice_DoesNotDuplicateBlock()
{
    Directory.CreateDirectory(m_TempDir);
    var path = Path.Combine(m_TempDir, "AGENTS.md");
    AgentDocsWriter.WriteAgentsSection(path, "Hello.");
    AgentDocsWriter.WriteAgentsSection(path, "Hello.");
    var text = File.ReadAllText(path);
    Assert.AreEqual(1, Regex.Matches(text, Regex.Escape(AgentDocsMerge.BeginMarker)).Count);
}

[Test]
public void WriteAgentsSection_AmbiguousExistingFile_DoesNotModifyFile()
{
    Directory.CreateDirectory(m_TempDir);
    var path = Path.Combine(m_TempDir, "AGENTS.md");
    var ambiguous = $"{AgentDocsMerge.BeginMarker}\nA\n{AgentDocsMerge.EndMarker}\n{AgentDocsMerge.BeginMarker}\nB\n{AgentDocsMerge.EndMarker}\n";
    File.WriteAllText(path, ambiguous);
    var result = AgentDocsWriter.WriteAgentsSection(path, "New.");
    Assert.AreEqual(AgentDocsMergeStatus.Ambiguous, result.Status);
    Assert.AreEqual(ambiguous, File.ReadAllText(path));
}

[Test]
public void WriteSkillFiles_CreatesNestedDirectoriesAndFiles()
{
    var root = Path.Combine(m_TempDir, "pickle-bdd");
    AgentDocsWriter.WriteSkillFiles(root, new Dictionary<string, string>
    {
        ["SKILL.md"] = "skill body",
        ["references/hooks-and-dependency-injection.md"] = "ref body",
    });
    Assert.AreEqual("skill body", File.ReadAllText(Path.Combine(root, "SKILL.md")));
    Assert.AreEqual("ref body", File.ReadAllText(Path.Combine(root, "references", "hooks-and-dependency-injection.md")));
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: Test Runner, `AgentDocsWriterTests` fixture
Expected: FAIL/compile error — `AgentDocsWriter` does not exist yet.

- [ ] **Step 3: Implement `AgentDocsWriter` in `Editor/Tooling/AgentDocsWriter.cs`**

`WriteAgentsSection`: `File.Exists(path) ? File.ReadAllText(path) : null`, merge, `if (result.Status != Ambiguous) File.WriteAllText(path, result.Content)`. `WriteSkillFiles`: `Directory.CreateDirectory(skillRootDir)` then for each entry `Directory.CreateDirectory(Path.GetDirectoryName(fullPath))` + `File.WriteAllText`.

- [ ] **Step 4: Run tests to verify they pass**

Run: same command as Step 2
Expected: PASS

- [ ] **Step 5: Commit**

```bash
git add Editor/Tooling/AgentDocsWriter.cs Editor/Tooling/AgentDocsWriter.cs.meta Tests/EditMode/Tooling/AgentDocsWriterTests.cs Tests/EditMode/Tooling/AgentDocsWriterTests.cs.meta
git commit -m "feat: add file I/O for writing AGENTS.md sections and skill files"
```

## Task 3: AgentDocsContent (the actual markdown content)

**Files:**
- Create: `Editor/Tooling/AgentDocsContent.cs`
- Test: `Tests/EditMode/Tooling/AgentDocsContentTests.cs`

**Interfaces:**
- Produces: `public static class AgentDocsContent`, `public const string AgentsSectionBody`, `public static readonly IReadOnlyDictionary<string, string> SkillFiles` (keys: `"SKILL.md"`, `"references/step-definitions.md"`, `"references/hooks-and-dependency-injection.md"`, `"references/parameter-types.md"`).

Required topics per file (facts to draw from, already confirmed against source in this session — write the prose directly, this is not left open):

- **`AgentsSectionBody`** (tool-neutral — no mention of Claude/Anthropic/any specific agent product): what Pickle is (Gherkin → real NUnit `[Test]`/`[UnityTest]`, Mono + CoreCLR); how to write a `.feature` file and step definitions (`[Given]`/`[When]`/`[Then]`, Cucumber Expressions vs. raw regex per `StepPatternCompiler.IsRawRegex`'s rules — has a `{...}` placeholder → Cucumber Expression even with `^`/`$`; else `^`/`$` or regex-only syntax → raw regex; else Cucumber Expression); the `[GherkinSuite]` marker class and **Pickle → Add Gherkin Suite Marker** menu item; hooks (`BeforeScenario`/`AfterScenario`/`BeforeStep`/`AfterStep`/`BeforeFeature`/`AfterFeature`/`BeforeTestRun`/`AfterTestRun`, tag-scoped via `params string[] tags` or `Expression`, `Order`) and the three DI tiers (`ScenarioContainer`/`FeatureContainer`/`RunContainer`, constructor injection); the dry-run check (`Tools/HamerSoft/Pickle/Dry Run`, `PickleDryRun.RunAll()`); where the built-in parameter types are documented (point at `docs/UNITY_PARAMETER_TYPES.md` and name the ten Unity value types: `{vector2}`, `{vector3}`, `{vector2int}`, `{vector3int}`, `{quaternion}`, `{color}`, `{color32}`, `{rect}`, `{rectint}`, `{layermask}`, plus the Cucumber built-ins `{int}`/`{float}`/`{word}`/`{string}`/`{long}`/`{double}`/`{byte}`/`{}`).
- **`SKILL.md`**: standard Claude Code skill frontmatter (`name: pickle-bdd`, a `description` with concrete trigger phrases — "write a .feature file", "add a Pickle step definition", "Pickle hook", "Gherkin test in Unity"), a short overview + quick-start mirroring the AGENTS.md section's quick-start, and progressive-disclosure links to the three `references/*.md` files below for anything beyond the basics. Claude-specific detail (e.g. suggesting the agent run the dry-run check before claiming a scenario is done, and pointing at `Tests/PlayMode/EndToEnd/SampleSteps/` as worked examples) belongs here, not in `AgentsSectionBody`.
- **`references/step-definitions.md`**: full Cucumber Expression vs. raw regex decision rules, `[ParameterType]` / `ParameterTypes.Register<T>` custom parameter type registration (both paths, conflict rules), data table conversion (`PickleDataTable.ToList<T>`/`ToObject<T>`, `[TableColumn]`, automatic binding via a typed trailing parameter, eligibility rules), doc-string media type (`PickleDocString`).
- **`references/hooks-and-dependency-injection.md`**: all eight hook attributes with their shape (`Tags`/`Expression`/`Order`), before/after failure semantics, the three container tiers and their lifetimes, worked examples (scenario-scoped cross-class DI, feature-scoped cache, run-scoped setup) drawn from `Tests/PlayMode/EndToEnd/SampleSteps/BroadCoverageHooks.cs` and friends.
- **`references/parameter-types.md`**: the full built-in parameter type table (name, .NET type, literal syntax, example) for both the Cucumber built-ins and the ten Unity value types, plus the reserved-name migration note (a custom type can't reuse a built-in name).

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void AgentsSectionBody_IsVendorNeutral()
{
    StringAssert.DoesNotContain("claude", AgentDocsContent.AgentsSectionBody.ToLowerInvariant());
    StringAssert.DoesNotContain("anthropic", AgentDocsContent.AgentsSectionBody.ToLowerInvariant());
}

[Test]
public void AgentsSectionBody_MentionsCoreTopics()
{
    var body = AgentDocsContent.AgentsSectionBody;
    foreach (var topic in new[] { "GherkinSuite", "Cucumber Expression", "BeforeScenario", "Dry Run", "UNITY_PARAMETER_TYPES" })
        StringAssert.Contains(topic, body);
}

[Test]
public void SkillFiles_ContainsExpectedKeys()
{
    CollectionAssert.AreEquivalent(
        new[] { "SKILL.md", "references/step-definitions.md", "references/hooks-and-dependency-injection.md", "references/parameter-types.md" },
        AgentDocsContent.SkillFiles.Keys);
}

[Test]
public void SkillMd_HasRequiredFrontmatter()
{
    var skillMd = AgentDocsContent.SkillFiles["SKILL.md"];
    StringAssert.StartsWith("---", skillMd);
    StringAssert.Contains("name: pickle-bdd", skillMd);
    StringAssert.Contains("description:", skillMd);
}

[Test]
public void AllSkillFiles_AreNonEmpty()
{
    foreach (var kv in AgentDocsContent.SkillFiles)
        Assert.IsFalse(string.IsNullOrWhiteSpace(kv.Value), $"{kv.Key} is empty");
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: Test Runner, `AgentDocsContentTests` fixture
Expected: FAIL/compile error — `AgentDocsContent` does not exist yet.

- [ ] **Step 3: Implement `AgentDocsContent` in `Editor/Tooling/AgentDocsContent.cs`**

Write the five content strings (one `AgentsSectionBody` + four `SkillFiles` entries) using C# raw string literals (`"""..."""`), covering exactly the topics listed above. No further design choice here beyond prose and example wording.

- [ ] **Step 4: Run tests to verify they pass**

Run: same command as Step 2
Expected: PASS

- [ ] **Step 5: Commit**

```bash
git add Editor/Tooling/AgentDocsContent.cs Editor/Tooling/AgentDocsContent.cs.meta Tests/EditMode/Tooling/AgentDocsContentTests.cs Tests/EditMode/Tooling/AgentDocsContentTests.cs.meta
git commit -m "feat: write AGENTS.md section and Claude Code skill content for Pickle"
```

## Task 4: AgentDocsScaffolder (menu item) + docs

**Files:**
- Create: `Editor/Tooling/AgentDocsScaffolder.cs`
- Modify: `README.md`
- Create: `docs/adr/0038-scaffold-agent-docs-and-claude-code-skill.md`
- Modify: `docs/adr/README.md`

**Interfaces:**
- Consumes: `AgentDocsWriter.WriteAgentsSection`/`WriteSkillFiles` (Task 2), `AgentDocsContent.AgentsSectionBody`/`SkillFiles` (Task 3).
- Produces: `[MenuItem("Tools/HamerSoft/Pickle/Scaffold Agent Docs")]` entry point. Nothing later depends on this task.

- [ ] **Step 1: Implement `AgentDocsScaffolder` in `Editor/Tooling/AgentDocsScaffolder.cs`**

```csharp
[MenuItem("Tools/HamerSoft/Pickle/Scaffold Agent Docs")]
private static void Scaffold()
{
    var projectRoot = Path.GetDirectoryName(Application.dataPath);
    var agentsMdPath = Path.Combine(projectRoot, "AGENTS.md");
    var result = AgentDocsWriter.WriteAgentsSection(agentsMdPath, AgentDocsContent.AgentsSectionBody);
    // log Created/Updated vs. Ambiguous (Debug.LogError on Ambiguous, naming agentsMdPath), matching DryRunMenu's Debug.Log/LogError precedent
    var skillRoot = Path.Combine(projectRoot, ".claude", "skills", "pickle-bdd");
    AgentDocsWriter.WriteSkillFiles(skillRoot, AgentDocsContent.SkillFiles);
    // Debug.Log a one-line summary naming skillRoot
}
```

- [ ] **Step 2: Manually verify in the Editor**

Open this package in Unity, run **Tools → HamerSoft → Pickle → Scaffold Agent Docs** against a scratch consumer project (or this repo's own root, then revert): confirm `AGENTS.md` gets the block and `.claude/skills/pickle-bdd/{SKILL.md,references/*.md}` are written; run the menu item a second time and confirm `AGENTS.md`'s block updates in place without duplicating.

- [ ] **Step 3: Update `README.md`**

Add one bullet near the existing "A dry-run mode (`Tools/HamerSoft/Pickle/Dry Run`...)" bullet: `**Agent-facing docs** (`Tools/HamerSoft/Pickle/Scaffold Agent Docs`) writes a vendor-neutral AGENTS.md section plus a Claude Code skill (`.claude/skills/pickle-bdd/`) into your project, so a coding agent can write and run Pickle scenarios on its own.`

- [ ] **Step 4: Write `docs/adr/0038-scaffold-agent-docs-and-claude-code-skill.md`**

Follow the shape of `docs/adr/0030-dry-run-mode.md` (Status/Date/Context/Decision/Consequences/References). Context: the Phase 2 brainstorm redefinition (board card, `docs/superpowers/plans/.../phase-2...` if applicable) and the three linked cards. Decision: the marker format (`AgentDocsMerge`'s `BeginMarker`/`EndMarker`, replace-in-place vs. append vs. ambiguous-bail), the AGENTS.md/skill split and why CliCommands content is deferred. Reference this plan file and the board card.

- [ ] **Step 5: Add the `0038` row to `docs/adr/README.md`**

Same table format as the existing rows; status `Accepted`.

- [ ] **Step 6: Commit**

```bash
git add Editor/Tooling/AgentDocsScaffolder.cs Editor/Tooling/AgentDocsScaffolder.cs.meta README.md docs/adr/0038-scaffold-agent-docs-and-claude-code-skill.md docs/adr/0038-scaffold-agent-docs-and-claude-code-skill.md.meta docs/adr/README.md
git commit -m "feat: add Scaffold Agent Docs menu item, README and ADR"
```

---

## Self-Review

1. **Spec coverage:** AGENTS.md section (Task 3/4), Claude Code skill + reference files (Task 3/4), idempotent rewrite (Task 1/2), new menu item under `Tools/HamerSoft/Pickle/` (Task 4), vendor-neutral split (Task 3, tested) — all covered. Both open questions from the card are resolved: marker/delimiter format is `AgentDocsMerge`'s literal `BEGIN`/`END` HTML-comment pair with bail-on-ambiguous (closest available match to the `unity skill install` Codex precedent, which only documents "detect one block, strip it, bail if more than one" with no public marker literal to copy); CliCommand content is explicitly deferred (Global Constraints).
2. **Step scan:** each test step gives exact assertions/values; each code step gives the exact signature and, where an algorithm is genuinely open (regex-based span replacement in Task 1, prose content in Task 3), says so explicitly rather than leaving it merely implied.
3. **Type consistency:** `AgentDocsMergeResult`/`AgentDocsMergeStatus` (Task 1) are reused unchanged by `AgentDocsWriter` (Task 2) and `AgentDocsScaffolder` (Task 4); `AgentDocsContent.AgentsSectionBody`/`SkillFiles` (Task 3) are consumed unchanged by `AgentDocsScaffolder` (Task 4) — no renames across tasks.
4. **Review Focus:** all five items map to a test — missing file (`WriteAgentsSection_FileMissing_CreatesFileWithBlock`), preserved unrelated content (`WriteAgentsSection_FileExistsWithUnrelatedContent_PreservesIt`), idempotency (`WriteAgentsSection_RunTwice_DoesNotDuplicateBlock` / `Merge_RunningTwice_IsIdempotent`), ambiguous double-block (`Merge_TwoExistingBlocks_IsAmbiguous_LeavesContentUnchanged` / `WriteAgentsSection_AmbiguousExistingFile_DoesNotModifyFile`), vendor-neutral leakage (`AgentsSectionBody_IsVendorNeutral`).
5. **Proportion:** four small tasks, each independently testable; content prose is described by required topics rather than transcribed in full, since the prose itself is the deliverable, not a decision the plan needs to pin.
