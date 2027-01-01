# Graph Report - maidit-k  (2027-01-02)

## Corpus Check
- cluster-only mode — file stats not available

## Summary
- 803 nodes · 2659 edges · 18 communities (8 shown, 10 thin omitted)
- Extraction: 99% EXTRACTED · 1% INFERRED · 0% AMBIGUOUS · INFERRED: 33 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `07372702`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- Unity playback verification
- Files, framework imports, and export sound
- Settings window and editor window verification
- Window background and text outline
- Editor and viewer patching
- Mine shortcut verification
- Fireworks and sensors
- Syntax rules and their verification
- Editor hooks, export window, and message wording
- Preview bar and parsing verification
- Updater and export range
- Slide paths, touch slides, autoplay, and Mine Check
- Preview bar
- Mine playback, scrolling, and resting viewer
- Video export and its progress window

## God Nodes (most connected - your core abstractions)
1. `VerifyViewer` - 84 edges
2. `ViewerFirework` - 54 edges
3. `VerifyEditorUi` - 51 edges
4. `MajdataMineRuntime` - 38 edges
5. `ViewerBackground` - 37 edges
6. `MajdataEditorHooks` - 34 edges
7. `PatchMajdata` - 30 edges
8. `Checker` - 28 edges
9. `MajdataSlidePath` - 26 edges
10. `ViewerScrub` - 24 edges

## Surprising Connections (you probably didn't know these)
- `VerifyViewer` --references--> `GameObject`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 17_
- `VerifyViewer` --references--> `List`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 12_
- `VerifyViewer` --references--> `RenderTexture`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 18_
- `Shape` --references--> `Color`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 7_
- `Editor` --references--> `Assembly`  [EXTRACTED]
  src/VerifyEditor.cs →   _Bridges community 10 → community 5_

## Import Cycles
- None detected.

## Communities (18 total, 10 thin omitted)

### Community 0 - "Unity playback verification"
Cohesion: 0.08
Nodes (4): VerifyViewer, Burst, Shape, ViewerFade

### Community 2 - "Settings window and editor window verification"
Cohesion: 0.08
Nodes (6): MajdataEditorOptions, MajdataSyntaxWindow, Row, View, VerifyEditorUi, Request

### Community 5 - "Mine shortcut verification"
Cohesion: 0.30
Nodes (3): VerifyMineToggle, Parsed, IsMine

### Community 7 - "Fireworks and sensors"
Cohesion: 0.12
Nodes (5): ViewerFirework, Show, Spot, Star, ViewerSensors

### Community 8 - "Syntax rules and their verification"
Cohesion: 0.12
Nodes (4): MajdataSyntaxChecker, Checker, SyntaxProblem, VerifySyntax

### Community 11 - "Updater and export range"
Cohesion: 0.08
Nodes (4): MajdataText, MajdataExportRange, MajdataUpdater, VerifyUpdater

### Community 12 - "Slide paths, touch slides, autoplay, and Mine Check"
Cohesion: 0.05
Nodes (15): MajdataAutoplay, Mine, GoesOff, Press, MajdataLastChart, MajdataMineCheck, MajdataMineToggle, Part (+7 more)

### Community 17 - "Mine playback, scrolling, and resting viewer"
Cohesion: 0.05
Nodes (10): MajdataMineRuntime, MineState, ViewerAutoplay, Hit, IsMiss, Plan, ViewerIdle, ViewerScrub (+2 more)

## Knowledge Gaps
- **3 isolated node(s):** `GoesOff`, `Plan`, `IsMine`
  These have ≤1 connection - possible missing edges. (Counts symbols only; 74 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **10 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `ViewerFirework` connect `Fireworks and sensors` to `Unity playback verification`, `Mine playback, scrolling, and resting viewer`, `Window background and text outline`, `Slide paths, touch slides, autoplay, and Mine Check`?**
  _High betweenness centrality (0.001) - this node is a cross-community bridge._
- **What connects `GoesOff`, `Plan`, `IsMine` to the rest of the system?**
  _3 weakly-connected nodes found - possible missing edges._
- **Should `Unity playback verification` be split into smaller, more focused modules?**
  _Cohesion score 0.08239891267414204 - nodes in this community are weakly interconnected._
- **Why does `Checker` connect `Syntax rules and their verification` to `Slide paths, touch slides, autoplay, and Mine Check`?**
  _High betweenness centrality (0.001) - this node is a cross-community bridge._
- **Should `Files, framework imports, and export sound` be split into smaller, more focused modules?**
  _Cohesion score 0.07467630231857875 - nodes in this community are weakly interconnected._
- **Why does `MajdataAutoplay` connect `Slide paths, touch slides, autoplay, and Mine Check` to `Unity playback verification`, `Updater and export range`?**
  _High betweenness centrality (0.000) - this node is a cross-community bridge._
- **Should `Settings window and editor window verification` be split into smaller, more focused modules?**
  _Cohesion score 0.0772520716385993 - nodes in this community are weakly interconnected._

## Scope and graph health

- Thirty C# files have symbol and call/reference extraction. Three PowerShell scripts contain top-level commands and appear as file nodes only; their command flow is not modeled.
- External Unity, Majdata, .NET, and Mono.Cecil references are included as references, without indexing their binaries. Dynamic IL hooks and reflection calls are not a complete runtime call graph.
- The graph excludes runtime files, charts, personal settings/autosaves, documentation interpretation, and Graphify caches.
- 33 parser-resolved call edges are marked INFERRED with confidence 0.85; they are not semantic model output.
- Only `graph.json`, `graph.html`, `graph.png`, and `GRAPH_REPORT.md` are intended for Git. The project's `.gitignore` excludes this folder's local state and caches.
