// SPDX-License-Identifier: GPL-3.0-or-later
// Loaded only in a temporary copy of the real Majdata editor.
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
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

    private static void RenderWindow(string filename,Window window,int scale)
    {
        window.UpdateLayout();
        RenderTargetBitmap bitmap = new RenderTargetBitmap((int)window.ActualWidth * scale,(int)window.ActualHeight * scale,96 * scale,96 * scale,PixelFormats.Pbgra32);
        bitmap.Render(window);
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
            RenderWindow("editor-chain-preview.png",Editor,1);
            serialize.Invoke(null,new object[] {"(170){8}7m^6s2^3m[8:3],,,,,,,,E",0L});
            Call("DrawWave");
            bitmap.CopyPixels(pixels,stride,0);
            bool purpleMine = false;
            for (int x = bitmap.PixelWidth / 2 + 4; x < bitmap.PixelWidth; x++)
            {
                int index = (int)Math.Round(6 * 6.875 + 8) * stride + x * 4;
                if (pixels[index] == 255 && pixels[index + 1] == 107 && pixels[index + 2] == 180) purpleMine = true;
            }
            Check(purpleMine,"Mine chain segments use the purple mine color");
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

    private static object Setting(string name)
    {
        object setting = Field("editorSetting");
        return setting.GetType().GetField(name).GetValue(setting);
    }

    private static JsonElement Saved(string name)
    {
        return JsonDocument.Parse(File.ReadAllText("EditorSetting.json")).RootElement.GetProperty(name);
    }

    private static void ReadOldSettings()
    {
        // The two new names are removed, as in a file written by an earlier version.
        File.WriteAllLines("EditorSetting.json",File.ReadAllLines("EditorSetting.json").Where(line => !line.Contains("backgroundCoverOutside") && !line.Contains("videoFillsWindow")));
        string text = File.ReadAllText("EditorSetting.json");
        Check(!text.Contains("Outside") && !text.Contains("videoFills") && text.Contains("backgroundCover"),"Old settings file has none of the new fields");
        Call("ReadEditorSetting");
        Check(!(bool)Setting("videoFillsWindow") && (float)Setting("backgroundCoverOutside") == 0.6f,"Old settings file gives the new defaults");
    }

    private static Window OpenSettings()
    {
        Window panel = (Window)Activator.CreateInstance(Editor.GetType().Assembly.GetType("MajdataEdit.EditorSettingPanel"),new object[] {false});
        panel.Owner = Editor;
        panel.Show();
        panel.Dispatcher.Invoke(new Action(() => { }),DispatcherPriority.ContextIdle);
        return panel;
    }

    private static TextBox Outside(Window panel) { return (TextBox)panel.FindName("ViewerCoverOutside"); }
    private static CheckBox Fills(Window panel) { return (CheckBox)panel.FindName("VideoFillsWindow"); }

    private static void Click(Window panel,string button)
    {
        ((Button)panel.FindName(button)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void SaveOutside(string text,float expected)
    {
        Window panel = OpenSettings();
        Outside(panel).Text = text;
        Click(panel,"Save_Button");
        Check((float)Setting("backgroundCoverOutside") == expected && Saved("backgroundCoverOutside").GetSingle() == expected,"Outside dim \"" + text + "\" is saved as " + expected);
    }

    private static void Wheel(TextBox box,int delta)
    {
        box.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,0,delta) { RoutedEvent = UIElement.MouseWheelEvent });
    }

    private static void CheckSettingsWindow(Window panel)
    {
        Grid grid = (Grid)panel.Content;
        TextBox inside = (TextBox)panel.FindName("ViewerCover"), outside = Outside(panel);
        CheckBox fills = Fills(panel);
        StackPanel line = (StackPanel)fills.Parent;
        int row = Grid.GetRow(inside);
        Check(Grid.GetRow(outside) == row + 1 && Grid.GetRow(line) == row + 2,"New settings follow the inside dim row");
        int[] rows = grid.Children.Cast<UIElement>().Where(child => Grid.GetColumn(child) == 0).Select(child => Grid.GetRow(child)).OrderBy(value => value).ToArray();
        Check(rows.SequenceEqual(Enumerable.Range(0,grid.RowDefinitions.Count)),"Every settings row holds exactly one entry: " + string.Join(",",rows));
        Check(outside.ActualHeight == inside.ActualHeight && outside.ActualWidth == inside.ActualWidth && outside.Background == inside.Background && outside.Foreground == inside.Foreground,"Outside dim box matches the inside box");
        ComboBox language = (ComboBox)panel.FindName("LanguageComboBox");
        Func<string> labels = () => string.Join("|",grid.Children.OfType<Label>().Where(label => Grid.GetRow(label) == row || Grid.GetRow(label) == row + 1).OrderBy(label => Grid.GetRow(label)).Concat(line.Children.OfType<Label>()).Select(label => (string)label.Content));
        string[] expected = { "背景暗度（内侧）|背景暗度（外侧）|视频填满整个窗口","Background Dim (inside)|Background Dim (outside)|Video fills whole window","背景の暗さ（内側）|背景の暗さ（外側）|動画をウィンドウ全体に表示" };
        foreach (int index in new[] {0,2,1})
        {
            language.SelectedIndex = index;
            panel.Dispatcher.Invoke(new Action(() => { }),DispatcherPriority.ContextIdle);
            Check(labels() == expected[index],"Settings labels follow the language: " + labels());
            RenderWindow("settings-" + index + ".png",panel,2);
        }
        Check(fills.IsChecked == false && outside.Text == "0.6" && !outside.IsEnabled,"Settings start with the defaults and a disabled outside box");
        fills.IsChecked = true;
        Check(outside.IsEnabled,"Outside box is enabled while the video fills the window");
        fills.IsChecked = false;
        Check(!outside.IsEnabled,"Outside box is disabled again");
        fills.IsChecked = true;
        Wheel(outside,120);
        Check(outside.Text == "0.7","Mouse wheel up adds 0.1: " + outside.Text);
        for (int i = 0; i < 4; i++) Wheel(outside,-120);
        Check(outside.Text == "0.3","Mouse wheel down subtracts 0.1: " + outside.Text);
        for (int i = 0; i < 5; i++) Wheel(outside,-120);
        Check(outside.Text == "0","Mouse wheel stops at 0: " + outside.Text);
        outside.Text = "x";
        Wheel(outside,120);
        Check(outside.Text == "x","Mouse wheel leaves invalid text alone");
        inside.Text = "0.4";
        outside.Text = "0.25";
        RenderWindow("settings.png",panel,2);
        Click(panel,"Save_Button");
        Check(!panel.IsVisible,"Saving closes the settings window");
        Check(Saved("videoFillsWindow").GetBoolean() && Saved("backgroundCoverOutside").GetSingle() == 0.25f && Saved("backgroundCover").GetSingle() == 0.4f,"Settings file holds the saved values");
    }

    private static void CheckSavedSettings()
    {
        Call("ReadEditorSetting");
        Window panel = OpenSettings();
        Check(Fills(panel).IsChecked == true && Outside(panel).IsEnabled && Outside(panel).Text == "0.25" && ((TextBox)panel.FindName("ViewerCover")).Text == "0.4","Reopened settings show the saved values");
        int rows = ((Grid)panel.Content).RowDefinitions.Count;
        panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        Check(((Grid)panel.Content).RowDefinitions.Count == rows,"A repeated Loaded event does not add the rows twice");
        Outside(panel).Text = "0.9";
        Fills(panel).IsChecked = false;
        Click(panel,"Cancel_Button");
        Check((bool)Setting("videoFillsWindow") && (float)Setting("backgroundCoverOutside") == 0.25f,"Cancel keeps the saved values");

        // The viewer request is filled by the code the editor uses, without sending it.
        const string fill = "<sendRequestRun>b__0";
        const BindingFlags members = BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        Type closure = Editor.GetType().GetNestedTypes(BindingFlags.NonPublic).Single(type => type.GetMethod(fill,members) != null);
        object call = Activator.CreateInstance(closure,true);
        FieldInfo requestField = closure.GetField("request",members);
        object request = Activator.CreateInstance(requestField.FieldType,true);
        requestField.SetValue(call,request);
        closure.GetField("<>4__this",members).SetValue(call,Editor);
        closure.GetMethod(fill,members).Invoke(call,null);
        Type json = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name == "Newtonsoft.Json").GetType("Newtonsoft.Json.JsonConvert");
        JsonElement sent = JsonDocument.Parse((string)json.GetMethod("SerializeObject",new[] {typeof(object)}).Invoke(null,new[] {request})).RootElement;
        Check(sent.GetProperty("videoFillsWindow").GetBoolean() && sent.GetProperty("backgroundCoverOutside").GetSingle() == 0.25f && sent.GetProperty("backgroundCover").GetSingle() == 0.4f,"Viewer request JSON carries both new values");

        foreach (string invalid in new[] {"","abc","NaN","1e99","0,6"}) SaveOutside(invalid,0.25f);
        SaveOutside("5",1f);
        SaveOutside("-1",0f);
        CultureInfo culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Window german = OpenSettings();
            // Opening the window selects its language, which may also set the current culture.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Outside(german).Text = "0,35";
            Wheel(Outside(german),120);
            Check(Outside(german).Text == "0,45","Mouse wheel uses the current number format: " + Outside(german).Text);
            ((TextBox)german.FindName("ViewerCover")).Text = "0,4";
            Click(german,"Save_Button");
            Check(Saved("backgroundCoverOutside").GetSingle() == 0.45f && Saved("backgroundCover").GetSingle() == 0.4f,"Both dim boxes save with the current number format");
        }
        finally { CultureInfo.CurrentCulture = culture; }
        ReadOldSettings();
    }

    private static void Tick(object sender,EventArgs args)
    {
        try
        {
            if (Phase == 0)
            {
                Check(Editor.IsLoaded && Editor.IsVisible,"Editor starts and shows its actual window");
                Check(Editor.Title == "maidit-k v1.0.1","Editor starts with the maidit-k release title");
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
                Check(Editor.Title.StartsWith("maidit-k v1.0.1 - "),"Editor retains the release title with a chart open: " + Fixtures[Fixture]);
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
                RenderWindow("editor-" + Fixtures[Fixture] + ".png",Editor,1);
                if (Fixture == 0) CheckPreviewPixels(process);
                Fixture++;
                if (Fixture < Fixtures.Length) { Phase = 2; return; }
                Phase = 5;
                return;
            }
            if (Phase == 5)
            {
                ReadOldSettings();
                // The real menu handler shows a modal window, so later ticks run while it is open.
                Editor.Dispatcher.BeginInvoke(new Action(() => Call("MenuItem_EditorSetting_Click",new object(),new RoutedEventArgs())));
                Phase = 6;
                return;
            }
            if (Phase == 6)
            {
                CheckSettingsWindow(Application.Current.Windows.Cast<Window>().Single(window => window.GetType().Name == "EditorSettingPanel"));
                Phase = 7;
                return;
            }
            if (Phase == 7)
            {
                Timer.Stop();
                CheckSavedSettings();
                File.WriteAllText(Path.Combine(Directory,"result.txt"),"PASS: " + Checks + " real editor UI checks (maidit-k launcher and title, startup, empty resize, opening normal/mine/mixed charts, audio decoding, difficulty switching, gray waveform pixels, chain segment rows, zoom, loaded resize, settings window, saved settings, viewer request).");
                Application.Current.Shutdown(0);
            }
        }
        catch (Exception exception) { Fail(exception); }
    }
}
