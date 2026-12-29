# Graph Report - maidit-k  (2026-12-29)

## Corpus Check
- cluster-only mode — file stats not available

## Summary
- 528 nodes · 1605 edges · 17 communities (6 shown, 11 thin omitted)
- Extraction: 99% EXTRACTED · 1% INFERRED · 0% AMBIGUOUS · INFERRED: 10 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `06198708`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- Unity playback verification
- Settings window and editor window verification
- Window background and text outline
- Editor and viewer patching
- Mine shortcut verification
- Drawing the chart while scrolling, mine playback
- Syntax verification and syntax window
- Syntax rules
- Editor hooks: scrolling, clock, menus
- Preview bar and parsing verification
- Updater and message wording
- Slide paths and mine shortcut
- Touch slides in the viewer

## God Nodes (most connected - your core abstractions)
1. `VerifyViewer` - 59 edges
2. `VerifyEditorUi` - 40 edges
3. `ViewerBackground` - 34 edges
4. `Checker` - 28 edges
5. `PatchMajdata` - 27 edges
6. `MajdataMineRuntime` - 24 edges
7. `MajdataSlidePath` - 23 edges
8. `ViewerScrub` - 21 edges
9. `VerifySyntax` - 21 edges
10. `MajdataEditorHooks` - 21 edges

## Surprising Connections (you probably didn't know these)
- `VerifyViewer` --references--> `JsonDataLoader`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 13_
- `Shape` --references--> `Color`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 10_
- `Shape` --references--> `Vector2`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 3_
- `Editor` --references--> `Assembly`  [EXTRACTED]
  src/VerifyEditor.cs →   _Bridges community 10 → community 5_
- `MajdataText` --references--> `Dictionary`  [EXTRACTED]
  src/EditorText.cs →   _Bridges community 11 → community 10_

## Import Cycles
- None detected.

## Communities (17 total, 11 thin omitted)

### Community 5 - "Mine shortcut verification"
Cohesion: 0.30
Nodes (3): VerifyMineToggle, Parsed, IsMine

### Community 6 - "Drawing the chart while scrolling, mine playback"
Cohesion: 0.10
Nodes (6): MajdataMineRuntime, MineState, ViewerScrub, Hit, Point, Request

### Community 7 - "Syntax verification and syntax window"
Cohesion: 0.14
Nodes (4): MajdataSyntaxChecker, MajdataSyntaxWindow, View, VerifySyntax

### Community 10 - "Preview bar and parsing verification"
Cohesion: 0.19
Nodes (3): MajdataPreviewBar, VerifyEditor, Editor

### Community 11 - "Updater and message wording"
Cohesion: 0.09
Nodes (3): MajdataText, MajdataUpdater, VerifyUpdater

### Community 12 - "Slide paths and mine shortcut"
Cohesion: 0.12
Nodes (6): MajdataMineToggle, Part, MajdataSlidePath, Arrow, Segment, Touches

## Knowledge Gaps
- **1 isolated node(s):** `IsMine`
  These have ≤1 connection - possible missing edges. (Counts symbols only; 60 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **11 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `Checker` connect `Syntax rules` to `Unity playback verification`?**
  _High betweenness centrality (0.003) - this node is a cross-community bridge._
- **What connects `IsMine` to the rest of the system?**
  _1 weakly-connected nodes found - possible missing edges._
- **Should `Unity playback verification` be split into smaller, more focused modules?**
  _Cohesion score 0.12008281573498965 - nodes in this community are weakly interconnected._
- **Why does `VerifyViewer` connect `Unity playback verification` to `Touch slides in the viewer`, `Drawing the chart while scrolling, mine playback`?**
  _High betweenness centrality (0.000) - this node is a cross-community bridge._
- **Should `Files and framework imports` be split into smaller, more focused modules?**
  _Cohesion score 0.09344262295081968 - nodes in this community are weakly interconnected._
- **Why does `MajdataEditorHooks` connect `Editor hooks: scrolling, clock, menus` to `Touch slides in the viewer`?**
  _High betweenness centrality (0.000) - this node is a cross-community bridge._
- **Should `Window background and text outline` be split into smaller, more focused modules?**
  _Cohesion score 0.11229946524064172 - nodes in this community are weakly interconnected._

## Scope and graph health

- Nineteen C# files have symbol and call/reference extraction. Three PowerShell scripts contain top-level commands and appear as file nodes only; their command flow is not modeled.
- External Unity, Majdata, .NET, and Mono.Cecil references are included as references, without indexing their binaries. Dynamic IL hooks and reflection calls are not a complete runtime call graph.
- The graph excludes runtime files, charts, personal settings/autosaves, documentation interpretation, and Graphify caches.
- Ten parser-resolved call edges are marked INFERRED with confidence 0.85; they are not semantic model output.
- Only `graph.json`, `graph.html`, `graph.png`, and `GRAPH_REPORT.md` are intended for Git. The project's `.gitignore` excludes this folder's local state and caches.
