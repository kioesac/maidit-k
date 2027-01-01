// SPDX-License-Identifier: GPL-3.0-or-later
// Connects the editor window to the added features: scrolling the viewer, the syntax check, mine marks and the mine check.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Newtonsoft.Json;
using Un4seen.Bass;
using WPFLocalizeExtension.Engine;

public static class MajdataEditorHooks
{
    private const int Playing = 0, Idle = 1, Scrub = 6;
    internal static readonly HttpClient Client = new HttpClient();
    private static readonly AutoResetEvent Signal = new AutoResetEvent(false);
    private static readonly object Sending = new object();
    private static string Pending;
    private static bool Queued, ChartChanged;

    // The window's members are private, so they are reached by name.
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    internal static object Get(object target, string name) { return target.GetType().GetField(name, Any).GetValue(target); }
    private static void Set(object target, string name, object value) { target.GetType().GetField(name, Any).SetValue(target, value); }
    internal static object Call(object target, string name) { return target.GetType().GetMethod(name, Any, Type.EmptyTypes).Invoke(target, null); }
    private static string ChartText(Window editor) { return (string)Call(editor, "GetRawFumenText"); }

    public static void Loaded(Window editor)
    {
        MajdataText.Translate(editor);
        MenuItem edit = (MenuItem)editor.FindName("MenuEdit");
        // WPF can raise Loaded again on the same window, for example after a theme change.
        if (edit.Tag != null) return;
        edit.Tag = "maidit-k";

        Menu menu = (Menu)edit.Parent;
        menu.Items.Remove(menu.Items.OfType<MenuItem>().Single(item => "GitHub".Equals(item.Header)));

        RichTextBox box = (RichTextBox)editor.FindName("FumenContent");
        string key = (string)Get(Get(editor, "editorSetting"), "MineKey");
        RoutedUICommand mine = new RoutedUICommand();
        box.CommandBindings.Add(new CommandBinding(mine, (sender, e) => ToggleMine(box)));
        box.InputBindings.Add(new InputBinding(mine, (InputGesture)new KeyGestureConverter().ConvertFromString(key)));
        MenuItem mineItem = new MenuItem { InputGestureText = key };
        mineItem.Click += (sender, e) => ToggleMine(box);
        edit.Items.Insert(edit.Items.IndexOf(edit.Items.OfType<Separator>().First()), mineItem);

        MenuItem muri = (MenuItem)editor.FindName("MenuMuriCheck"), tools = (MenuItem)muri.Parent;
        MenuItem syntaxItem = new MenuItem();
        syntaxItem.Click += (sender, e) => ShowSyntax(editor, box);
        tools.Items.Add(syntaxItem);
        MenuItem minesItem = new MenuItem();
        minesItem.Click += (sender, e) => ShowMines(editor, box);
        tools.Items.Add(minesItem);

        TextBox offset = (TextBox)editor.FindName("OffsetTextBox");
        Label errors = new Label {
            HorizontalAlignment = HorizontalAlignment.Left, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 95, 0, 0), Padding = new Thickness(0), Width = 105, Foreground = Brushes.LightCoral, Cursor = Cursors.Hand };
        errors.MouseLeftButtonUp += (sender, e) => ShowSyntax(editor, box);
        // Directly under the line number.
        Label line = (Label)editor.FindName("NoteNowText");
        Grid.SetRow(errors, Grid.GetRow(line));
        Grid.SetColumnSpan(errors, Grid.GetColumnSpan(line));
        Grid grid = (Grid)line.Parent;
        grid.Children.Insert(grid.Children.IndexOf(line) + 1, errors);
        DispatcherTimer check = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        Action count = () => {
            check.Stop();
            int found = MajdataSyntaxChecker.Check(ChartText(editor)).Count(problem => !problem.IsWarning);
            errors.Content = found == 0 ? null : string.Format(MajdataText.Get("ErrorCount"), found);
            // The viewer reads an opened or changed chart now, so the first scroll does not have to wait for it.
            Moved(editor);
        };
        check.Tick += (sender, e) => count();
        box.TextChanged += (sender, e) => { ChartChanged = true; check.Stop(); check.Start(); };
        offset.TextChanged += (sender, e) => ChartChanged = true;

