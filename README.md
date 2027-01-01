# maidit-k

maidit-k is kioesac's customized version of Majdata v4.3.1, a chart editor and viewer for maimai charts. It adds mine notes, an autoplay that avoids them, touch slides, a preview that follows your scrolling, a syntax check, and a background that can fill the whole viewer window. It is free to use.

The current version is v1.0.7. The [update log](update-log.txt) lists what changed.

## Download

1. Install the [.NET 6 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/6.0) for Windows if you do not have it.
2. Download [maidit-k-v1.0.7.zip](https://github.com/kioesac/maidit-k/releases/download/v1.0.7/maidit-k-v1.0.7.zip).
3. Extract the whole folder and keep its files together.
4. Run `maidit-k.exe`.

This repository holds only the source, artwork, and documentation. You need the ZIP to run the program.

### Updating

"Check For Updates" downloads and installs a new release for you, then opens maidit-k again. This works from v1.0.2 on. Your settings and charts stay. The replaced files, such as skins you changed, go to the `previous-version` folder until the next update.

## What it adds to Majdata

### Mine notes

Add a lowercase `m` to turn a note into a mine. This works for taps, holds, touches, touch holds, stars, slides, slide chains, and wifi slides. Mines are purple in the viewer and in the preview bar. A mine is never a break, so `1bm` is the same as `1m`.

```text
1m              Mine tap
1mh[4:1]        Mine hold
1m-5[4:1]       Mine star, normal slide
1-5[4:1]m       Normal star, mine slide
1-5m[4:1]       Same as the line above
```

Select notes and press Ctrl+M to turn them into mines, and press it again to turn them back. To use another key, change `MineKey` in `EditorSetting.json` and restart maidit-k.

[MINE-NOTES.txt](MINE-NOTES.txt) has the full syntax.

The count list of the viewer has its own `MIN` line in charts with mines, such as `MIN: 9 / 13`. The first number is the mines that were avoided.

### Autoplay and mines

Autoplay stays away from mines. An avoided mine fades out. When a slide or another note makes the player touch a mine, the mine goes off, `MISS` appears, the combo starts again at 0, and the score of that mine is lost. This works while you play, scroll, and export.

- A mine goes off when its touch sensor is held. "Show sensors" shows the same sensors.
- A mine hold lights up only while something touches it.
- A mine slide goes off only when the player's hand follows it all the way. Otherwise its arrows stay until the end and then fade out with the star.
- A tap or a hold lets go early when a mine follows on the same button. A slide never does.

Turn off "Autoplay avoids mines" in the editor settings to hit mines like other notes, as in v1.0.4.

### Mine Check

Tools > Mine Check lists the mines the player touches, and what touches them:

```text
Line 12, 0:21.50: 1-5[4:1] touches the mine C
```

Double-click a mine to select its text in the chart.

### Touch slides [EXPERIMENT]

Touch slides are an experiment and may change in a later version. A slide can start, bend, or end on a touch area. The start is a touch note with five parts.

```text
B1-5[4:1]       From touch area B1 to button 5
1-B5[4:1]       From button 1 to touch area B5
1VB73[4:1]      Bends at B7 and ends at button 3
E3>E1[4:1]      Circle from E3 to E1
```

This works with the shapes `-` `v` `V` `<` `>` and `^`. Other maimai chart apps may not open charts with touch slides. [TOUCH-SLIDES.txt](TOUCH-SLIDES.txt) has the full syntax.

### Scrolling preview

Scroll or drag the waveform and the viewer moves to the notes at that moment, without pressing play. Ctrl+click in the chart text does the same.

### Syntax check

The editor counts broken notes while you type. Click the count, or open Tools > Syntax Check, to see what is wrong and on which line:

```text
Line 4: missing "]" in 5h[4:1
```

Double-click a problem to select its text in the chart.

### Sensors

Turn on "Show sensors" in the editor settings to see the touch sensors behind the notes. The ones a player has to touch light up, and the light fades out after the touch. Turn off "Touched sensors light up" to see the sensors without any light. A slide lights every sensor on its way, and always the one closest to its star. Mines light nothing. Exported videos show the sensors too.

### Video export

Export Video asks for these before it starts:

| Choice | What it does |
|---|---|
| Start and End | The part of the song to export, such as `1:05.5`. Leave both empty to export the whole song. `Current position` fills in the time where the editor is. |
| Size | `Same as viewer`, `720p`, or `1080p`. The viewer window can stay small. |
| Frame rate | `60 fps` or `30 fps`. |

maidit-k remembers the size and the frame rate. A window shows the progress and the time left, and its Cancel button stops the export. The old `out.mp4` stays until the new one is finished.

### Touch fireworks

A touch note with `f` ends in the firework of [Web Mai Chart X](https://github.com/Susuy0725/web-mai-chart-x): a bright ball, stars, and fifteen colored rays that turn inside the circle. Notes, slides, and the combo stay in front of it. Two that start together both show, and a later one replaces them. Fireworks show while you play, scroll, and export.

Turn on "Small touch fireworks" in the editor settings for a small colored burst instead. It is about 1.5 times bigger when no other one starts at the same moment, and it can reach past the circle.

### Viewer background

The editor settings window has five background settings. Press Stop and then Play after you change them.

| Setting | What it does |
|---|---|
| Video fills whole window | The chart's video covers the whole viewer window. A chart without a video uses its cover image. This is off by default. |
| Green outside (chroma key) | The area outside the circle is green instead of black, so you can remove it in a video editor and keep the black outline of the texts. Fireworks stay inside the circle. It needs `Video fills whole window` to be off. This is off by default. |
| Show video only when recording | Playing and scrolling show the cover image. Record mode and exported videos show the video. This is off by default. |
| Background Dim (inside) | Darkens the background inside the circle. `0` is full brightness and `1` is black. |
| Background Dim (outside) | Darkens the background outside the circle, on the same scale. It needs `Video fills whole window` to be on. |

### Preview bar

The audio waveform is gray. Each part of a slide chain shows its own duration on the row of its starting button. [PREVIEW-BAR.txt](PREVIEW-BAR.txt) explains the details.

### Viewer fixes

- Touch holds next to each other each show their own timer ring.
- The moving star of a later slide stays on top of earlier ones.
- The notes start together with the music, and jumps in `.mp3` files are exact.

## Limits

The viewer plays charts automatically. It does not judge input, so you cannot practice avoiding mines yourself.

## Source

The changes are in [src/](src/). They patch the compiled Majdata v4.3.1 files, so this repository does not contain the full Majdata source. [src/README.md](src/README.md) explains how to build and test them.

v1.0.7 passed its editor, syntax, editor window, and viewer checks. [src/VALIDATION.txt](src/VALIDATION.txt) lists what they cover.

### Code map

[![Map of the maidit-k source code, with a dot for each part](https://raw.githubusercontent.com/kioesac/maidit-k/main/graphify-out/graph.png)](https://kioesac.github.io/maidit-k/graphify-out/graph.html)

Graphify made this map of the source. [Open the interactive map](https://kioesac.github.io/maidit-k/graphify-out/graph.html) to zoom, search, and click the parts, or read the [report](https://github.com/kioesac/maidit-k/blob/main/graphify-out/GRAPH_REPORT.md). The ZIP does not include it.

## Credits and license

- LingFeng-bbben and contributors made [MajdataEdit](https://github.com/LingFeng-bbben/MajdataEdit) and [MajdataView](https://github.com/LingFeng-bbben/MajdataView), the original editor and viewer.
- Susuy0725 and contributors made [Web Mai Chart X](https://github.com/Susuy0725/web-mai-chart-x). The mine syntax, mine artwork, and preview style are based on its commit `3abe02584637f6b40dc1df8b190df89265d65648`. The big firework is a port of the one in commit `70fecdd07c529c492f22540ce1a6013f6bfe49b5`.

The custom source uses the GPL-3.0-or-later license, except `src/ViewerHanabi.cs`, which uses GPL-3.0 like the code it comes from. The [LICENSE](LICENSE) file also covers MajdataEdit and Web Mai Chart X, which use the same GPL-3.0 text. Keep it, these credits, and [src/LICENSE_Mono.Cecil.txt](src/LICENSE_Mono.Cecil.txt) when you share maidit-k.
