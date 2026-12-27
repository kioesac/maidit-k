// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Runtime.Serialization;
using System.Text.Json;

internal static class VerifyEditor
{
    private sealed class Editor
    {
        public Assembly Assembly;
        public Type Timing;
        public Type Process;
        public Type Window;
        public Editor(string path)
        {
            string directory = Path.GetDirectoryName(path);
            AssemblyLoadContext context = new AssemblyLoadContext(Path.GetFileName(directory) + Guid.NewGuid(), false);
            context.Resolving += (sender, name) => {
                string file = Path.Combine(directory, name.Name + ".dll");
                if (!File.Exists(file)) file = Path.Combine(AppDirectory,name.Name + ".dll");
                return File.Exists(file) ? sender.LoadFromAssemblyPath(file) : null;
            };
            Assembly = context.LoadFromAssemblyPath(path);
            Timing = Assembly.GetType("MajdataEdit.SimaiTimingPoint",true);
            Process = Assembly.GetType("MajdataEdit.SimaiProcess",true);
            Window = Assembly.GetType("MajdataEdit.MainWindow",true);
        }

        public object Parse(string text)
        {
            return Parse(text,120f);
        }

        public object Parse(string text,float bpm)
        {
            object timing = Activator.CreateInstance(Timing,new object[] {1.0,0,0,text,bpm,1f});
            return Timing.GetMethod("getNotes").Invoke(timing,null);
        }

        public object Sound(string text)
        {
            Process.GetField("first").SetValue(null,0f);
            Process.GetField("other_commands").SetValue(null,"");
            Process.GetMethod("Serialize").Invoke(null,new object[] {"(120){4}" + text + ",,,,,",0L});
            object window = FormatterServices.GetUninitializedObject(Window);
            Window.GetMethod("generateSoundEffectList",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(window,new object[] {0.0,false});
            return Window.GetField("waitToBePlayed",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(window);
        }
    }

    private static string AppDirectory;
    private static int Checks;
    private static object Value(object target,string field) { return target.GetType().GetField(field).GetValue(target); }
    private static void Check(bool condition,string description)
    {
        Checks++;
        if (!condition) throw new Exception("FAIL: " + description);
    }

    private static List<Dictionary<string,object>> Fields(object values,bool ignoreMine = false)
    {
        List<Dictionary<string,object>> result = new List<Dictionary<string,object>>();
        foreach (object item in (IEnumerable)values)
            result.Add(item.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public)
                .Where(f => !ignoreMine || f.Name != "isMine" && f.Name != "isSlideMine")
                .ToDictionary(f => f.Name,f => f.GetValue(item)));
        return result;
    }

    private static object[] Notes(object values) { return ((IEnumerable)values).Cast<object>().ToArray(); }

