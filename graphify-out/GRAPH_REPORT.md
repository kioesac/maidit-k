# Graph Report - maidit-k  (2027-01-01)

## Corpus Check
- cluster-only mode — file stats not available

## Summary
- 711 nodes · 2275 edges · 18 communities (8 shown, 10 thin omitted)
- Extraction: 99% EXTRACTED · 1% INFERRED · 0% AMBIGUOUS · INFERRED: 23 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `0ffaba4a`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- Unity playback verification
- Files, framework imports, and export sound
- Settings window and editor window verification
- Window background and text outline
- Editor and viewer patching
- Mine shortcut verification
- Scrolling and resting viewer
- Syntax rules and their verification
- Editor hooks, export window, and message wording
- Preview bar and parsing verification
- Updater
- Slide paths, touch slides, autoplay, and Mine Check
- Preview bar and sensors
- Mine playback and avoided mines
- Video export

## God Nodes (most connected - your core abstractions)
1. `VerifyViewer` - 75 edges
2. `VerifyEditorUi` - 46 edges
3. `MajdataMineRuntime` - 34 edges
4. `ViewerBackground` - 34 edges
5. `MajdataEditorHooks` - 33 edges
6. `PatchMajdata` - 30 edges
7. `Checker` - 28 edges
8. `MajdataSlidePath` - 26 edges
9. `ViewerScrub` - 23 edges
10. `MajdataAutoplay` - 21 edges

## Surprising Connections (you probably didn't know these)
- `ViewerAutoplay` --references--> `MajdataAutoplay`  [EXTRACTED]
  src/ViewerAutoplay.cs → src/Autoplay.cs

## Import Cycles
- None detected.

## Communities (18 total, 10 thin omitted)

### Community 0 - "Unity playback verification"
Cohesion: 0.09
Nodes (3): VerifyViewer, Shape, ViewerFade

### Community 2 - "Settings window and editor window verification"
Cohesion: 0.08
Nodes (6): MajdataEditorOptions, MajdataSyntaxWindow, Row, View, VerifyEditorUi, Request

### Community 5 - "Mine shortcut verification"
Cohesion: 0.30
Nodes (3): VerifyMineToggle, Parsed, IsMine

### Community 6 - "Scrolling and resting viewer"
Cohesion: 0.12
Nodes (4): ViewerIdle, ViewerScrub, Point, Request

### Community 8 - "Syntax rules and their verification"
Cohesion: 0.12
Nodes (4): MajdataSyntaxChecker, Checker, SyntaxProblem, VerifySyntax

### Community 9 - "Editor hooks, export window, and message wording"
Cohesion: 0.07
Nodes (3): MajdataEditorHooks, MajdataText, MajdataExportRange

### Community 12 - "Slide paths, touch slides, autoplay, and Mine Check"
Cohesion: 0.05
Nodes (14): MajdataAutoplay, Mine, GoesOff, Press, MajdataLastChart, MajdataMineCheck, MajdataMineToggle, Part (+6 more)

### Community 17 - "Mine playback and avoided mines"
Cohesion: 0.11
Nodes (6): MajdataMineRuntime, MineState, ViewerAutoplay, Hit, IsMiss, Plan

## Knowledge Gaps
- **3 isolated node(s):** `GoesOff`, `Plan`, `IsMine`
  These have ≤1 connection - possible missing edges. (Counts symbols only; 76 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **10 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `Checker` connect `Syntax rules and their verification` to `Slide paths, touch slides, autoplay, and Mine Check`?**
  _High betweenness centrality (0.001) - this node is a cross-community bridge._
- **What connects `GoesOff`, `Plan`, `IsMine` to the rest of the system?**
  _3 weakly-connected nodes found - possible missing edges._
- **Should `Unity playback verification` be split into smaller, more focused modules?**
  _Cohesion score 0.09304029304029304 - nodes in this community are weakly interconnected._
- **Why does `MajdataAutoplay` connect `Slide paths, touch slides, autoplay, and Mine Check` to `Unity playback verification`, `Editor hooks, export window, and message wording`?**
  _High betweenness centrality (0.001) - this node is a cross-community bridge._
- **Should `Files, framework imports, and export sound` be split into smaller, more focused modules?**
  _Cohesion score 0.07659007659007659 - nodes in this community are weakly interconnected._
- **Why does `ViewerSensors` connect `Preview bar and sensors` to `Unity playback verification`, `Scrolling and resting viewer`?**
  _High betweenness centrality (0.000) - this node is a cross-community bridge._
- **Should `Settings window and editor window verification` be split into smaller, more focused modules?**
  _Cohesion score 0.07879746835443038 - nodes in this community are weakly interconnected._

## Scope and graph health

- Twenty-seven C# files have symbol and call/reference extraction. Three PowerShell scripts contain top-level commands and appear as file nodes only; their command flow is not modeled.
- External Unity, Majdata, .NET, and Mono.Cecil references are included as references, without indexing their binaries. Dynamic IL hooks and reflection calls are not a complete runtime call graph.
- The graph excludes runtime files, charts, personal settings/autosaves, documentation interpretation, and Graphify caches.
- 23 parser-resolved call edges are marked INFERRED with confidence 0.85; they are not semantic model output.
- Only `graph.json`, `graph.html`, `graph.png`, and `GRAPH_REPORT.md` are intended for Git. The project's `.gitignore` excludes this folder's local state and caches.
