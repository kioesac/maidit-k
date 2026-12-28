# Graph Report - maidit-k  (2026-12-28)

## Corpus Check
- cluster-only mode — file stats not available

## Summary
- 455 nodes · 1306 edges · 17 communities (6 shown, 11 thin omitted)
- Extraction: 99% EXTRACTED · 1% INFERRED · 0% AMBIGUOUS · INFERRED: 10 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `e7a7c0f1`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- Unity playback verification
- Settings window and editor window verification
- Mine playback and window background
- Editor and viewer patching
- Mine shortcut and parsing verification
- Drawing the chart while scrolling
- Syntax verification
- Syntax rules
- Editor hooks: scrolling, clock, menus
- Update verification and syntax window
- Updater and message wording
- Mine shortcut and chain preview
- Text outline

## God Nodes (most connected - your core abstractions)
1. `VerifyViewer` - 50 edges
2. `VerifyEditorUi` - 37 edges
3. `ViewerBackground` - 31 edges
4. `Checker` - 27 edges
5. `PatchMajdata` - 26 edges
6. `MajdataMineRuntime` - 23 edges
7. `ViewerScrub` - 21 edges
8. `VerifySyntax` - 20 edges
9. `VerifyMineToggle` - 19 edges
10. `MajdataEditorHooks` - 19 edges

## Surprising Connections (you probably didn't know these)
- `VerifyViewer` --references--> `JsonDataLoader`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 6_
- `Shape` --references--> `Color`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 12_
- `Shape` --references--> `Vector2`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 3_
- `View` --references--> `Func`  [EXTRACTED]
  src/SyntaxChecker.cs →   _Bridges community 10 → community 2_
- `MajdataText` --references--> `Dictionary`  [EXTRACTED]
  src/EditorText.cs →   _Bridges community 11 → community 7_

## Import Cycles
- None detected.

## Communities (17 total, 11 thin omitted)

### Community 2 - "Settings window and editor window verification"
Cohesion: 0.10
Nodes (3): MajdataEditorOptions, VerifyEditorUi, Request

### Community 3 - "Mine playback and window background"
Cohesion: 0.09
Nodes (3): MajdataMineRuntime, MineState, ViewerBackground

### Community 5 - "Mine shortcut and parsing verification"
Cohesion: 0.17
Nodes (5): VerifyEditor, Editor, VerifyMineToggle, Parsed, IsMine

### Community 6 - "Drawing the chart while scrolling"
Cohesion: 0.15
Nodes (4): ViewerScrub, Hit, Point, Request

### Community 10 - "Update verification and syntax window"
Cohesion: 0.15
Nodes (3): MajdataSyntaxWindow, View, VerifyUpdater

### Community 12 - "Mine shortcut and chain preview"
Cohesion: 0.18
Nodes (4): MajdataMineToggle, Part, MajdataPreviewBar, Segment

## Knowledge Gaps
- **1 isolated node(s):** `IsMine`
  These have ≤1 connection - possible missing edges. (Counts symbols only; 55 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **11 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `Checker` connect `Syntax rules` to `Unity playback verification`?**
  _High betweenness centrality (0.003) - this node is a cross-community bridge._
- **What connects `IsMine` to the rest of the system?**
  _1 weakly-connected nodes found - possible missing edges._
- **Should `Unity playback verification` be split into smaller, more focused modules?**
  _Cohesion score 0.12076502732240438 - nodes in this community are weakly interconnected._
- **Why does `VerifyViewer` connect `Unity playback verification` to `Mine playback and window background`, `Drawing the chart while scrolling`?**
  _High betweenness centrality (0.000) - this node is a cross-community bridge._
- **Should `Files and framework imports` be split into smaller, more focused modules?**
  _Cohesion score 0.09437386569872959 - nodes in this community are weakly interconnected._
- **Should `Settings window and editor window verification` be split into smaller, more focused modules?**
  _Cohesion score 0.10159651669085631 - nodes in this community are weakly interconnected._
- **Should `Mine playback and window background` be split into smaller, more focused modules?**
  _Cohesion score 0.09438775510204081 - nodes in this community are weakly interconnected._

## Scope and graph health

- Seventeen C# files have symbol and call/reference extraction. Three PowerShell scripts contain top-level commands and appear as file nodes only; their command flow is not modeled.
- External Unity, Majdata, .NET, and Mono.Cecil references are included as references, without indexing their binaries. Dynamic IL hooks and reflection calls are not a complete runtime call graph.
- The graph excludes runtime files, charts, personal settings/autosaves, documentation interpretation, and Graphify caches.
- Ten parser-resolved call edges are marked INFERRED with confidence 0.85; they are not semantic model output.
- Only `graph.json`, `graph.html`, `graph.png`, and `GRAPH_REPORT.md` are intended for Git. The project's `.gitignore` excludes this folder's local state and caches.
