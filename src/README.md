# maidit-k v1.0.7 source

maidit-k is kioesac's personal version of Majdata v4.3.1, adding mine notes, touch slides, individual slide chain duration previews, viewer background settings, a scrolling preview, and a syntax check. See the [project README](../README.md) for downloads and features, and `../update-log.txt`, `../MINE-NOTES.txt`, `../TOUCH-SLIDES.txt`, and `../PREVIEW-BAR.txt` for credits and usage.

This folder contains the source for all maidit-k changes to the supplied compiled editor and viewer. The unmodified Majdata application and old update archives are not included.

- `PatchMajdata.cs`: applies editor/viewer assembly edits for mine parsing, independent flags, sounds, visual hooks, waveform drawing, the background settings, playback timing, the update check, and the maidit-k title.
- `MineRuntime.cs`: mine and break touch appearance, guides, hit effects, completion, cleanup, and autoplay counting. Avoided mines fade out here, and touched ones go off. Also the separate timer rings of touch holds and the order of moving slide stars. Slide tracing and hold glow use the viewer's existing animation.
- `PreviewBar.cs`: gray audio waveform and individual slide chain duration spans. Shared timing uses the prefab child counts captured from this viewer.
- `SlidePath.cs`: the parts of a slide text and the arrows of touch slides. Compiled into both DLLs.
- `Autoplay.cs`: what the player touches in a chart, and which mines that sets off. It holds a table of the sensors under Majdata's slides, taken from the viewer. Compiled into both DLLs.
- `ViewerAutoplay.cs`: the counts, combo, and MIN line of the viewer with mines, and the fading. Compiled into `MajdataMineRuntime.dll`.
- `ViewerTouchSlide.cs`: builds touch slides and their start in the viewer. Compiled into `MajdataMineRuntime.dll`.
- `EditorOptions.cs`: the settings window rows for `Video fills whole window`, `Green outside (chroma key)`, `Show video only when recording`, `Show sensors`, `Touched sensors light up`, `Autoplay avoids mines`, `Small touch fireworks`, `Background Dim (inside)`, and `Background Dim (outside)`. Compiled into `MajdataPreview.dll`.
- `EditorHooks.cs`: sends the scroll position to the viewer, reads the clock once the music moves, and adds the Make Mine, Syntax Check, and Mine Check menu items. It also remembers the chart text and its notes between two changes. Compiled into `MajdataPreview.dll`, like the next eight.
- `ExportRange.cs`: the window before a video export, with the start and end time, size, and frame rate.
- `ExportProgress.cs`: the window during a video export, with the progress, the time left, and Cancel.
- `ExportSound.cs`: mixes the sound of an exported video.
- `MineCheck.cs`: the list of the Mine Check window, and the impossible note check without mines.
- `EditorText.cs`: the English, Chinese, and Japanese wording of messages.
- `MineToggle.cs`: turns selected notes into mines and back.
- `Updater.cs`: downloads the newest GitHub release, compares it with its checksum, and installs it. A release needs a ZIP with a `maidit-k` folder in it.
- `SyntaxChecker.cs`: finds broken notes and shows them in the Syntax Check window.
- `ViewerBackground.cs`: the window fill, the green outside, inside and outside dims, and the black outline on the score and time text. Compiled into `MajdataMineRuntime.dll`.
- `ViewerScrub.cs`: draws the chart at one moment, without playing it, and glides between moments, for the editor's scrub request. Compiled into `MajdataMineRuntime.dll`.
- `ViewerIdle.cs`: switches off notes that are not due yet, and lets the viewer rest while nothing moves or glows. Compiled into `MajdataMineRuntime.dll`, like the next three.
- `ViewerSensors.cs`: draws the touch sensors, and lights up those `Autoplay.cs` finds.
- `ViewerFirework.cs`: draws the fireworks of touches and touch holds.
- `ViewerHanabi.cs`: the big firework, ported from Web Mai Chart X.
- `ViewerExport.cs`: records the video, or a part of it, in its own size and frame rate, and tells the editor how far it is.
- `Build.ps1`: compiles these components, writes the encoder settings to `ffarguments.txt`, and applies the patch to the exact unmodified v4.3.1 input assemblies.
- `VerifyEditor.cs`: parser, sound, JSON, JIT, waveform color, chain timing, mine check, and export sound regression checks.
- `VerifyMineToggle.cs`: checks for the mine shortcut and the wording.
- `VerifySyntax.cs`: compares the syntax checker with the parser of the app.
- `VerifyUpdater.cs`: checks downloading and installing an update with a local server in a temporary folder.
- `VerifyEditorUi.cs` and `Verify-EditorUi.ps1`: test the renamed launcher, title, chart opening, audio, waveform pixels, segment rows, switching, resizing, zoom, scrolling, music timing, the mine key, the syntax and mine windows, and the settings window in a temporary copy.
- `VerifyViewer.cs` and `Verify-Viewer.ps1`: test mine effects, smooth/stepped tracing, chain completion, counts, seeking, window fill, dims, text outline, late openings, scrubbing, the video setting, touch slides, the sensors, avoided and touched mines, fireworks, cancelled exports, the green outside, and sleeping notes in a temporary Unity copy.
- `Mono.Cecil.dll`: Mono.Cecil 0.11.6, used only for building and verification; see `LICENSE_Mono.Cecil.txt`.
- `VALIDATION.txt`: validation results and practical limits.

