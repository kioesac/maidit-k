# Graph Report - maidit-k  (2026-12-13)

## Corpus Check
- Scoped to 9 custom source files (~7,840 words). This small corpus fits in one context window; the graph was requested as a project navigation aid.

## Summary
- 143 nodes · 296 edges · 10 communities (6 shown, 4 thin omitted)
- Extraction: 99% EXTRACTED · 1% INFERRED · 0% AMBIGUOUS · INFERRED: 4 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output (local code extraction; no model/API calls)
- Portable JSON preserves all 298 relationship records. Clustering and the HTML use 296 unique node pairs.

## Community Hubs (Navigation)
- Editor and viewer patching
- Unity playback verification
- Mine appearance and lifecycle
- Editor window verification
- Parsing and timing verification
- Waveform and chain preview

## God Nodes (most connected - your core abstractions)
1. `PatchMajdata` - 20 edges
2. `MajdataMineRuntime` - 19 edges
3. `VerifyViewer` - 16 edges
4. `VerifyEditorUi` - 12 edges
5. `Editor` - 9 edges
6. `VerifyEditor` - 8 edges
7. `MajdataPreviewBar` - 8 edges
8. `MineState` - 3 edges
9. `Segment` - 2 edges

## Surprising Connections (you probably didn't know these)
- `MajdataMineRuntime` --references--> `AudioTimeProvider`  [EXTRACTED]
  src/MineRuntime.cs →   _Bridges community 3 → community 2_
- `MajdataMineRuntime` --references--> `Dictionary`  [EXTRACTED]
  src/MineRuntime.cs →   _Bridges community 3 → community 5_
- `Editor` --references--> `Type`  [EXTRACTED]
  src/VerifyEditor.cs →   _Bridges community 5 → community 4_

## Import Cycles
- None detected.

## Communities (10 total, 4 thin omitted)

### Community 1 - "Editor and viewer patching"
Cohesion: 0.23
Nodes (1): PatchMajdata

### Community 2 - "Unity playback verification"
Cohesion: 0.14
Nodes (1): VerifyViewer

### Community 3 - "Mine appearance and lifecycle"
Cohesion: 0.22
Nodes (2): MajdataMineRuntime, MineState

### Community 4 - "Editor window verification"
Cohesion: 0.22
Nodes (1): VerifyEditorUi

### Community 5 - "Parsing and timing verification"
Cohesion: 0.32
Nodes (2): VerifyEditor, Editor

### Community 6 - "Waveform and chain preview"
Cohesion: 0.25
Nodes (2): MajdataPreviewBar, Segment

## Knowledge Gaps
- **4 thin communities (<1 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `MajdataMineRuntime` connect `Mine appearance and lifecycle` to `Unity playback verification`, `Parsing and timing verification`?**
  _High betweenness centrality (0.001) - this node is a cross-community bridge._
- **Should `Files and framework imports` be split into smaller, more focused modules?**
  _Cohesion score 0.11375661375661375 - nodes in this community are weakly interconnected._
- **Should `Unity playback verification` be split into smaller, more focused modules?**
  _Cohesion score 0.14492753623188406 - nodes in this community are weakly interconnected._
## Scope and graph health

- Six C# files have symbol and call/reference extraction. Three PowerShell scripts contain top-level commands and appear as file nodes only; their command flow is not modeled.
- External Unity, Majdata, .NET, and Mono.Cecil references are included as references, without indexing their binaries. Dynamic IL hooks and reflection calls are not a complete runtime call graph.
- The graph excludes runtime files, charts, personal settings/autosaves, documentation interpretation, and Graphify caches.
- No missing or dangling endpoints were found. Diagnostic warning: one self edge represents the intentional recursive call in `PatchMajdata.AllTypes` at `src/PatchMajdata.cs:L19`. Two node pairs have multiple relation types; all records are retained in `graph.json`, while the simple analysis/HTML merges each pair.
- Four parser-resolved call edges are marked INFERRED with confidence 0.85; they are not semantic model output.
- Only `graph.json`, `graph.html`, and `GRAPH_REPORT.md` are intended for Git. The project's `.gitignore` excludes this folder's local state and caches.