        Action translate = () => {
            mineItem.Header = MajdataText.Get("ToggleMine");
            syntaxItem.Header = MajdataText.Get("SyntaxCheck");
            minesItem.Header = MajdataText.Get("MineCheck");
        };
        // The language can change while the program runs.
        edit.SubmenuOpened += (sender, e) => translate();
        tools.SubmenuOpened += (sender, e) => { translate(); syntaxItem.IsEnabled = minesItem.IsEnabled = muri.IsEnabled; };
        translate();

        new Thread(() => Send(editor)) { IsBackground = true }.Start();
    }

    private static void ToggleMine(RichTextBox box)
    {
        TextSelection notes = box.Selection;
        // Replacing a selection that ends after the last line would add an empty line.
        notes.Select(notes.Start.GetInsertionPosition(LogicalDirection.Forward), notes.End.GetInsertionPosition(LogicalDirection.Backward));
        if (notes.IsEmpty) return;
        TextPointer begin = box.Document.ContentStart;
        string chart = new TextRange(begin, box.Document.ContentEnd).Text;
        string result = MajdataMineToggle.Toggle(chart, new TextRange(begin, notes.Start).Text.Length, notes.Text.Length);
        if (result != notes.Text) notes.Text = result;
    }

    private static void ShowSyntax(Window editor, RichTextBox box)
    {
        MajdataSyntaxWindow.Show(editor, () => ChartText(editor), MajdataText.Language, (start, length) => Select(editor, box, start, length));
    }

    private static void ShowMines(Window editor, RichTextBox box)
    {
        List<MajdataSyntaxWindow.Row> rows = new List<MajdataSyntaxWindow.Row>();
        MajdataSyntaxWindow.Show(editor, MajdataText.All("MineCheck"), MajdataText.All("MineNone"), MajdataText.All("MineFound"), () => {
            // The chart must not be read again while its sounds play.
            if (!(bool)Get(editor, "isPlaying"))
            {
                Read(editor);
                rows = MajdataMineCheck.Rows(ChartText(editor), MajdataMineCheck.Plan(editor));
            }
            return rows;
        }, MajdataText.Language, (start, length) => Select(editor, box, start, length));
    }

    private static void Select(Window editor, RichTextBox box, int start, int length)
    {
        TextPointer from = At(box, start);
        box.Selection.Select(from, At(box, start + length));
        box.ScrollToVerticalOffset(box.VerticalOffset + from.GetCharacterRect(LogicalDirection.Forward).Top - box.ActualHeight / 2);
        editor.Activate();
        box.Focus();
    }

    // Finds the place after a number of characters, counted like the chart text.
    private static TextPointer At(RichTextBox box, int characters)
    {
        TextPointer start = box.Document.ContentStart;
        int low = 0, high = start.GetOffsetToPosition(box.Document.ContentEnd);
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (new TextRange(start, start.GetPositionAtOffset(middle)).Text.Replace("\r", "").Length < characters) low = middle + 1;
            else high = middle;
        }
        return start.GetPositionAtOffset(low).GetInsertionPosition(LogicalDirection.Forward);
    }

    private static string Text, BeforeCaret;
    private static TextPointer Caret;

    // Majdata reads the whole text up to four times for every step of the cursor. It only changes together with this event,
    // which reaches the class before the window's own handlers.
    static MajdataEditorHooks()
    {
        EventManager.RegisterClassHandler(typeof(RichTextBox), TextBoxBase.TextChangedEvent, new TextChangedEventHandler((sender, e) => { Text = null; Caret = null; }));
    }

    private static string Read(TextPointer from, TextPointer to) { return new TextRange(from, to).Text.Replace("\r", ""); }

    public static string RawText(RichTextBox box) { return Text ?? (Text = Read(box.Document.ContentStart, box.Document.ContentEnd)); }

    private static string TextBeforeCaret(RichTextBox box)
    {
        if (Caret == null || Caret.CompareTo(box.CaretPosition) != 0)
        {
            Caret = box.CaretPosition;
            BeforeCaret = Read(box.Document.ContentStart, Caret);
        }
        return BeforeCaret;
    }

    public static long CaretIndex(RichTextBox box) { return TextBeforeCaret(box).Length; }

    public static int CaretLine(RichTextBox box) { return TextBeforeCaret(box).Count(letter => letter == '\n') + 1; }

    private static object[] Drawn;

    // One scroll step draws the bar once for the cursor and once for the music, often with nothing new in between.
    public static bool BarIsCurrent(Window editor)
    {
        Type process = editor.GetType().Assembly.GetType("MajdataEdit.SimaiProcess");
        int music = (int)Get(editor, "bgmStream");
        object[] state = { Bass.BASS_ChannelGetPosition(music), Get(editor, "deltatime"), Get(editor, "ghostCusorPositionTime"), Get(editor, "playStartTime"),
            Get(editor, "WaveBitmap"), ((Array)Get(editor, "waveRaws")).GetValue(0), process.GetField("notelist", Any).GetValue(null), process.GetField("timinglist", Any).GetValue(null) };
        if (Drawn != null && Drawn.SequenceEqual(state)) return true;
        Drawn = state;
        return false;
    }

    private static WriteableBitmap Spectrum;

    // The spectrum made a new picture for every drawing.
    public static WriteableBitmap SpectrumPicture(int width, int height, double dpiX, double dpiY, PixelFormat format, BitmapPalette palette)
    {
        return Spectrum ?? (Spectrum = new WriteableBitmap(width, height, dpiX, dpiY, format, palette));
    }

    // Called after every move of the music position. Waiting for the current action skips the half-open chart while a file loads.
    public static void Moved(Window editor)
    {
        if (Queued) return;
        Queued = true;
        editor.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => {
            Queued = false;
            string folder = (string)Get(editor, "maidataDir");
            if ((bool)Get(editor, "isPlaying") || (int)Get(editor, "selectedDifficulty") < 0 || folder == "") return;
            string path = folder + "/majdata.json";
            if (ChartChanged && !WriteChart(editor, path)) return;
            object setting = Get(editor, "editorSetting");
            int music = (int)Get(editor, "bgmStream");
            Interlocked.Exchange(ref Pending, JsonConvert.SerializeObject(new Dictionary<string, object> {
                { "control", Scrub }, { "jsonPath", path },
                { "startTime", (float)Bass.BASS_ChannelBytes2Seconds(music, Bass.BASS_ChannelGetPosition(music)) },
                { "audioSpeed", editor.GetType().GetMethod("GetPlaybackSpeed", Any).Invoke(editor, null) },
                { "noteSpeed", Get(setting, "playSpeed") }, { "touchSpeed", Get(setting, "touchSpeed") },
                { "smoothSlideAnime", Get(setting, "SmoothSlideAnime") }, { "comboStatusType", Get(setting, "comboStatusType") },
                { "backgroundCover", Get(setting, "backgroundCover") }, { "backgroundCoverOutside", Get(setting, "backgroundCoverOutside") },
                { "videoFillsWindow", Get(setting, "videoFillsWindow") }, { "videoOnlyWhenRecording", Get(setting, "videoOnlyWhenRecording") },
                { "showSensors", Get(setting, "showSensors") }, { "lightSensors", Get(setting, "lightSensors") }, { "avoidMines", Get(setting, "avoidMines") }, { "smallFirework", Get(setting, "smallFirework") },
                { "greenOutside", Get(setting, "greenOutside") } }));
            // The next start must first clear the viewer, exactly as it does after playing.
            SetState(editor, Playing);
            Signal.Set();
        }));
    }

    // The sound starts tens of milliseconds after BASS is told to play. A clock read before that puts the picture ahead.
    public static DateTime MusicClock(Window editor)
    {
        int music = (int)Get(editor, "bgmStream");
        long position = Bass.BASS_ChannelGetPosition(music);
        DateTime limit = DateTime.Now.AddSeconds(.2);
        while (Bass.BASS_ChannelGetPosition(music) == position && DateTime.Now < limit) Thread.Sleep(1);
        return DateTime.Now;
    }

    // Slides that start on a touch area sound like a touch.
    public static void StartSound(object sound, bool on, object note, string name)
    {
        bool touch = (char)note.GetType().GetField("touchArea").GetValue(note) != ' ';
        sound.GetType().GetField(touch ? "hasTouch" : name).SetValue(sound, on);
    }

    // Called after the app picks its language.
    public static void LanguageChanged() { MajdataText.Language = LocalizeDictionary.Instance.Culture.Name; }

    private static void SetState(Window editor, int state)
    {
        Set(editor, "lastEditorState", Enum.ToObject(editor.GetType().GetField("lastEditorState", Any).FieldType, state));
    }

    // After a video export, as if Stop was pressed, but without a request that would remove the message in the viewer.
    internal static void Stopped(Window editor)
    {
        ((Button)Get(editor, "Op_Button")).IsEnabled = true;
        ((Button)Get(editor, "PlayAndPauseButton")).Content = "▶";
        Set(editor, "isPlaying", false);
        // The next start must first clear the viewer.
        SetState(editor, Playing);
    }

    // Reads the chart in the text box into the lists of the editor.
    private static Type Read(Window editor)
    {
        Type process = editor.GetType().Assembly.GetType("MajdataEdit.SimaiProcess");
        process.GetMethod("Serialize", new[] { typeof(string), typeof(long) }).Invoke(null, new object[] { ChartText(editor), 0L });
        return process;
    }

    private static bool WriteChart(Window editor, string path)
    {
        Assembly assembly = editor.GetType().Assembly;
        Type process = Read(editor);
        int difficulty = (int)Get(editor, "selectedDifficulty");
        object chart = Activator.CreateInstance(assembly.GetType("MajdataEdit.Majson"), true);
        IList timings = (IList)Get(chart, "timingList");
        foreach (object timing in (IEnumerable)process.GetField("notelist", Any).GetValue(null))
        {
            Set(timing, "noteList", Call(timing, "getNotes"));
            timings.Add(timing);
        }
        foreach (string name in new[] { "title", "artist", "designer" }) Set(chart, name, process.GetField(name, Any).GetValue(null));
        Set(chart, "level", ((string[])process.GetField("levels", Any).GetValue(null))[difficulty]);
        Set(chart, "difficulty", process.GetMethod("GetDifficultyText", Any).Invoke(null, new object[] { difficulty }));
        Set(chart, "diffNum", difficulty);
        try
        {
            // The viewer may still be reading the previous file.
            lock (Sending) File.WriteAllText(path, JsonConvert.SerializeObject(chart));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; }
        ChartChanged = false;
        return true;
    }

    // Only the newest position is sent, so the viewer never falls behind a fast scroll.
    private static void Send(Window editor)
    {
        bool failed = false;
        while (Signal.WaitOne())
        {
            lock (Sending)
            {
                string request = Interlocked.Exchange(ref Pending, null);
                if (request == null) continue;
                try
                {
                    // Windows needs seconds to refuse a connection, and the editor would wait for this lock.
                    if (!IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(place => place.Port == 8013)) throw new HttpRequestException();
                    Client.PostAsync("http://localhost:8013/", new StringContent(request)).GetAwaiter().GetResult().Dispose();
                    if (failed) SetState(editor, Playing);
                    failed = false;
                }
                catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException)
                {
                    // Without a viewer there is nothing to clear before the next start.
                    SetState(editor, Idle);
                    // A viewer that is still starting gets the position later, unless there is a newer one.
                    failed = Process.GetProcessesByName("MajdataView").Length > 0;
                    if (failed) Interlocked.CompareExchange(ref Pending, request, null);
                }
            }
            if (!failed) continue;
            Thread.Sleep(250);
            Signal.Set();
        }
    }

    // Every other request waits for a scroll that is on its way and drops one that is not sent yet.
    public static void BeforeRequest()
    {
        lock (Sending) Interlocked.Exchange(ref Pending, null);
    }
}

// Majdata reads the whole chart again for every step of the cursor, only to find the time at the cursor.
public static class MajdataLastChart
{
    private static string Text;
    private static float First;
    private static object Notes, Timings;
    // From which character on the chart is at which time.
    private static readonly List<int> Places = new List<int>();
    private static readonly List<double> Times = new List<double>();

    // True when the lists still belong to this text. Otherwise the app reads it and calls the other two methods.
    public static bool Known(string text, long position, float first, object notes, object timings, out double time)
    {
        time = 0;
        if (Text == null || notes != Notes || timings != Timings || first != First || text != Text)
        {
            Text = null;
            Places.Clear();
            Times.Clear();
            return false;
        }
        int place = Places.BinarySearch((int)Math.Min(position, int.MaxValue));
        if (place < 0) place = ~place - 1;
        if (place >= 0) time = Times[place];
        return true;
    }

    public static void Mark(int place, double time)
    {
        if (Times.Count > 0 && Times[Times.Count - 1] == time) return;
        Places.Add(place);
        Times.Add(time);
    }

    public static void Read(string text, float first, object notes, object timings)
    {
        Text = text;
        First = first;
        Notes = notes;
        Timings = timings;
    }
}
