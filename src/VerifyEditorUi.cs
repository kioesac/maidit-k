// SPDX-License-Identifier: GPL-3.0-or-later
// Loaded only in a temporary copy of the real Majdata editor.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public static class VerifyEditorUi
{
    private static Window Editor;
    private static DispatcherTimer Timer;
    private static string Directory;
    private static int Phase;
    private static int Checks;
    private static double InitialWidth;
    private static readonly string[] Fixtures = { "ordinary", "mines", "mixed" };
    private static int Fixture;

    private static object Field(string name)
    {
        return Editor.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic).GetValue(Editor);
    }

    private static void Call(string name,params object[] arguments)
    {
        Editor.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Invoke(Editor,arguments);
    }

    private static void Check(bool condition,string description)
    {
        Checks++;
        if (!condition) throw new Exception(description);
    }

    public static void Unhandled(object sender,DispatcherUnhandledExceptionEventArgs args)
    {
        Directory = Environment.GetEnvironmentVariable("MAJDATA_MINE_EDITOR_VERIFY_DIR");
        args.Handled = true;
        Fail(args.Exception);
    }

    private static void Fail(Exception exception)
    {
        if (Timer != null) Timer.Stop();
        File.WriteAllText(Path.Combine(Directory,"result.txt"),"FAIL: editor UI phase " + Phase + ": " + exception);
        Application.Current.Shutdown(1);
    }

    public static void Schedule(object window)
    {
        Directory = Environment.GetEnvironmentVariable("MAJDATA_MINE_EDITOR_VERIFY_DIR");
        if (Directory == null) return;
        Editor = (Window)window;
        InitialWidth = Editor.Width;
        Timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        Timer.Tick += Tick;
        Timer.Start();
    }

    private static void RenderWindow(string filename)
    {
        Editor.UpdateLayout();
        RenderTargetBitmap bitmap = new RenderTargetBitmap((int)Editor.ActualWidth,(int)Editor.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(Editor);
        PngBitmapEncoder encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (FileStream stream = File.Create(Path.Combine(Directory,filename))) encoder.Save(stream);
    }

    private static void CheckPreviewPixels(Type process)
    {
        MethodInfo serialize = process.GetMethod("Serialize");
        // Use silence only in this temporary window so duration rows can be checked without waveform overlap.
        short[][] waves = (short[][])Field("waveRaws");
        short[][] saved = (short[][])waves.Clone();
        try
        {
            serialize.Invoke(null,new object[] {"(170){8}7^6s2^3[8:3],,,,,,,,E",0L});
            for (int i = 0; i < waves.Length; i++) waves[i] = new short[saved[i].Length];
            Call("DrawWave");
            WriteableBitmap bitmap = (WriteableBitmap)Field("WaveBitmap");
            int stride = bitmap.PixelWidth * 4;
            byte[] pixels = new byte[stride * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels,stride,0);
            Func<int,bool> hasSlide = row => {
                int y = (int)Math.Round(row * 6.875 + 8);
                for (int dy = -2; dy <= 2; dy++)
                    for (int x = bitmap.PixelWidth / 2 + 4; x < bitmap.PixelWidth; x++)
                    {
                        int index = (y + dy) * stride + x * 4;
                        if (pixels[index] >= 220 && pixels[index + 1] >= 180 && pixels[index + 1] <= 220 && pixels[index + 2] >= 110 && pixels[index + 2] <= 160) return true;
                    }
                return false;
            };
            Check(hasSlide(7) && hasSlide(6) && hasSlide(2),"Actual waveform paints all three screenshot chain segments on their own rows");
            Check(!hasSlide(3),"Chain destination does not create an extra duration row");
            RenderWindow("editor-chain-preview.png");
            serialize.Invoke(null,new object[] {"(170){8}7m^6s2^3m[8:3],,,,,,,,E",0L});
            Call("DrawWave");
            bitmap.CopyPixels(pixels,stride,0);
            bool grayMine = false;
            for (int x = bitmap.PixelWidth / 2 + 4; x < bitmap.PixelWidth; x++)
            {
                int index = (int)Math.Round(6 * 6.875 + 8) * stride + x * 4;
                if (pixels[index] == 115 && pixels[index + 1] == 115 && pixels[index + 2] == 115) grayMine = true;
            }
            Check(grayMine,"Mine chain segments retain their gray note color");
        }
        finally
        {
            for (int i = 0; i < waves.Length; i++) waves[i] = saved[i];
        }
        serialize.Invoke(null,new object[] {"(170){8},,,,,,,,,,,,,,,,E",0L});
        Call("DrawWave");
        WriteableBitmap waveform = (WriteableBitmap)Field("WaveBitmap");
        int waveStride = waveform.PixelWidth * 4;
        byte[] audioPixels = new byte[waveStride * waveform.PixelHeight];
        waveform.CopyPixels(audioPixels,waveStride,0);
        int gray = 0, green = 0;
        for (int i = 0; i < audioPixels.Length; i += 4)
        {
            if (audioPixels[i] == audioPixels[i + 1] && audioPixels[i] == audioPixels[i + 2] && audioPixels[i] > 0) gray++;
            if (audioPixels[i + 1] > audioPixels[i] + 15 && audioPixels[i + 1] > audioPixels[i + 2] + 15) green++;
        }
        Check(gray > waveform.PixelWidth / 4 && green == 0,"Actual decoded audio waveform is gray with no green pixels");
    }

    private static void Tick(object sender,EventArgs args)
    {
        try
        {
            if (Phase == 0)
            {
                Check(Editor.IsLoaded && Editor.IsVisible,"Editor starts and shows its actual window");
                Check(Editor.Title == "maidit-k v1.0.0","Editor starts with the maidit-k release title");
                Call("DrawWave");
                Check(!(bool)Field("isDrawing"),"Empty editor waveform redraw completes");
                Editor.Width = InitialWidth + 40;
                Phase = 1;
                return;
            }
            if (Phase == 1)
            {
                Check(!(bool)Field("isDrawing"),"Startup resize completes without exceptions");
                Phase = 2;
                return;
            }
            if (Phase == 2)
            {
                string path = Path.Combine(Directory,Fixtures[Fixture]);
                Call("initFromFile",path);
                Check((string)Field("maidataDir") == path,"Open chart through the editor: " + Fixtures[Fixture]);
                Check(Editor.Title.StartsWith("maidit-k v1.0.0 - "),"Editor retains the release title with a chart open: " + Fixtures[Fixture]);
                Check(((short[][])Field("waveRaws"))[0].Length > 1,"Chart audio is decoded: " + Fixtures[Fixture]);
                Check((double)Field("songLength") > 5,"Chart audio length is valid: " + Fixtures[Fixture]);
                Check(!(bool)Field("isDrawing"),"Opening chart finishes waveform drawing: " + Fixtures[Fixture]);
                ComboBox selector = (ComboBox)Field("LevelSelector");
                selector.SelectedIndex = 0;
                Phase = 3;
                return;
            }
            if (Phase == 3)
            {
                ComboBox selector = (ComboBox)Field("LevelSelector");
                selector.SelectedIndex = 4;
                Call("DrawWave");
                Check(!(bool)Field("isDrawing"),"Difficulty selection redraws the chart: " + Fixtures[Fixture]);
                Editor.Width = InitialWidth + 80;
                Phase = 4;
                return;
            }
            if (Phase == 4)
            {
                Check(!(bool)Field("isDrawing"),"Loaded chart resize finishes waveform drawing: " + Fixtures[Fixture]);
                Call("WaveViewZoomIn_Click",new object(),new RoutedEventArgs());
                Call("WaveViewZoomOut_Click",new object(),new RoutedEventArgs());
                Check(!(bool)Field("isDrawing"),"Waveform zoom in/out works: " + Fixtures[Fixture]);
                Type process = Editor.GetType().Assembly.GetType("MajdataEdit.SimaiProcess");
                string[] fumens = (string[])process.GetField("fumens").GetValue(null);
                string content = fumens[4];
                bool expectMines = Fixtures[Fixture] != "ordinary";
                Check(content.Contains('m') == expectMines,"Opened chart text matches the fixture: " + Fixtures[Fixture]);
                MethodInfo serialize = process.GetMethod("Serialize");
                foreach (string text in new[] {content,content.Replace("m","")})
                {
                    serialize.Invoke(null,new object[] {text,0L});
                    Call("DrawWave");
                    Check(!(bool)Field("isDrawing"),"Waveform branch redraw completes: " + Fixtures[Fixture]);
                }
                serialize.Invoke(null,new object[] {content,0L});
                Call("DrawWave");
                RenderWindow("editor-" + Fixtures[Fixture] + ".png");
                if (Fixture == 0) CheckPreviewPixels(process);
                Fixture++;
                if (Fixture < Fixtures.Length) { Phase = 2; return; }
                Phase = 5;
                return;
            }
            if (Phase == 5)
            {
                Timer.Stop();
                File.WriteAllText(Path.Combine(Directory,"result.txt"),"PASS: " + Checks + " real editor UI checks (maidit-k launcher and title, startup, empty resize, opening normal/mine/mixed charts, audio decoding, difficulty switching, gray waveform pixels, chain segment rows, zoom, loaded resize).");
                Application.Current.Shutdown(0);
            }
        }
        catch (Exception exception) { Fail(exception); }
    }
}