    private static void CheckPreview(Editor editor)
    {
        Assembly preview = AssemblyLoadContext.GetLoadContext(editor.Assembly).LoadFromAssemblyPath(Path.Combine(AppDirectory,"MajdataPreview.dll"));
        Type renderer = preview.GetType("MajdataPreviewBar",true);
        MethodInfo split = renderer.GetMethod("GetSegments");
        Func<string,float,object[]> segments = (text,bpm) => {
            object note = Notes(editor.Parse(text,bpm))[0];
            return Notes(split.Invoke(null,new object[] {Value(note,"noteContent"),Value(note,"slideStartTime"),Value(note,"slideTime"),bpm}));
        };
        object wave = renderer.GetMethod("WaveColor").Invoke(null,null);
        Check((byte)wave.GetType().GetProperty("R").GetValue(wave) == 136 && (byte)wave.GetType().GetProperty("G").GetValue(wave) == 136 && (byte)wave.GetType().GetProperty("B").GetValue(wave) == 136 && (byte)wave.GetType().GetProperty("A").GetValue(wave) == 82,"waveform matches the reference's subdued gray");
        object[] screenshot = segments("7^6s2^3[8:3]",170f);
        Check(screenshot.Length == 3,"screenshot chain splits into three preview spans");
        int[] rows = {7,6,2};
        int[] weights = {8,31,8};
        double start = 1 + 60.0 / 170, duration = 60.0 / 170 * 1.5;
        int previousWeight = 0;
        for (int i = 0; i < screenshot.Length; i++)
        {
            Check((int)Value(screenshot[i],"Position") == rows[i],"chain segment uses its own starting-button row " + i);
            Check(Math.Abs((double)Value(screenshot[i],"Time") - (start + duration * previousWeight / 47)) < 1e-9,"chain segment start matches viewer weighting " + i);
            Check(Math.Abs((double)Value(screenshot[i],"Duration") - duration * weights[i] / 47) < 1e-9,"chain segment duration matches viewer weighting " + i);
            previousWeight += weights[i];
        }
        string[] paths = {"1-3-7","1^3-7","1v3-7","1<3-7","1>3-7","1V35-1","1p5-1","1q5-1","1pp5-1","1qq5-1","1s5-1","1z5-1","1w5-1"};
        string[] durations = {"[4:1]","[8:3]","[120#4:1]","[120#1.25]","[0.5##1.25]"};
        foreach (string path in paths)
            foreach (string time in durations)
                foreach (string mine in new[] {"","m"})
                {
                    object[] parts = segments(path + time + mine,120f);
                    Check(parts.Length == 2,"preview splits supported mine/normal shape and duration " + path + time + mine);
                    object note = Notes(editor.Parse(path + time + mine))[0];
                    Check(Math.Abs((double)Value(parts[0],"Time") - (double)Value(note,"slideStartTime")) < 1e-9 && Math.Abs((double)Value(parts[1],"Time") + (double)Value(parts[1],"Duration") - (double)Value(note,"slideStartTime") - (double)Value(note,"slideTime")) < 1e-9,"preview covers the complete shared duration " + path + time + mine);
                }
        object[] timed = segments("1-3[8:1]-7[120#1.25]",120f);
        Check(timed.Length == 2 && Math.Abs((double)Value(timed[0],"Duration") - .25) < 1e-9 && Math.Abs((double)Value(timed[1],"Duration") - 1.25) < 1e-9 && Math.Abs((double)Value(timed[1],"Time") - 1.75) < 1e-9,"explicit per-segment durations are preserved");
        Check(segments("1m-3m[4:1]-7[8:1]",120f).Length == 2,"duration-adjacent mine modifiers retain segment preview");
        Check(segments("1-5[4:1]",120f).Length == 1,"single slides retain their existing preview");
        foreach (string invalid in new[] {"","1-","1-3junk-7[4:1]","1-3[4:0]-7","1-3[0:1]-7[4:1]","1-3[NaN]-7[4:1]","1-9-3[4:1]"})
            Check(Notes(split.Invoke(null,new object[] {invalid,1.5,1.0,120f})).Length == 0,"incomplete/invalid preview text falls back safely " + invalid);
    }

