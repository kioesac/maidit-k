// SPDX-License-Identifier: GPL-3.0-or-later
// Loaded only in a temporary copy of the real Majdata editor.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Un4seen.Bass;
using Un4seen.Bass.AddOn.Fx;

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

    private static object Result(string name)
    {
        return Editor.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,Type.EmptyTypes).Invoke(Editor,null);
    }

    // Stands in for the viewer: records every request.
    private sealed class Request { public int Control; public JsonElement Data; }
    private static readonly List<Request> Requests = new List<Request>();
    private static int Delay;
    private static volatile string Reply = "Hello!!!";

    private static double Position()
    {
        int music = (int)Field("bgmStream");
        return Bass.BASS_ChannelBytes2Seconds(music,Bass.BASS_ChannelGetPosition(music));
    }

    private static volatile HttpListener Server;

    private static void Listen()
    {
        HttpListener server = Server = new HttpListener();
        server.Prefixes.Add("http://localhost:8013/");
        server.Start();
        new Thread(() => {
            while (true)
            {
                HttpListenerContext context;
                try { context = server.GetContext(); }
                catch (Exception) when (Server != server) { return; } // stopped by CheckFirstScroll
                Request request = new Request();
                using (StreamReader reader = new StreamReader(context.Request.InputStream)) request.Data = JsonDocument.Parse(reader.ReadToEnd()).RootElement;
                request.Control = request.Data.GetProperty("control").GetInt32();
                lock (Requests) Requests.Add(request);
                Thread.Sleep(Delay);
                context.Response.Close(System.Text.Encoding.UTF8.GetBytes(Reply + "\r\n"),false);
            }
        }) { IsBackground = true }.Start();
    }

    // Lets the window work until the wanted requests have arrived.
    private static Request[] Wait(Func<Request[],bool> done,string description)
    {
        DateTime end = DateTime.Now.AddSeconds(5);
        while (true)
        {
            Editor.Dispatcher.Invoke(new Action(() => { }),DispatcherPriority.ContextIdle);
            Request[] now;
            lock (Requests) now = Requests.ToArray();
            if (done(now)) { Checks++; return now; }
            if (DateTime.Now > end) throw new Exception(description + ", got: " + string.Join(",",now.Select(request => request.Control)));
            Thread.Sleep(5);
        }
    }

    private static void Pump(int milliseconds)
    {
        DateTime end = DateTime.Now.AddMilliseconds(milliseconds);
        while (DateTime.Now < end) { Editor.Dispatcher.Invoke(new Action(() => { }),DispatcherPriority.ContextIdle); Thread.Sleep(5); }
    }

    private static void Clear() { lock (Requests) Requests.Clear(); }
    private static bool Sent(Request[] requests,params int[] controls) { return requests.Select(request => request.Control).SequenceEqual(controls); }
    private static float Start(Request request) { return request.Data.GetProperty("startTime").GetSingle(); }

    private static void CheckClock(Request start,string description)
    {
        Pump(150); // The sound needs a moment to start moving.
        double music = Position(), picture = Start(start) + (DateTime.Now.Ticks - start.Data.GetProperty("startAt").GetInt64()) / 1e7;
        Check(Math.Abs(picture - music) < .015,description + ": the picture clock and the music agree, difference " + (picture - music));
    }

    private static void CheckScrolling()
    {
        Bass.BASS_SetConfig(BASSConfig.BASS_CONFIG_GVOL_STREAM,0);
        MethodInfo scroll = Editor.GetType().GetMethod("ScrollWave",BindingFlags.Instance|BindingFlags.NonPublic);
        Action<double> move = delta => scroll.Invoke(Editor,new object[] {delta});
        // Opening a chart and choosing a difficulty prepares the viewer without a scroll.
        Request[] requests = Wait(now => now.Any(request => request.Control == 6),"Opening a chart sends its position");
        Pump(700);
        CheckFirstScroll(move);
        Clear();
        move(40);
        requests = Wait(now => now.Length == 1,"Scrolling sends one position");
        Check(requests[0].Control == 6 && Math.Abs(Start(requests[0]) - Position()) < .001 && Position() > 0,"Scrolling sends the music position");
        JsonElement chart = JsonDocument.Parse(File.ReadAllText(requests[0].Data.GetProperty("jsonPath").GetString())).RootElement;
        Check(chart.GetProperty("timingList").GetArrayLength() == 13 && chart.GetProperty("diffNum").GetInt32() == 4 && chart.GetProperty("title").GetString() == "Mine Update mixed","Scrolling writes the open chart for the viewer");
        Check(new[] {"noteSpeed","touchSpeed","audioSpeed","smoothSlideAnime","comboStatusType","backgroundCover","backgroundCoverOutside","videoFillsWindow","videoOnlyWhenRecording","showSensors","lightSensors","avoidMines","smallFirework","greenOutside"}.All(name => requests[0].Data.TryGetProperty(name,out _)),"Scrolling sends the viewer settings");

        Delay = 100;
        Clear();
        DateTime begin = DateTime.Now;
        for (int i = 0; i < 40; i++) { move(i % 4 == 0 ? -3 : 5); Pump(1); }
        Check((DateTime.Now - begin).TotalSeconds < 2,"A slow viewer does not slow down scrolling");
        requests = Wait(now => now.Length > 1 && Math.Abs(Start(now.Last()) - Position()) < .001,"The last position always arrives");
        Check(requests.Length < 25 && requests.All(request => request.Control == 6),"Positions the viewer has no time for are skipped: " + requests.Length);

        // Start while a position is on its way and another one is waiting.
        Clear();
        move(5); Pump(20); move(5); Pump(20);
        Call("TogglePlay",Enum.ToObject(Editor.GetType().GetNestedType("PlayMethod",BindingFlags.NonPublic),0));
        Delay = 0;
        requests = Wait(now => now.Any(request => request.Control == 0),"Playing after scrolling starts the viewer");
        Check(Sent(requests.SkipWhile(request => request.Control == 6).ToArray(),1,0),"Playing after scrolling clears the viewer, then starts it, got: " + string.Join(",",requests.Select(request => request.Control)));
        CheckClock(requests.Last(),"Start");
        Pump(300);
        Clear();
        Call("TogglePause");
        Pump(300); // Long enough for the sound device to go idle, like a real pause.
        Call("TogglePlay",Enum.ToObject(Editor.GetType().GetNestedType("PlayMethod",BindingFlags.NonPublic),0));
        requests = Wait(now => now.Length == 2,"Resuming");
        Check(Sent(requests,3,4),"Pausing and resuming still continues the same picture");
        CheckClock(requests.Last(),"Resume");
        Pump(100);
        Clear();
        move(20);
        requests = Wait(now => now.Length >= 2,"Scrolling while playing");
        Check(Sent(requests,3,6),"Scrolling while playing pauses, then moves the picture without clearing it");
        Clear();
        Call("TogglePlay",Enum.ToObject(Editor.GetType().GetNestedType("PlayMethod",BindingFlags.NonPublic),0));
        requests = Wait(now => now.Length == 2,"Playing after a scroll");
        Check(Sent(requests,1,0),"Playing after scrolling from a pause clears the viewer first");
        Call("ToggleStop");
        Pump(100);
        int source = BassFx.BASS_FX_TempoGetSource((int)Field("bgmStream"));
        Check(Bass.BASS_ChannelGetInfo(source).freq == 48000,"A 48000Hz chart opens without a warning");
    }

    private static void CheckFirstScroll(Action<double> move)
    {
        // Typing prepares the viewer too, once the typing rests.
        string text = (string)Result("GetRawFumenText");
        Clear();
        Call("SetRawFumenText","(120){4}1,2,3,\nE");
        Pump(200);
        lock (Requests) Check(Requests.Count == 0,"Typing waits for a pause");
        Request typed = Wait(now => now.Length == 1,"A pause in typing sends the chart")[0];
        JsonElement chart = JsonDocument.Parse(File.ReadAllText(typed.Data.GetProperty("jsonPath").GetString())).RootElement;
        Check(chart.GetProperty("timingList").GetArrayLength() == 3,"The viewer gets the typed chart");
        Call("SetRawFumenText",text.TrimEnd('\n'));
        Pump(800);
        Call("SetSavedState",true);

        // Without a viewer the position is dropped. With one that is still starting it arrives later.
        // The waiting request fails before the server says that it has stopped, so tell the thread first.
        HttpListener stopping = Server;
        Server = null;
        stopping.Stop();
        move(10);
        Pump(500);
        Check((int)Field("lastEditorState") == 1,"Without a viewer there is nothing to clear: " + Field("lastEditorState"));
        string program = Path.Combine(Directory,"MajdataView.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory,"ping.exe"),program,true);
        using (Process starting = Process.Start(new ProcessStartInfo(program,"-n 30 127.0.0.1") { CreateNoWindow = true }))
        {
            Clear();
            move(10); Pump(400); move(10);
            Pump(400);
            Listen();
            Request late = Wait(now => now.Length > 0,"A starting viewer gets the position later")[0];
            Check(Math.Abs(Start(late) - Position()) < .001,"A starting viewer gets the newest position");
            Pump(600);
            lock (Requests) Check(Requests.Count == 1,"The position arrives once");
            Check((int)Field("lastEditorState") == 0,"The next start clears the viewer: " + Field("lastEditorState"));
            starting.Kill();
            starting.WaitForExit();
        }
    }

    private static void CheckEditing()
    {
        RichTextBox box = (RichTextBox)Field("FumenContent");
        Menu menu = (Menu)((MenuItem)Field("MenuEdit")).Parent;
        Check(menu.Items.OfType<MenuItem>().All(item => !"GitHub".Equals(item.Header)) && menu.Items.Count == 6,"The GitHub menu is gone and the others stay: " + menu.Items.Count);
        Check((string)Field("MAJDATA_VERSION_STRING") == "v1.0.7","Update checks compare with this release");
        MenuItem mine = ((MenuItem)Field("MenuEdit")).Items.OfType<MenuItem>().Single(item => item.InputGestureText == "Ctrl+M");
        Check((string)mine.Header == "Make Mine / Undo Mine","Edit menu names the mine tool: " + mine.Header);
        InputBinding key = box.InputBindings.Cast<InputBinding>().Single(binding => binding.Gesture is KeyGesture && ((KeyGesture)binding.Gesture).Key == Key.M);
        string original = (string)Result("GetRawFumenText");
        // Several lines, because the editor stores every line as its own paragraph.
        Call("SetRawFumenText","(120){4}1,2h[4:1],\n1-5[4:1],\n\nA1/3b,\nE");
        string plain = (string)Result("GetRawFumenText");
        box.SelectAll();
        ((RoutedCommand)key.Command).Execute(null,box);
        Check((string)Result("GetRawFumenText") == "(120){4}1m,2hm[4:1],\n1m-5m[4:1],\n\nA1m/3bm,\nE\n","The mine key marks every selected note: " + Result("GetRawFumenText"));
        ((RoutedCommand)key.Command).Execute(null,box);
        Check((string)Result("GetRawFumenText") == plain,"The mine key pressed again restores the text: " + Result("GetRawFumenText"));

        Call("SetRawFumenText","(120){4}1,2,\n3,5h[4:1,\n4,\nE");
        Pump(700);
        Label errors = ((Grid)((TextBox)Field("OffsetTextBox")).Parent).Children.OfType<Label>().Single(label => label.Cursor == Cursors.Hand);
        Check((string)errors.Content == "Errors: 1","The window counts broken notes while typing: " + errors.Content);
        RenderWindow("editor-errors.png",Editor,1);
        errors.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        Pump(200);
        Window list = Application.Current.Windows.Cast<Window>().Single(window => window.GetType().Assembly.GetName().Name == "MajdataPreview" || window.Title == "Syntax check");
        RenderWindow("syntax-check.png",list,1);
        ListBox problems = Children<ListBox>(list).Single();
        Check(problems.Items.Count == 1,"The syntax window lists the problem");
        problems.SelectedIndex = 0;
        problems.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(problems),0,Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Check(box.Selection.Text == "5h[4:1","Choosing a problem selects its text: " + box.Selection.Text);
        list.Close();
        CheckReading(box);
        CheckMineWindow(box);
        Call("SetRawFumenText",original.TrimEnd('\n'));
        Pump(700);
        Call("SetSavedState",true);
        Check(errors.Content == null,"The count disappears when nothing is broken");
    }

    // The remembered text and cursor place must always be what the text box says.
    private static void CheckReading(RichTextBox box)
    {
        Action<string> same = when => {
            string text = new TextRange(box.Document.ContentStart,box.Document.ContentEnd).Text.Replace("\r",""), before = new TextRange(box.Document.ContentStart,box.CaretPosition).Text.Replace("\r","");
            Check((string)Result("GetRawFumenText") == text && (long)Result("GetRawFumenPosition") == before.Length,"The text and the cursor are current " + when + ": " + Result("GetRawFumenPosition") + ", " + before.Length);
        };
        // Majdata only writes the line number when the cursor moves.
        List<string> late = new List<string>();
        int moves = 0;
        RoutedEventHandler moved = (sender,e) => {
            moves++;
            string before = new TextRange(box.Document.ContentStart,box.CaretPosition).Text.Replace("\r",""), line = (string)((Label)Field("NoteNowText")).Content;
            if (line != "Line " + (before.Count(letter => letter == '\n') + 1) || (long)Result("GetRawFumenPosition") != before.Length) late.Add(line + " with " + before.Replace("\n","/"));
        };
        box.SelectionChanged += moved;
        Call("SetRawFumenText","(120){4}1,2,\n3,4,\nE");
        same("after a new text");
        box.CaretPosition = box.Document.Blocks.ElementAt(1).ContentStart;
        same("after a click");
        box.CaretPosition.InsertTextInRun("5,");
        same("after typing");
        box.CaretPosition = box.CaretPosition.InsertParagraphBreak();
        same("after a new line");
        box.Undo();
        same("after undo");
        box.CaretPosition = box.Document.ContentEnd;
        same("at the end");
        box.SelectionChanged -= moved;
        Check(moves > 3 && late.Count == 0,"The line number is current after each of " + moves + " moves: " + string.Join(" | ",late.ToArray()));
    }

    private static void CheckMineWindow(RichTextBox box)
    {
        MenuItem tools = (MenuItem)((MenuItem)Field("MenuMuriCheck")).Parent, item = tools.Items.OfType<MenuItem>().Last();
        Check((string)item.Header == "Mine Check","The Tools menu has the mine check: " + item.Header);
        Func<string,Window> open = text => {
            Call("SetRawFumenText",text);
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Pump(200);
            return Application.Current.Windows.Cast<Window>().Single(window => window.Title == "Mine Check");
        };
        Window list = open("(120){4}1m,2h[2:1],\n3/2m,4m,\nE");
        RenderWindow("mine-check.png",list,1);
        ListBox mines = Children<ListBox>(list).Single();
        Check(mines.Items.Count == 1,"The mine check lists the mines that are touched: " + mines.Items.Count);
        mines.SelectedIndex = 0;
        mines.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(mines),0,Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Check(box.Selection.Text == "3/2m","Choosing a mine selects its group: " + box.Selection.Text);
        // The sound of ALL PERFECT only plays when no mine goes off.
        MethodInfo sounds = Editor.GetType().GetMethod("generateSoundEffectList",BindingFlags.Instance|BindingFlags.NonPublic);
        Func<int> perfect = () => { sounds.Invoke(Editor,new object[] {0.0,true}); return ((System.Collections.IEnumerable)Field("waitToBePlayed")).Cast<object>().Count(sound => (bool)sound.GetType().GetField("hasAllPerfect").GetValue(sound)); };
        object setting = Field("editorSetting");
        FieldInfo avoid = setting.GetType().GetField("avoidMines");
        avoid.SetValue(setting,true);
        Check(perfect() == 0,"A mine that goes off leaves out the ALL PERFECT sound");
        avoid.SetValue(setting,false);
        Check(perfect() == 1,"Without the setting the ALL PERFECT sound stays");
        avoid.SetValue(setting,true);
        open("(120){4}1m,2,\nE");
        Check(mines.Items.Count == 0 && Children<TextBlock>(list).Any(text => text.Text == "The player touches no mines"),"The mine check has nothing to list: " + mines.Items.Count);
        Check(perfect() == 1,"Avoided mines keep the ALL PERFECT sound");
        list.Close();
    }

    private static void CheckExport()
    {
        Type range = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name == "MajdataPreview").GetType("MajdataExportRange");
        Func<string,double> seconds = text => (double)range.GetMethod("Seconds").Invoke(null,new object[] {text});
        foreach (var good in new[] { new { Text="",Time=0.0 }, new { Text=" 12 ",Time=12.0 }, new { Text="7.25",Time=7.25 }, new { Text="7,25",Time=7.25 }, new { Text="1:05.5",Time=65.5 }, new { Text="10:00",Time=600.0 } })
            Check(seconds(good.Text) == good.Time,"\"" + good.Text + "\" is a time of " + good.Time + ": " + seconds(good.Text));
        foreach (string wrong in new[] {"abc","-3","1:","1:2:3","1e3","NaN",":"}) Check(double.IsNaN(seconds(wrong)),"\"" + wrong + "\" is no time");
        FieldInfo from = range.GetField("From"), to = range.GetField("To");
        // The window is modal, so its answers are given by a later turn of the message loop.
        Func<Action<Window,TextBox[],Button[]>,bool> ask = answer => {
            Exception problem = null;
            Editor.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(() => {
                Window window = Editor.OwnedWindows.Cast<Window>().Single(child => child.IsVisible);
                try { answer(window,Children<TextBox>(window).ToArray(),Children<Button>(window).OrderByDescending(button => button.IsDefault).ToArray()); }
                catch (Exception exception) { problem = exception; }
                if (window.IsVisible) window.Close();
            }));
            bool result = (bool)range.GetMethod("Ask").Invoke(null,new object[] {Editor});
            if (problem != null) throw problem;
            return result;
        };
        Action<Button> press = button => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(ask((window,boxes,buttons) => { RenderWindow("export.png",window,2); press(buttons[0]); }) && (float)from.GetValue(null) == 0 && (float)to.GetValue(null) == 0,"Empty times export the whole song");
        Check(!ask((window,boxes,buttons) => {
            foreach (string[] wrong in new[] { new[] {"x",""}, new[] {"","x"}, new[] {"5","5"}, new[] {"5","4"}, new[] {"5","0"}, new[] {"99",""} })
            {
                boxes[0].Text = wrong[0];
                boxes[1].Text = wrong[1];
                press(buttons[0]);
                TextBlock problem = Children<TextBlock>(window).Single(text => text.Foreground == Brushes.Firebrick);
                Check(window.IsVisible && problem.IsVisible && problem.Text != "","A wrong part is not exported: " + string.Join(" to ",wrong));
            }
            RenderWindow("export-wrong.png",window,2);
        }) && (float)from.GetValue(null) == 0,"Closing the window does not export");
        Check(ask((window,boxes,buttons) => { boxes[0].Text = "0:03.5"; boxes[1].Text = "99"; press(buttons[0]); }) && (float)from.GetValue(null) == 3.5f && (float)to.GetValue(null) == 0,"An end after the song is the end of the song");
        Check(ask((window,boxes,buttons) => { boxes[0].Text = "0:03.5"; boxes[1].Text = "8"; press(buttons[0]); }) && (float)from.GetValue(null) == 3.5f && (float)to.GetValue(null) == 8,"A part is exported");
        int music = (int)Field("bgmStream");
        double stood = Position();
        Check(ask((window,boxes,buttons) => {
            Bass.BASS_ChannelSetPosition(music,1.2345);
            press(buttons[1]);
            Check(boxes[0].Text == "0:01.234" || boxes[0].Text == "0:01.235","The start is the current position: " + boxes[0].Text);
            Bass.BASS_ChannelSetPosition(music,4.5);
            press(buttons[2]);
            Check(boxes[1].Text == "0:04.500" && boxes[0].Text.StartsWith("0:01.23"),"The end is the current position: " + boxes[1].Text);
            RenderWindow("export-position.png",window,2);
            press(buttons[0]);
        }) && Math.Abs((float)from.GetValue(null) - 1.2345) < .002 && (float)to.GetValue(null) == 4.5f,"A part between two positions is exported");
        Bass.BASS_ChannelSetPosition(music,stood);
        Check((string)range.GetMethod("Text").Invoke(null,new object[] {125.9996}) == "2:06.000" && (string)range.GetMethod("Text").Invoke(null,new object[] {0.0}) == "0:00.000","Positions are written as minutes and seconds");
        from.SetValue(null,3.5f);
        to.SetValue(null,8f);
        JsonElement sent = FilledRequest();
        Check(Math.Abs(sent.GetProperty("startTime").GetSingle() - 3.5 - Position()) < .001 && sent.GetProperty("exportEnd").GetSingle() == 8,"The viewer request carries the part");
        Check(sent.GetProperty("exportHeight").GetInt32() == 0 && sent.GetProperty("exportRate").GetInt32() == 60,"An export without other choices is as big as the window, with 60 pictures a second");
        Check(ask((window,boxes,buttons) => {
            ComboBox[] choices = Children<ComboBox>(window).ToArray();
            Check(choices.Length == 2 && choices[0].SelectedIndex == 0 && choices[0].Items.Count == 3 && choices[1].SelectedIndex == 0 && choices[1].Items.Count == 2,"The export window has sizes and frame rates");
            choices[0].SelectedIndex = 2;
            choices[1].SelectedIndex = 1;
            press(buttons[0]);
        }),"A size and a frame rate can be chosen");
        sent = FilledRequest();
        Check(sent.GetProperty("exportHeight").GetInt32() == 1080 && sent.GetProperty("exportRate").GetInt32() == 30,"The viewer request carries the size and the frame rate");
        Check(Saved("exportHeight").GetInt32() == 1080 && Saved("exportRate").GetInt32() == 30,"The size and the frame rate are saved");
        Check(!ask((window,boxes,buttons) => { ComboBox[] choices = Children<ComboBox>(window).ToArray(); Check(choices[0].SelectedIndex == 2 && choices[1].SelectedIndex == 1,"The export window starts with the last choices"); choices[0].SelectedIndex = 1; }) && (int)Setting("exportHeight") == 1080,"Closing the window keeps the last choices");
        range.GetMethod("Reset").Invoke(null,null);
        sent = FilledRequest();
        Check(Math.Abs(sent.GetProperty("startTime").GetSingle() - Position()) < .001 && sent.GetProperty("exportEnd").GetSingle() == 0,"The next request is not about that part");
        CheckProgress(press);
    }

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr window);

    private static void CheckProgress(Action<Button> press)
    {
        MethodInfo mix = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name == "MajdataPreview").GetType("MajdataExportProgress").GetMethod("Mix");
        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(Editor).Handle;
        Func<Window> progress = () => Editor.OwnedWindows.Cast<Window>().SingleOrDefault(window => window.GetType().Name == "MajdataExportProgress" && window.IsVisible);
        Func<string> text = () => Children<TextBlock>(progress()).First().Text;
        Func<bool> idle = () => !(bool)Field("isPlaying") && ((Button)Field("Op_Button")).IsEnabled && Field("lastEditorState").ToString() == "Start";
        // What the editor does before it mixes the sound of an export.
        Func<Action,Action,bool> start = (work,meanwhile) => {
            Editor.GetType().GetField("isPlaying",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).SetValue(Editor,true);
            ((Button)Field("Op_Button")).IsEnabled = false;
            Exception problem = null;
            Editor.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(() => { try { meanwhile(); } catch (Exception exception) { problem = exception; } }));
            bool goes = (bool)mix.Invoke(null,new object[] {System.Threading.Tasks.Task.Run(work),Editor});
            if (problem != null) throw problem;
            return goes;
        };
        Reply = "0/120";
        Check(start(() => Thread.Sleep(400),() => Check(progress() != null && !IsWindowEnabled(handle) && Children<ProgressBar>(progress()).Single().IsIndeterminate,"A window shows that the sound is mixed, and the editor waits")),"The export goes on after the sound");
        Check(IsWindowEnabled(handle),"The editor can be used while the video is made");
        Pump(700);
        Check(!text().Contains("%") && Children<ProgressBar>(progress()).Single().IsIndeterminate,"Nothing is made yet: " + text());
        Reply = "30/120";
        Pump(700);
        Check(text() == "25%" && Children<ProgressBar>(progress()).Single().Value == 30,"The window shows a quarter: " + text());
        Pump(1000);
        Check(System.Text.RegularExpressions.Regex.IsMatch(text(),"^25%, 0:0[2-9] left$"),"The window shows the time left: " + text());
        RenderWindow("export-progress.png",progress(),2);
        Reply = "Hello!!!";
        Pump(700);
        Check(progress() == null && idle(),"After the export the editor can play again");
        Reply = "30/120";
        Check(start(() => { },() => { }),"Another export starts");
        Clear();
        press(Children<Button>(progress()).Single());
        Wait(now => now.Any(request => request.Control == 1),"Cancel stops the viewer");
        Check(progress() == null && !(bool)Field("isPlaying") && ((Button)Field("Op_Button")).IsEnabled,"Cancel closes the window, and the editor can play again");
        Clear();
        Check(!start(() => Thread.Sleep(400),() => progress().Close()),"Closing the window while the sound is mixed cancels the export");
        Check(progress() == null && idle(),"The editor can play again after that");
        bool thrown = false;
        try { start(() => { throw new Exception("broken sound"); },() => { }); }
        catch (TargetInvocationException exception) { thrown = exception.InnerException is AggregateException; }
        Check(thrown && progress() == null && idle() && IsWindowEnabled(handle),"An error of the sound is passed on, and the editor can play again");
        Reply = "Hello!!!";
    }

    // The viewer request is filled by the code the editor uses, without sending it.
    private static JsonElement FilledRequest()
    {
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
        return JsonDocument.Parse((string)json.GetMethod("SerializeObject",new[] {typeof(object)}).Invoke(null,new[] {request})).RootElement;
    }

    private static IEnumerable<T> Children<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root,i);
            if (child is T) yield return (T)child;
            foreach (T nested in Children<T>(child)) yield return nested;
        }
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
        // A normal shutdown would ask to save the changed chart and wait.
        Environment.Exit(1);
    }

    public static void Schedule(object window)
    {
        Directory = Environment.GetEnvironmentVariable("MAJDATA_MINE_EDITOR_VERIFY_DIR");
        if (Directory == null) return;
        Editor = (Window)window;
        Listen();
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
        // The spectrum keeps one picture and draws it again.
        System.Windows.Controls.Image spectrum = (System.Windows.Controls.Image)Field("FFTImage");
        ImageSource[] drawn = new ImageSource[2];
        int[] blue = new int[2];
        for (int i = 0; i < 2; i++)
        {
            Call("DrawFFT");
            Pump(20);
            drawn[i] = spectrum.Source;
            int[] line = new int[255 * 255];
            ((WriteableBitmap)drawn[i]).CopyPixels(line,255 * 4,0);
            blue[i] = line.Count(pixel => pixel == unchecked((int)0xFF87CEFA));
        }
        Check(drawn[0] == drawn[1] && blue[0] > 200 && blue[1] > 200 && blue[1] < 5000,"The spectrum is drawn in one picture, blue pixels: " + blue[0] + " " + blue[1]);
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
        // The added names are removed, as in a file written by an earlier version.
        File.WriteAllLines("EditorSetting.json",File.ReadAllLines("EditorSetting.json").Where(line => !line.Contains("MineKey") && !line.Contains("backgroundCoverOutside") && !line.Contains("videoFillsWindow") && !line.Contains("videoOnlyWhenRecording") && !line.Contains("showSensors") && !line.Contains("lightSensors") && !line.Contains("avoidMines") && !line.Contains("smallFirework") && !line.Contains("greenOutside") && !line.Contains("exportHeight") && !line.Contains("exportRate")));
        string text = File.ReadAllText("EditorSetting.json");
        Check(!text.Contains("Outside") && !text.Contains("videoFills") && !text.Contains("videoOnly") && !text.Contains("avoidMines") && text.Contains("backgroundCover"),"Old settings file has none of the new fields");
        Call("ReadEditorSetting");
        Check(!(bool)Setting("videoFillsWindow") && !(bool)Setting("greenOutside") && !(bool)Setting("videoOnlyWhenRecording") && !(bool)Setting("showSensors") && (bool)Setting("lightSensors") && (bool)Setting("avoidMines") && !(bool)Setting("smallFirework") && (float)Setting("backgroundCoverOutside") == 0.6f && (int)Setting("exportHeight") == 0 && (int)Setting("exportRate") == 60,"Old settings file gives the new defaults");
        Check((string)Setting("MineKey") == "Ctrl+M","Old settings file gives the default mine key");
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
    private static CheckBox Green(Window panel) { return (CheckBox)panel.FindName("GreenOutside"); }
    private static CheckBox Only(Window panel) { return (CheckBox)panel.FindName("VideoOnlyWhenRecording"); }

    private static CheckBox Sensors(Window panel) { return (CheckBox)panel.FindName("ShowSensors"); }
    private static CheckBox Light(Window panel) { return (CheckBox)panel.FindName("LightSensors"); }
    private static CheckBox Small(Window panel) { return (CheckBox)panel.FindName("SmallFirework"); }
    private static CheckBox Mines(Window panel) { return (CheckBox)panel.FindName("AvoidMines"); }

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
        StackPanel line = (StackPanel)fills.Parent, green = (StackPanel)Green(panel).Parent, next = (StackPanel)Only(panel).Parent, sensors = (StackPanel)Sensors(panel).Parent, light = (StackPanel)Light(panel).Parent, mines = (StackPanel)Mines(panel).Parent, last = (StackPanel)Small(panel).Parent;
        int row = Grid.GetRow(inside);
        Check(Grid.GetRow(outside) == row + 1 && Grid.GetRow(line) == row + 2 && Grid.GetRow(green) == row + 3 && Grid.GetRow(next) == row + 4 && Grid.GetRow(sensors) == row + 5 && Grid.GetRow(light) == row + 6 && Grid.GetRow(mines) == row + 7 && Grid.GetRow(last) == row + 8,"New settings follow the inside dim row");
        int[] rows = grid.Children.Cast<UIElement>().Where(child => Grid.GetColumn(child) == 0).Select(child => Grid.GetRow(child)).OrderBy(value => value).ToArray();
        Check(rows.SequenceEqual(Enumerable.Range(0,grid.RowDefinitions.Count)),"Every settings row holds exactly one entry: " + string.Join(",",rows));
        Check(outside.ActualHeight == inside.ActualHeight && outside.ActualWidth == inside.ActualWidth && outside.Background == inside.Background && outside.Foreground == inside.Foreground,"Outside dim box matches the inside box");
        ComboBox language = (ComboBox)panel.FindName("LanguageComboBox");
        Func<string> labels = () => string.Join("|",grid.Children.OfType<Label>().Where(label => Grid.GetRow(label) == row || Grid.GetRow(label) == row + 1).OrderBy(label => Grid.GetRow(label)).Concat(line.Children.OfType<Label>()).Concat(green.Children.OfType<Label>()).Concat(next.Children.OfType<Label>()).Concat(sensors.Children.OfType<Label>()).Concat(light.Children.OfType<Label>()).Concat(mines.Children.OfType<Label>()).Concat(last.Children.OfType<Label>()).Select(label => (string)label.Content));
        string[] expected = { "背景暗度（内侧）|背景暗度（外侧）|视频填满整个窗口|圆圈外显示绿色（抠像用）|仅在录制时显示视频|显示触摸感应区|触摸时感应区发光|自动演奏避开地雷|小型触摸烟花","Background Dim (inside)|Background Dim (outside)|Video fills whole window|Green outside (chroma key)|Show video only when recording|Show sensors|Touched sensors light up|Autoplay avoids mines|Small touch fireworks","背景の暗さ（内側）|背景の暗さ（外側）|動画をウィンドウ全体に表示|円の外側を緑にする（クロマキー用）|録画時のみ動画を表示|センサーを表示|触れたセンサーを光らせる|オートプレイでマインを避ける|タッチの花火を小さくする" };
        foreach (int index in new[] {0,2,1})
        {
            language.SelectedIndex = index;
            panel.Dispatcher.Invoke(new Action(() => { }),DispatcherPriority.ContextIdle);
            Check(labels() == expected[index],"Settings labels follow the language: " + labels());
            RenderWindow("settings-" + index + ".png",panel,2);
        }
        Check(fills.IsChecked == false && Green(panel).IsChecked == false && Green(panel).IsEnabled && Only(panel).IsChecked == false && Sensors(panel).IsChecked == false && Light(panel).IsChecked == true && !Light(panel).IsEnabled && Mines(panel).IsChecked == true && Small(panel).IsChecked == false && outside.Text == "0.6" && !outside.IsEnabled,"Settings start with the defaults and a disabled outside box");
        fills.IsChecked = true;
        Check(outside.IsEnabled && !Green(panel).IsEnabled,"Outside box is enabled while the video fills the window, and green is not");
        fills.IsChecked = false;
        Check(!outside.IsEnabled && Green(panel).IsEnabled,"Outside box is disabled again");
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
        Green(panel).IsChecked = Only(panel).IsChecked = Sensors(panel).IsChecked = Small(panel).IsChecked = true;
        Check(Light(panel).IsEnabled,"The light can be turned off while the sensors show");
        Light(panel).IsChecked = Mines(panel).IsChecked = false;
        RenderWindow("settings.png",panel,2);
        Click(panel,"Save_Button");
        Check(!panel.IsVisible,"Saving closes the settings window");
        Check(Saved("videoFillsWindow").GetBoolean() && Saved("greenOutside").GetBoolean() && Saved("videoOnlyWhenRecording").GetBoolean() && Saved("showSensors").GetBoolean() && !Saved("lightSensors").GetBoolean() && !Saved("avoidMines").GetBoolean() && Saved("smallFirework").GetBoolean() && Saved("backgroundCoverOutside").GetSingle() == 0.25f && Saved("backgroundCover").GetSingle() == 0.4f,"Settings file holds the saved values");
    }

    private static void CheckSavedSettings()
    {
        Call("ReadEditorSetting");
        Window panel = OpenSettings();
        Check(Fills(panel).IsChecked == true && Green(panel).IsChecked == true && !Green(panel).IsEnabled && Only(panel).IsChecked == true && Sensors(panel).IsChecked == true && Light(panel).IsChecked == false && Light(panel).IsEnabled && Mines(panel).IsChecked == false && Small(panel).IsChecked == true && Outside(panel).IsEnabled && Outside(panel).Text == "0.25" && ((TextBox)panel.FindName("ViewerCover")).Text == "0.4","Reopened settings show the saved values");
        int rows = ((Grid)panel.Content).RowDefinitions.Count;
        panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        Check(((Grid)panel.Content).RowDefinitions.Count == rows,"A repeated Loaded event does not add the rows twice");
        Outside(panel).Text = "0.9";
        Fills(panel).IsChecked = Green(panel).IsChecked = Only(panel).IsChecked = Sensors(panel).IsChecked = Small(panel).IsChecked = false;
        Light(panel).IsChecked = Mines(panel).IsChecked = true;
        Click(panel,"Cancel_Button");
        Check((bool)Setting("videoFillsWindow") && (bool)Setting("greenOutside") && (bool)Setting("videoOnlyWhenRecording") && (bool)Setting("showSensors") && !(bool)Setting("lightSensors") && !(bool)Setting("avoidMines") && (bool)Setting("smallFirework") && (float)Setting("backgroundCoverOutside") == 0.25f,"Cancel keeps the saved values");

        JsonElement sent = FilledRequest();
        Check(sent.GetProperty("videoFillsWindow").GetBoolean() && sent.GetProperty("greenOutside").GetBoolean() && sent.GetProperty("videoOnlyWhenRecording").GetBoolean() && sent.GetProperty("showSensors").GetBoolean() && !sent.GetProperty("lightSensors").GetBoolean() && !sent.GetProperty("avoidMines").GetBoolean() && sent.GetProperty("smallFirework").GetBoolean() && sent.GetProperty("backgroundCoverOutside").GetSingle() == 0.25f && sent.GetProperty("backgroundCover").GetSingle() == 0.4f,"Viewer request JSON carries the new values");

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
                Check(Editor.Title == "maidit-k v1.0.7","Editor starts with the maidit-k release title");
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
                Check(Editor.Title.StartsWith("maidit-k v1.0.7 - "),"Editor retains the release title with a chart open: " + Fixtures[Fixture]);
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
                int music = (int)Field("bgmStream");
                double length = Bass.BASS_ChannelBytes2Seconds(music,Bass.BASS_ChannelGetLength(music));
                Check(Math.Abs(length - 16) < .1,"Music is scanned first, so its length and jumps are exact: " + Fixtures[Fixture] + " " + length);
                Fixture++;
                if (Fixture < Fixtures.Length) { Phase = 2; return; }
                // These checks let the window work, which would run this timer again.
                Timer.Stop();
                CheckScrolling();
                CheckEditing();
                CheckExport();
                Timer.Start();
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
                File.WriteAllText(Path.Combine(Directory,"result.txt"),"PASS: " + Checks + " real editor UI checks (maidit-k launcher and title, startup, empty resize, opening normal/mine/mixed charts, audio decoding, difficulty switching, gray waveform pixels, chain segment rows, zoom, loaded resize, scrolling the viewer, clock and music, mine key, syntax check, settings window, saved settings, viewer request).");
                Application.Current.Shutdown(0);
            }
        }
        catch (Exception exception) { Fail(exception); }
    }
}
