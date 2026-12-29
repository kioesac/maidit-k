# Graph Report - maidit-k  (2026-12-29)

## Corpus Check
- cluster-only mode — file stats not available

## Summary
- 612 nodes · 1898 edges · 19 communities (7 shown, 12 thin omitted)
- Extraction: 99% EXTRACTED · 1% INFERRED · 0% AMBIGUOUS · INFERRED: 10 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `027d7d6e`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- Unity playback verification
- Settings window and editor window verification
- Window background and text outline
- Editor and viewer patching
- Mine shortcut verification
- Drawing the chart while scrolling, resting viewer
- Syntax verification and syntax window
- Syntax rules
- Editor hooks and mine shortcut
- Preview bar and parsing verification
- Updater
- Slide paths, touch slides, and sensors
- Preview bar, export window, and message wording
- Mine playback
- Video export

## God Nodes (most connected - your core abstractions)
1. `VerifyViewer` - 67 edges
2. `VerifyEditorUi` - 43 edges
3. `ViewerBackground` - 34 edges
4. `PatchMajdata` - 28 edges
5. `Checker` - 28 edges
6. `MajdataSlidePath` - 26 edges
7. `MajdataMineRuntime` - 24 edges
8. `ViewerScrub` - 23 edges
9. `ViewerSensors` - 22 edges
10. `VerifySyntax` - 21 edges

## Surprising Connections (you probably didn't know these)
- `VerifyViewer` --references--> `JsonDataLoader`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 12_
- `VerifyViewer` --references--> `RenderTexture`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 18_
- `Shape` --references--> `Color`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 13_
- `Editor` --references--> `Assembly`  [EXTRACTED]
  src/VerifyEditor.cs →   _Bridges community 10 → community 5_
- `MajdataSlidePath` --references--> `Regex`  [EXTRACTED]
  src/SlidePath.cs →   _Bridges community 12 → community 9_

## Import Cycles
- None detected.

## Communities (19 total, 12 thin omitted)

### Community 2 - "Settings window and editor window verification"
Cohesion: 0.10
Nodes (3): MajdataEditorOptions, VerifyEditorUi, Request

### Community 5 - "Mine shortcut verification"
Cohesion: 0.30
Nodes (3): VerifyMineToggle, Parsed, IsMine

### Community 6 - "Drawing the chart while scrolling, resting viewer"
Cohesion: 0.12
Nodes (5): ViewerIdle, ViewerScrub, Hit, Point, Request

### Community 7 - "Syntax verification and syntax window"
Cohesion: 0.14
Nodes (4): MajdataSyntaxChecker, MajdataSyntaxWindow, View, VerifySyntax

### Community 9 - "Editor hooks and mine shortcut"
Cohesion: 0.11
Nodes (3): MajdataEditorHooks, MajdataMineToggle, Part

### Community 12 - "Slide paths, touch slides, and sensors"
Cohesion: 0.07
Nodes (8): MajdataSlidePath, Arrow, Segment, Touches, ViewerSensors, Press, ViewerTouchSlide, First

### Community 13 - "Preview bar, export window, and message wording"
Cohesion: 0.10
Nodes (3): MajdataText, MajdataExportRange, MajdataPreviewBar

## Knowledge Gaps
- **1 isolated node(s):** `IsMine`
  These have ≤1 connection - possible missing edges. (Counts symbols only; 66 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **12 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `Checker` connect `Syntax rules` to `Unity playback verification`?**
  _High betweenness centrality (0.002) - this node is a cross-community bridge._
- **What connects `IsMine` to the rest of the system?**
  _1 weakly-connected nodes found - possible missing edges._
- **Should `Unity playback verification` be split into smaller, more focused modules?**
  _Cohesion score 0.10709876543209877 - nodes in this community are weakly interconnected._
- **Why does `ViewerSensors` connect `Slide paths, touch slides, and sensors` to `Unity playback verification`, `Drawing the chart while scrolling, resting viewer`?**
  _High betweenness centrality (0.001) - this node is a cross-community bridge._
- **Should `Files and framework imports` be split into smaller, more focused modules?**
  _Cohesion score 0.08867427568042142 - nodes in this community are weakly interconnected._
- **Why does `VerifyViewer` connect `Unity playback verification` to `Mine playback`, `Video export`, `Slide paths, touch slides, and sensors`?**
  _High betweenness centrality (0.000) - this node is a cross-community bridge._
- **Should `Settings window and editor window verification` be split into smaller, more focused modules?**
  _Cohesion score 0.10327868852459017 - nodes in this community are weakly interconnected._

## Scope and graph health

- Twenty-three C# files have symbol and call/reference extraction. Three PowerShell scripts contain top-level commands and appear as file nodes only; their command flow is not modeled.
- External Unity, Majdata, .NET, and Mono.Cecil references are included as references, without indexing their binaries. Dynamic IL hooks and reflection calls are not a complete runtime call graph.
- The graph excludes runtime files, charts, personal settings/autosaves, documentation interpretation, and Graphify caches.
- Ten parser-resolved call edges are marked INFERRED with confidence 0.85; they are not semantic model output.
- Only `graph.json`, `graph.html`, `graph.png`, and `GRAPH_REPORT.md` are intended for Git. The project's `.gitignore` excludes this folder's local state and caches.