## Rebuilding

Use Windows with the .NET 6.0.36 and Windows Desktop 6.0.36 runtimes. Unpack [Microsoft.Net.Compilers.Toolset 4.8.0](https://www.nuget.org/packages/Microsoft.Net.Compilers.Toolset/4.8.0) to `%LOCALAPPDATA%\maidit-k\tools\roslyn`, or supply `-ToolsDirectory` pointing to a folder with that `roslyn` subfolder. All three scripts accept `-ToolsDirectory`.

The application ZIP includes `Mono.Cecil.dll` for local builds. Source checkouts exclude this binary; unpack [Mono.Cecil 0.11.6](https://www.nuget.org/packages/Mono.Cecil/0.11.6) and copy its `lib/net40/Mono.Cecil.dll` beside these scripts. The MIT license is in `LICENSE_Mono.Cecil.txt`.

For a source checkout, extract the complete maidit-k application ZIP to a separate folder. Pass that folder as `-AppDirectory` when building or running either verifier. The default is the parent of this `src` folder, which works inside the complete application. The base application, Unity libraries, and runtime assets are required; these sources alone cannot rebuild the upstream application.

Provide the unmodified Majdata v4.3.1 application directory as `-OriginalDirectory`. It must contain these exact files from the build maidit-k was based on:

```text
MajdataEdit.dll
  SHA-256: 29580017985FAC05FFD6B30FC530C5578BE80AE80405BBB9C3EFD9216AA66C7D
MajdataView_Data/Managed/Assembly-CSharp.dll
  SHA-256: 3C1969A32D7191367218D4CC20DA290EE5BEA88BFF9FA14EFBD12C544A8F4E6B
```

The script rejects other inputs before modifying the application. The original binaries are deliberately excluded from this release; obtain that v4.3.1 build separately if rebuilding.

Run from this folder:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\Build.ps1" -OriginalDirectory "C:\path\to\original-v4.3.1" -AppDirectory "C:\path\to\maidit-k" -Verify
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\Verify-EditorUi.ps1" -AppDirectory "C:\path\to\maidit-k"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\Verify-Viewer.ps1" -AppDirectory "C:\path\to\maidit-k" -Graphics
```

Run the UI and viewer checks sequentially. Test copies, charts, logs, and captures go under `%LOCALAPPDATA%\Temp\maidit-k`. Verification hooks are applied only to those copies. Build/test outputs are not needed to run maidit-k and are excluded from Git. The editor assembly identity and internal Majdata filenames remain compatible with the original resource and viewer loaders; the launcher is `maidit-k.exe`.

## Credits and license

Original editor and viewer by [LingFeng-bbben and contributors](https://github.com/LingFeng-bbben/MajdataView), with [MajdataEdit](https://github.com/LingFeng-bbben/MajdataEdit).

Mine syntax, PNG artwork, and preview style follow [Susuy0725/web-mai-chart-x](https://github.com/Susuy0725/web-mai-chart-x), reference commit `3abe02584637f6b40dc1df8b190df89265d65648`. Since maidit-k v1.0.3 the mine PNGs are Majdata's break pictures and the break touch pictures in other colors, and its normal slide and wifi pictures in purple. `Mine.png` and `Hold_Mine_End.png` are recolored originals, and `hold_mine_on.png` is an unchanged original. `mine_miss.png` was drawn for v1.0.6. The `touch*_break*.png` pictures without `mine` in their name are Majdata's touch pictures with the colors of its `tap_break.png`.

New source here is GPL-3.0-or-later. `ViewerHanabi.cs` is GPL-3.0: it is a C# port of `richHanabi` in `Scripts/render/simaiRenderer.js` of Web Mai Chart X, commit `70fecdd07c529c492f22540ce1a6013f6bfe49b5`, and draws Majdata's own ball and star pictures. The application folder includes `LICENSE`, the same GPL-3.0 text MajdataEdit and Web Mai Chart X use; keep it and the upstream credits.
