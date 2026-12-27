# Graph Report - maidit-k  (2026-12-27)

## Corpus Check
- Scoped to 11 custom source files. The graph is a project navigation aid.

## Summary
- 222 nodes · 533 edges · 12 communities (0 shown, 12 thin omitted)
- Extraction: 99% EXTRACTED · 1% INFERRED · 0% AMBIGUOUS · INFERRED: 4 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Community Hubs (Navigation)
- Unity playback verification
- Editor window and settings
- Editor and viewer patching
- Mine appearance and lifecycle
- Window background
- Parsing and timing verification
- Waveform and chain preview
- Text outline

## God Nodes (most connected - your core abstractions)
1. `VerifyViewer` - 32 edges
2. `ViewerBackground` - 24 edges
3. `VerifyEditorUi` - 23 edges
4. `PatchMajdata` - 22 edges
5. `MajdataMineRuntime` - 20 edges
6. `Editor` - 9 edges
7. `VerifyEditor` - 8 edges
8. `MajdataPreviewBar` - 8 edges
9. `RoundOutline` - 7 edges
10. `MajdataEditorOptions` - 6 edges

## Surprising Connections (you probably didn't know these)
- `VerifyViewer` --references--> `GameObject`  [EXTRACTED]
  src/VerifyViewer.cs →   _Bridges community 0 → community 4_
- `MajdataMineRuntime` --references--> `Dictionary`  [EXTRACTED]
  src/MineRuntime.cs →   _Bridges community 4 → community 6_
- `MajdataMineRuntime` --references--> `Sprite`  [EXTRACTED]
  src/MineRuntime.cs →   _Bridges community 4 → community 5_
- `ViewerBackground` --references--> `VideoPlayer`  [EXTRACTED]
  src/ViewerBackground.cs →   _Bridges community 5 → community 0_
- `RoundOutline` --references--> `List`  [EXTRACTED]
  src/ViewerBackground.cs →   _Bridges community 8 → community 0_

## Import Cycles
- None detected.

## Communities (12 total, 12 thin omitted)

## Knowledge Gaps
- **12 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `VerifyViewer` connect `Unity playback verification` to `Mine appearance and lifecycle`?**
  _High betweenness centrality (0.001) - this node is a cross-community bridge._
- **Should `Unity playback verification` be split into smaller, more focused modules?**
  _Cohesion score 0.13076923076923078 - nodes in this community are weakly interconnected._
- **Why does `ViewerBackground` connect `Window background` to `Unity playback verification`, `Mine appearance and lifecycle`?**
  _High betweenness centrality (0.001) - this node is a cross-community bridge._
- **Should `Editor window and settings` be split into smaller, more focused modules?**
  _Cohesion score 0.1337126600284495 - nodes in this community are weakly interconnected._
- **Why does `RoundOutline` connect `Text outline` to `Unity playback verification`?**
  _High betweenness centrality (0.001) - this node is a cross-community bridge._
- **Should `Files and framework imports` be split into smaller, more focused modules?**
  _Cohesion score 0.0915915915915916 - nodes in this community are weakly interconnected._

## Scope and graph health

- Eight C# files have symbol and call/reference extraction. Three PowerShell scripts contain top-level commands and appear as file nodes only; their command flow is not modeled.
- External Unity, Majdata, .NET, and Mono.Cecil references are included as references, without indexing their binaries. Dynamic IL hooks and reflection calls are not a complete runtime call graph.
- The graph excludes runtime files, charts, personal settings/autosaves, documentation interpretation, and Graphify caches.
- Four parser-resolved call edges are marked INFERRED with confidence 0.85; they are not semantic model output.
- Only `graph.json`, `graph.html`, and `GRAPH_REPORT.md` are intended for Git. The project's `.gitignore` excludes this folder's local state and caches.
