# maidit-k

**v1.0.0 — Mine Notes & Slide Chain Preview**

maidit-k is kioesac's personal customization of **Majdata v4.3.1**, made for my own preferences, settings, and chart editing. Free to use.

## Download and run

[Download maidit-k-v1.0.0.zip](https://github.com/kioesac/maidit-k/releases/download/v1.0.0/maidit-k-v1.0.0.zip), extract the whole folder, and run **`maidit-k.exe`** on Windows. Keep the included DLLs, skins, viewer data, and runtime folders together. The editor requires the .NET 6 Windows Desktop Runtime.

The repository contains the custom source, mine artwork, documentation, and code graph. The application ZIP includes the compiled editor and Unity viewer. A source checkout alone is not a runnable application.

## Features

- Mine taps, holds, touches, touch holds, stars, slides, slide chains, and wifi slides.
- Independent mine flags for star heads and slide paths, with `m` before or after duration brackets.
- Mine artwork with normal visual hit effects, hold glow, and slide tracing.
- A muted gray audio waveform and separate duration spans for every slide chain segment.
- Fixes for waveform drawing, mine completion, autoplay counting, and cleanup after seeking.

Examples:

```text
1m                    Mine tap
1m-5[4:1]             Mine head with a normal slide path
1-5[4:1]m             Normal head with a mine slide path
1-5m[4:1]             The same mine path modifier before its duration
(170){8}7^6s2^3[8:3],  A three-segment chain preview
```

Read [about-this.txt](about-this.txt), [update-log.txt](update-log.txt), [MINE-NOTES.txt](MINE-NOTES.txt), and [PREVIEW-BAR.txt](PREVIEW-BAR.txt).

This version provides autoplay preview. Interactive mine avoidance/input judgment has not been added. Shared chain timing is calibrated to the supplied v4.3.1 viewer.

## Source and validation

The custom changes are in [src/](src/). This project patches the supplied managed assemblies; it is not the complete upstream Majdata or Unity source tree. See [src/README.md](src/README.md) for dependencies, exact base assembly hashes, build commands, and verification.

The release passed **1,274 editor checks, 41 real editor UI checks, and 132 Unity viewer checks**. Details are in [src/VALIDATION.txt](src/VALIDATION.txt).

The [Graphify report](graphify-out/GRAPH_REPORT.md) and [graph data](graphify-out/graph.json) describe the custom source. Download and open [graph.html](graphify-out/graph.html) locally for the interactive view; GitHub displays HTML as source. The graph covers C# and PowerShell files, with references to external APIs; it does not index the compiled application, charts, or personal autosaves.

To regenerate the graph with Graphify installed, run from the repository root:

```powershell
graphify extract . --code-only
graphify export html
```

## Before uploading

Commit the source, mine artwork, documentation, licenses, and the three public files in `graphify-out/`. The included `.gitignore` excludes local app binaries, settings, autosaves, build outputs, archives, and Graphify caches. It keeps `src/Mono.Cecil.dll` local; contributors obtain that dependency from NuGet as described in the build guide.

Attach the complete application ZIP to a GitHub Release tagged **`v1.0.0`**. Keep your `.autosave/` folder local. If using GitHub's browser uploader, use the contents of the prepared source ZIP rather than dragging the whole runnable application folder; the browser uploader does not apply `.gitignore` rules.

## Credits and license

- **Majdata — LingFeng-bbben and contributors:** [MajdataEdit](https://github.com/LingFeng-bbben/MajdataEdit) and [MajdataView](https://github.com/LingFeng-bbben/MajdataView), the original editor and viewer.
- **Web Mai Chart X — Susuy0725 and contributors:** [web-mai-chart-x](https://github.com/Susuy0725/web-mai-chart-x), the reference for mine syntax, mine artwork, and the preview style. Reference commit: `3abe02584637f6b40dc1df8b190df89265d65648`.

Custom source is **GPL-3.0-or-later**; see [LICENSE](LICENSE). Preserve the upstream notices in [LICENSE_MajdataEdit](LICENSE_MajdataEdit), [LICENSE_web-mai-chart-x](LICENSE_web-mai-chart-x), and [src/LICENSE_Mono.Cecil.txt](src/LICENSE_Mono.Cecil.txt).
