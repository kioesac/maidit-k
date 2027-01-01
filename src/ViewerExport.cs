// SPDX-License-Identifier: GPL-3.0-or-later
// Exports the video. Majdata waited for the graphics chip and the screen with every picture. Here the pictures arrive
// some frames later while the next ones are drawn, an idea from Web Mai Chart X. A part of the song can be exported too.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.Video;

public static class ViewerExport
{
    // The song starts 5 seconds into the video. A part gets the same time before it, which is not recorded.
    private const float Lead = 5;
    private const int Fps = 60, MostWaiting = 4;

    private static float From, To;
    private static NamedPipeServerStream Pipe;
    private static bool Recording;
    private static RenderTexture Shot, Upright;
    private static readonly Queue<AsyncGPUReadbackRequest> Waiting = new Queue<AsyncGPUReadbackRequest>();
    private static byte[] Picture;
    private static int Copies;

    // Set by the request, in seconds of the song. A start of 0 includes the intro, an end of 0 goes on after the last note.
    public static void Range(float from, float to)
    {
        From = from;
        To = to;
    }

    // Notes shortly before a part play too, so its first picture shows long notes that are still running.
    // shortcut: holds and slides that start more than 5 seconds before the part are missing. Load by their end once someone needs that.
    public static float LoadFrom(float time) { return time > 0 ? time - Lead : time; }

    public static void Begin(ScreenRecorder recorder, string folder) { recorder.StartCoroutine(Record(recorder, folder)); }

    public static void Stop()
    {
        if (!Recording) return;
        Recording = false;
        Finish();
    }

    private static IEnumerator Record(ScreenRecorder recorder, string folder)
    {
        Text message = GameObject.Find("ErrText").GetComponent<Text>();
        int width = Screen.width, height = Screen.height;
        if (width % 2 != 0 || height % 2 != 0)
        {
            message.text = "Cannot export: the viewer is " + width + "x" + height + ", but both numbers must be even.";
            yield break;
        }
        AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        BGManager background = GameObject.Find("Background").GetComponent<BGManager>();
        // The clock would show the start of the part for one frame, which would hit all notes before it.
        clock.AudioTime = From - Lead;
        bool part = From > 0;
        float first = part ? From : -Lead, last = To > 0 ? To : recorder.CutoffTime - Lead;
        if (last <= first) last = first + Lead;

        string file = Path.Combine(folder, "out.mp4");
        if (File.Exists(file)) File.Delete(file);
        Pipe = new NamedPipeServerStream("majdataRec", PipeDirection.Out);
        string arguments = string.Format(CultureInfo.InvariantCulture, File.ReadAllText(Application.streamingAssetsPath + "\\ffarguments.txt").Trim(), width, height, "out.wav", "out.mp4", last - first, first + Lead);
        ProcessStartInfo start = new ProcessStartInfo(Application.streamingAssetsPath + "\\ffmpeg.exe", arguments) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder };
        start.EnvironmentVariables["FFREPORT"] = "file=out.log:level=24";
        UnityEngine.Debug.Log(arguments);
        Process encoder = Process.Start(start);
        Pipe.WaitForConnection();
        Recording = true;

        yield return null;
        // The clock stands until the video in the background can start on time.
        VideoPlayer video = background.GetComponent<VideoPlayer>();
        float speed = Time.timeScale, limit = Time.realtimeSinceStartup + 10;
        Time.timeScale = 0;
        while (video.url != "" && !video.isPrepared && Time.realtimeSinceStartup < limit) yield return null;
        Time.timeScale = speed;
        // Only the whole song has the intro.
        if (part) GameObject.Find("CanvasSongDetail").SetActive(false);
        while (Recording && clock.AudioTime < first - 0.001f) yield return null;
        // Picture n has to show the time n / 60, also when the first frame of the clock was missed.
        Copies = 1 + Mathf.RoundToInt((clock.AudioTime - first) / Time.timeScale * Fps);
        while (Recording && !encoder.HasExited)
        {
            yield return new WaitForEndOfFrame();
            if (Recording) Take(width, height);
        }
        Recording = false;
        Finish();
        while (!encoder.HasExited) yield return null;
        if (message.text != "") message.text += "\n";
        if (File.Exists(file) && encoder.ExitCode == 0)
        {
            message.text += "Video saved: " + file;
            ShowInFolder(file);
        }
        else message.text += "Export failed (FFmpeg error " + encoder.ExitCode + "). See out.log in the chart folder.";
        clock.isStart = false;
        background.PauseVideo();
    }

    // Selects the video in the window that already shows its folder. "explorer /select" opened another window every time.
    private static void ShowInFolder(string file)
    {
        IntPtr item;
        uint found;
        if (SHParseDisplayName(Path.GetFullPath(file), IntPtr.Zero, out item, 0, out found) != 0) return;
        SHOpenFolderAndSelectItems(item, 0, IntPtr.Zero, 0);
        Marshal.FreeCoTaskMem(item);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr item, uint wanted, out uint found);

    [DllImport("shell32.dll")]
    private static extern int SHOpenFolderAndSelectItems(IntPtr folder, uint count, IntPtr items, uint flags);

    private static void Take(int width, int height)
    {
        if (!SystemInfo.supportsAsyncGPUReadback)
        {
            Texture2D now = ScreenCapture.CaptureScreenshotAsTexture();
            Write(now.GetRawTextureData());
            UnityEngine.Object.Destroy(now);
            return;
        }
        if (Shot == null || Shot.width != width || Shot.height != height)
        {
            Shot = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            Upright = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        }
        ScreenCapture.CaptureScreenshotIntoRenderTexture(Shot);
        // The encoder expects the lowest row first, as in the pictures above.
        bool turned = SystemInfo.graphicsUVStartsAtTop;
        if (turned) Graphics.Blit(Shot, Upright, new Vector2(1, -1), new Vector2(0, 1));
        Waiting.Enqueue(AsyncGPUReadback.Request(turned ? Upright : Shot, 0, TextureFormat.RGBA32, Arrived));
        if (Waiting.Count > MostWaiting) Waiting.Peek().WaitForCompletion();
    }

    // The pictures arrive in their order. Their data is gone one frame later.
    private static void Arrived(AsyncGPUReadbackRequest request)
    {
        Waiting.Dequeue();
        if (Pipe == null) return;
        if (request.hasError) UnityEngine.Debug.Log("A picture of the export could not be read, so the one before is repeated.");
        else
        {
            Unity.Collections.NativeArray<byte> data = request.GetData<byte>();
            if (Picture == null || Picture.Length != data.Length) Picture = new byte[data.Length];
            data.CopyTo(Picture);
        }
        if (Picture != null) Write(Picture);
    }

    private static void Write(byte[] picture)
    {
        try { for (; Copies > 0; Copies--) Pipe.Write(picture, 0, picture.Length); }
        // The encoder has all the pictures it wanted.
        catch (IOException) { Recording = false; }
        Copies = 1;
    }

    private static void Finish()
    {
        AsyncGPUReadback.WaitAllRequests();
        if (Pipe != null) Pipe.Dispose();
        Pipe = null;
    }
}
