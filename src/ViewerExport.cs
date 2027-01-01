// SPDX-License-Identifier: GPL-3.0-or-later
// Exports the video. Majdata waited for the graphics chip and the screen with every picture. Here the pictures arrive
// some frames later while the next ones are drawn, an idea from Web Mai Chart X. A part of the song can be exported too,
// and the video can have another size than the window.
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
    private const int MostWaiting = 4;

    private static float From, To;
    // A height of 0 is the size of the window.
    private static int Height, Rate = 60;
    private static Process Encoder;
    // The video gets its name when it is finished, so an export that is cancelled keeps the one before.
    private static string Unfinished;
    // How many pictures of the video are there, and how many it will have.
    private static volatile int Made, Wanted;
    private static NamedPipeServerStream Pipe;
    private static bool Recording;
    private static RenderTexture Shot;
    private static readonly Queue<AsyncGPUReadbackRequest> Waiting = new Queue<AsyncGPUReadbackRequest>();
    private static byte[] Picture;
    private static int Copies;

    // Set by the request, in seconds of the song. A start of 0 includes the intro, an end of 0 goes on after the last note.
    public static void Set(float from, float to, int height, int rate)
    {
        From = from;
        To = to;
        Height = height;
        Rate = rate;
    }

    // The answer to a request, from the thread that receives them.
    public static string Reply()
    {
        int wanted = Wanted;
        return wanted == 0 ? "Hello!!!" : Made + "/" + wanted;
    }

    // Notes shortly before a part play too, so its first picture shows long notes that are still running.
    // shortcut: holds and slides that start more than 5 seconds before the part are missing. Load by their end once someone needs that.
    public static float LoadFrom(float time) { return time > 0 ? time - Lead : time; }

    public static void Begin(ScreenRecorder recorder, string folder) { recorder.StartCoroutine(Record(recorder, folder)); }

    // Also called by every other stop and before every play.
    public static void Stop()
    {
        if (Encoder == null) return;
        Recording = false;
        Finish();
        if (!Encoder.HasExited) Encoder.Kill();
        Encoder.WaitForExit();
        File.Delete(Unfinished);
        End();
    }

    private static void End()
    {
        Encoder = null;
        Wanted = 0;
        // Scrolling after an export runs in real time again.
        Time.captureFramerate = 0;
        Time.timeScale = 1;
    }

    private static IEnumerator Record(ScreenRecorder recorder, string folder)
    {
        Text message = GameObject.Find("ErrText").GetComponent<Text>();
        // The encoder needs even numbers.
        int width = Height > 0 ? Height * 16 / 9 : Screen.width & ~1, height = Height > 0 ? Height : Screen.height & ~1;
        if (Shot == null || Shot.width != width || Shot.height != height) Shot = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        Camera.main.targetTexture = Shot;
        Time.captureFramerate = Rate;
        AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        BGManager background = GameObject.Find("Background").GetComponent<BGManager>();
        // The clock would show the start of the part for one frame, which would hit all notes before it.
        clock.AudioTime = From - Lead;
        bool part = From > 0;
        float first = part ? From : -Lead, last = To > 0 ? To : recorder.CutoffTime - Lead;
        if (last <= first) last = first + Lead;

        Made = 0;
        Wanted = Mathf.Max(1, Mathf.RoundToInt((last - first) * Rate));
        string file = Path.Combine(folder, "out.mp4");
        Unfinished = Path.Combine(folder, "out.tmp.mp4");
        Pipe = new NamedPipeServerStream("majdataRec", PipeDirection.Out);
        string arguments = string.Format(CultureInfo.InvariantCulture, File.ReadAllText(Application.streamingAssetsPath + "\\ffarguments.txt").Trim(), width, height, "out.wav", "out.tmp.mp4", last - first, first + Lead, Rate);
        ProcessStartInfo start = new ProcessStartInfo(Application.streamingAssetsPath + "\\ffmpeg.exe", arguments) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder };
        start.EnvironmentVariables["FFREPORT"] = "file=out.log:level=24";
        UnityEngine.Debug.Log(arguments);
        Process encoder = Encoder = Process.Start(start);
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
        // Picture n has to show the time n / Rate, also when the first frame of the clock was missed.
        Copies = 1 + Mathf.RoundToInt((clock.AudioTime - first) / Time.timeScale * Rate);
        while (Recording && !encoder.HasExited)
        {
            yield return new WaitForEndOfFrame();
            if (!Recording) break;
            Take();
            ShowInWindow();
        }
        Recording = false;
        Finish();
        while (!encoder.HasExited)
        {
            yield return new WaitForEndOfFrame();
            ShowInWindow();
        }
        bool made = encoder.ExitCode == 0 && File.Exists(Unfinished);
        if (made)
        {
            try
            {
                File.Delete(file);
                File.Move(Unfinished, file);
            }
            // A program that plays the old video keeps it, so the new one stays next to it.
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { file = Unfinished; }
        }
        else File.Delete(Unfinished);
        Camera.main.targetTexture = null;
        End();
        if (message.text != "") message.text += "\n";
        if (made)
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

    // The camera no longer draws into the window, so the window gets a copy that fits into it.
    private static void ShowInWindow()
    {
        float size = Mathf.Min(Screen.width / (float)Shot.width, Screen.height / (float)Shot.height), width = Shot.width * size, height = Shot.height * size;
        GL.PushMatrix();
        GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
        GL.Clear(false, true, Color.black);
        Graphics.DrawTexture(new Rect((Screen.width - width) / 2, (Screen.height - height) / 2, width, height), Shot);
        GL.PopMatrix();
    }

    private static void Take()
    {
        if (!SystemInfo.supportsAsyncGPUReadback)
        {
            Texture2D now = new Texture2D(Shot.width, Shot.height, TextureFormat.RGBA32, false);
            RenderTexture.active = Shot;
            now.ReadPixels(new Rect(0, 0, Shot.width, Shot.height), 0, 0);
            RenderTexture.active = null;
            Write(now.GetRawTextureData());
            UnityEngine.Object.Destroy(now);
            return;
        }
        Waiting.Enqueue(AsyncGPUReadback.Request(Shot, 0, TextureFormat.RGBA32, Arrived));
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
        try
        {
            for (; Copies > 0; Copies--)
            {
                Pipe.Write(picture, 0, picture.Length);
                Made++;
            }
        }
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
