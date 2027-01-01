# Graph Report - maidit-k  (2027-01-02)

## Corpus Check
- cluster-only mode — file stats not available

## Summary
- 763 nodes · 2469 edges · 19 communities (10 shown, 9 thin omitted)
- Extraction: 99% EXTRACTED · 1% INFERRED · 0% AMBIGUOUS · INFERRED: 21 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `765a5cbf`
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
- Fireworks and sensors
- Syntax rules and their verification
- Editor hooks, export window, and message wording
- Preview bar and parsing verification
- Updater and export range
- Slide paths, touch slides, autoplay, and Mine Check
- Preview bar
- Mine playback and avoided mines
- Video export and its progress window

## God Nodes (most connected - your core abstractions)
1. `VerifyViewer` - 79 edges
2. `VerifyEditorUi` - 49 edges
3. `ViewerBackground` - 37 edges
4. `MajdataMineRuntime` - 36 edges
5. `MajdataEditorHooks` - 34 edges
6. `PatchMajdata` - 30 edges
7. `Checker` - 28 edges
8. `MajdataSlidePath` - 26 edges
9. `ViewerFirework` - 24 edges
10. `ViewerScrub` - 23 edges

## Surprising Connections (you probably didn't know these)
- `ViewerAutoplay` --references--> `MajdataAutoplay`  [EXTRACTED]
  src/ViewerAutoplay.cs → src/Autoplay.cs

## Import Cycles
- None detected.

## Communities (19 total, 9 thin omitted)

### Community 0 - "Unity playback verification"
Cohesion: 0.09
Nodes (3): VerifyViewer, Burst, Shape

### Community 2 - "Settings window and editor window verification"
Cohesion: 0.08
Nodes (6): MajdataEditorOptions, MajdataSyntaxWindow, Row, View, VerifyEditorUi, Request

### Community 5 - "Mine shortcut verification"
Cohesion: 0.30
Nodes (3): VerifyMineToggle, Parsed, IsMine

### Community 6 - "Scrolling and resting viewer"
Cohesion: 0.11
Nodes (4): ViewerIdle, ViewerScrub, Point, Request

### Community 7 - "Fireworks and sensors"
Cohesion: 0.20
Nodes (3): ViewerFirework, Show, ViewerSensors

### Community 8 - "Syntax rules and their verification"
Cohesion: 0.11
Nodes (5): MajdataLastChart, MajdataSyntaxChecker, Checker, SyntaxProblem, VerifySyntax

### Community 9 - "Editor hooks, export window, and message wording"
Cohesion: 0.07
Nodes (4): MajdataEditorHooks, MajdataMineCheck, MajdataMineToggle, Part

### Community 11 - "Updater and export range"
Cohesion: 0.08
Nodes (4): MajdataText, MajdataExportRange, MajdataUpdater, VerifyUpdater

### Community 12 - "Slide paths, touch slides, autoplay, and Mine Check"
Cohesion: 0.07
Nodes (10): MajdataAutoplay, Mine, GoesOff, Press, MajdataSlidePath, Arrow, Segment, Touches (+2 more)

### Community 17 - "Mine playback and avoided mines"
Cohesion: 0.11
Nodes (7): MajdataMineRuntime, MineState, ViewerAutoplay, Hit, IsMiss, Plan, ViewerFade

## Knowledge Gaps
- **3 isolated node(s):** `GoesOff`, `Plan`, `IsMine`
  These have ≤1 connection - possible missing edges. (Counts symbols only; 78 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **9 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `MajdataAutoplay` connect `Slide paths, touch slides, autoplay, and Mine Check` to `Syntax rules and their verification`, `Preview bar`, `Fireworks and sensors`?**
  _High betweenness centrality (0.001) - this node is a cross-community bridge._
- **What connects `GoesOff`, `Plan`, `IsMine` to the rest of the system?**
  _3 weakly-connected nodes found - possible missing edges._
- **Should `Unity playback verification` be split into smaller, more focused modules?**
  _Cohesion score 0.09436215957955088 - nodes in this community are weakly interconnected._
- **Why does `VerifyViewer` connect `Unity playback verification` to `Window background and text outline`, `Scrolling and resting viewer`, `Syntax rules and their verification`, `Slide paths, touch slides, autoplay, and Mine Check`, `Mine playback and avoided mines`, `Video export and its progress window`?**
  _High betweenness centrality (0.000) - this node is a cross-community bridge._
- **Should `Files, framework imports, and export sound` be split into smaller, more focused modules?**
  _Cohesion score 0.07530864197530865 - nodes in this community are weakly interconnected._
- **Should `Settings window and editor window verification` be split into smaller, more focused modules?**
  _Cohesion score 0.07992947399353512 - nodes in this community are weakly interconnected._
- **Should `Window background and text outline` be split into smaller, more focused modules?**
  _Cohesion score 0.1021021021021021 - nodes in this community are weakly interconnected._

## Scope and graph health

- Twenty-nine C# files have symbol and call/reference extraction. Three PowerShell scripts contain top-level commands and appear as file nodes only; their command flow is not modeled.
- External Unity, Majdata, .NET, and Mono.Cecil references are included as references, without indexing their binaries. Dynamic IL hooks and reflection calls are not a complete runtime call graph.
- The graph excludes runtime files, charts, personal settings/autosaves, documentation interpretation, and Graphify caches.
- 21 parser-resolved call edges are marked INFERRED with confidence 0.85; they are not semantic model output.
- Only `graph.json`, `graph.html`, `graph.png`, and `GRAPH_REPORT.md` are intended for Git. The project's `.gitignore` excludes this folder's local state and caches.