    private static int Main(string[] args)
    {
        AppDirectory = Path.GetFullPath(args[0]);
        Editor patched = new Editor(Path.Combine(AppDirectory,"MajdataEdit.dll"));
        Editor original = new Editor(Path.GetFullPath(args[1]));
        string[] ordinary = {"1","12","1/5","1b","1x","1$","1$$","1h","1h[4:1]","1bh[4:1]","A1","B2f","C","Ch[4:1]","1-5[4:1]","1b-5[4:1]","1-5[4:1]b","1-5[4:1]*-7[4:1]","1-3-5[4:1]","1w5[4:1]","1?-5[4:1]"};
        foreach (string text in ordinary)
        {
            Check(JsonSerializer.Serialize(Fields(patched.Parse(text),true)) == JsonSerializer.Serialize(Fields(original.Parse(text))),"unchanged parsing " + text);
            Check(JsonSerializer.Serialize(Fields(patched.Sound(text))) == JsonSerializer.Serialize(Fields(original.Sound(text))),"unchanged sounds " + text);
        }
        var cases = new[] {
            new { Text="1m",Head=true,Path=false,Count=1 },
            new { Text="1bm",Head=true,Path=false,Count=1 },
            new { Text="1mx",Head=true,Path=false,Count=1 },
            new { Text="1$m",Head=true,Path=false,Count=1 },
            new { Text="1hm",Head=true,Path=false,Count=1 },
            new { Text="1mh[4:1]",Head=true,Path=false,Count=1 },
            new { Text="1h[4:1]m",Head=true,Path=false,Count=1 },
            new { Text="A1m",Head=true,Path=false,Count=1 },
            new { Text="Cm",Head=true,Path=false,Count=1 },
            new { Text="Ch[4:1]m",Head=true,Path=false,Count=1 },
            new { Text="1m-5[4:1]",Head=true,Path=false,Count=1 },
            new { Text="1-5[4:1]m",Head=false,Path=true,Count=1 },
            new { Text="1-5m[4:1]",Head=false,Path=true,Count=1 },
            new { Text="1m-5[4:1]m",Head=true,Path=true,Count=1 },
            new { Text="1m-3-5[4:1]m",Head=true,Path=true,Count=1 },
            new { Text="1m-5[4:1]m*-7[4:1]m",Head=true,Path=true,Count=2 },
            new { Text="1m/5",Head=true,Path=false,Count=2 },
            new { Text="1mw5[4:1]m",Head=true,Path=true,Count=1 } };
        foreach (var sample in cases)
        {
            object[] notes = Notes(patched.Parse(sample.Text));
            Check(notes.Length == sample.Count,"mine count " + sample.Text);
            Check((bool)Value(notes[0],"isMine") == sample.Head,"head flag " + sample.Text);
            Check((bool)Value(notes[0],"isSlideMine") == sample.Path,"path flag " + sample.Text);
            Check(!((string)Value(notes[0],"noteContent")).Contains('m'),"clean slide parser content " + sample.Text);
            string json = JsonSerializer.Serialize(Fields(notes));
            Check(json.Contains("\"isMine\":"),"mine survives JSON " + sample.Text);
            patched.Sound(sample.Text);
            Checks++;
        }
        // Mine path flags are independent of the path shape and the duration
        // spelling. Compare both placements across every existing slide shape.
        string[] paths = { "1-5", "1^3", "1v5", "1<5", "1>5", "1V35", "1p5", "1q5", "1pp5", "1qq5", "1s5", "1z5", "1w5", "1-3-5" };
        string[] durations = { "[4:1]", "[8:3]", "[120#4:1]", "[120#1.25]", "[0.5##1.25]" };
        foreach (string path in paths)
            foreach (string duration in durations)
                foreach (bool mineHead in new[] {false,true})
                {
                    string prefix = mineHead ? path.Insert(1,"m") : path;
                    object[] before = Notes(patched.Parse(prefix + "m" + duration));
                    object[] after = Notes(patched.Parse(prefix + duration + "m"));
                    string description = prefix + duration;
                    Check(before.Length == 1 && after.Length == 1,"both mine placements parse " + description);
                    Check(JsonSerializer.Serialize(Fields(before)) == JsonSerializer.Serialize(Fields(after)),"mine placements give identical notes " + description);
                    Check((bool)Value(before[0],"isSlideMine"),"mine path flag for " + description);
                    Check((bool)Value(before[0],"isMine") == mineHead,"independent mine head flag " + description);
                    Check(JsonSerializer.Serialize(Fields(patched.Sound(prefix + "m" + duration))) == JsonSerializer.Serialize(Fields(patched.Sound(prefix + duration + "m"))),"both mine placements have identical sound " + description);
                }
        foreach (string chain in new[] {"1-3m[4:1]-5[4:1]","1-3[4:1]m-5[4:1]","1-3[4:1]-5m[4:1]","1-3[4:1]-5[4:1]m"})
        {
            object[] notes = Notes(patched.Parse(chain));
            Check(notes.Length == 1 && (bool)Value(notes[0],"isSlideMine"),"mine placement on timed chain segment " + chain);
            Check(!(bool)Value(notes[0],"isMine"),"chain segment modifier does not affect head " + chain);
        }
        foreach (string mine in new[] {"1m","1bm","1h[4:1]m","A1m","Ch[4:1]m","1m-5[4:1]m","1mw5[4:1]m"})
        {
            foreach (Dictionary<string,object> sound in Fields(patched.Sound(mine)))
                foreach (var field in sound.Where(p => p.Key.StartsWith("has") && p.Key != "hasAnswer"))
                    Check(!(bool)field.Value,"no hit sound for " + mine + ":" + field.Key);
        }
        // A mine next to a normal note must preserve the normal hit sound.
        var mixed = Fields(patched.Sound("1m/5b"));
        Check(mixed.Any(s => (bool)s["hasBreak"]),"mixed normal break stays audible");
        Check(Fields(patched.Sound("1m-5[4:1]")).Any(s => (bool)s["hasSlide"]),"ordinary path after mine head stays audible");
        Check(Fields(patched.Sound("1-5[4:1]m")).Any(s => (bool)s["hasJudge"]),"ordinary head before mine path stays audible");
        foreach (string mineHold in new[] {"1mh[4:1]","Ch[4:1]m"})
            Check(Fields(patched.Sound(mineHold)).Count(s => (bool)s["hasAnswer"]) == 2,"mine hold retains start and end answer ticks " + mineHold);
        Check(Fields(patched.Sound("1hm")).Count(s => (bool)s["hasAnswer"]) == 1,"zero-length mine hold has one answer tick");
        MethodInfo waveColor = patched.Window.GetMethod("SetMineWaveformColor",BindingFlags.NonPublic|BindingFlags.Static);
        Type penType = waveColor.GetParameters()[0].ParameterType;
        Type colorType = waveColor.GetParameters()[1].ParameterType;
        object pink = colorType.GetProperty("Pink").GetValue(null);
        object pen = Activator.CreateInstance(penType,new[] {pink});
        object mineNote = Notes(patched.Parse("1m-5[4:1]"))[0];
        waveColor.Invoke(null,new[] {pen,pink,mineNote,(object)false});
        object purple = penType.GetProperty("Color").GetValue(pen);
        Check((byte)colorType.GetProperty("R").GetValue(purple) == 180 && (byte)colorType.GetProperty("G").GetValue(purple) == 107 && (byte)colorType.GetProperty("B").GetValue(purple) == 255,"mine head has purple waveform marker");
        waveColor.Invoke(null,new[] {pen,pink,mineNote,(object)true});
        Check(penType.GetProperty("Color").GetValue(pen).Equals(pink),"normal path retains waveform color after mine head");
        ((IDisposable)pen).Dispose();
        MethodInfo waveform = patched.Window.GetMethods(BindingFlags.Instance|BindingFlags.NonPublic)
            .Single(method => method.Name.StartsWith("<DrawWave>b__"));
        RuntimeHelpers.PrepareMethod(waveform.MethodHandle);
        Check(true,"the complete waveform drawing method compiles in the .NET JIT");
        CheckPreview(patched);
        Console.WriteLine("PASS: " + Checks + " editor checks (ordinary regression, mine parsing, JSON, sound, gray waveform, chain segment timing).");
        if (args.Length > 2)
        {
            var timings = new List<object>();
            string[] sample = { "1m/5", "2bm", "3$m", "3mh[2:1]", "4bmh[2:1]", "A1m", "Ch[2:1]m", "1m-5m[4:1]", "2-6[4:1]m", "3m-7[4:1]", "4m-6-8[2:1]m", "5mw1[4:1]m", "B2bm", "Ch[4:1]bm", "1/3/5/7" };
            double[] times = {2,2,2,2.1,2.1,2.2,2.3,3,4,5,6,8,8.1,8.2,10};
            for (int i = 0; i < sample.Length; i++)
            {
                object timing = Activator.CreateInstance(patched.Timing,new object[] {times[i],0,i,sample[i],120f,1f});
                object notes = patched.Timing.GetMethod("getNotes").Invoke(timing,null);
                timings.Add(new {time=times[i], currentBpm=120f,HSpeed=1f,rawTextPositionY=i,noteList=Fields(notes)});
            }
            File.WriteAllText(args[2],JsonSerializer.Serialize(new {title="Mine Note Verification",artist="Test",designer="Mine update",difficulty="MASTER",level="1",diffNum=4,timingList=timings}));
        }
        return 0;
    }
}
