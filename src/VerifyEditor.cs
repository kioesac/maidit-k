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
        MethodInfo split = preview.GetType("MajdataSlidePath",true).GetMethod("GetSegments");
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

    private static void CheckTouchSlides(Editor editor)
    {
        Type paths = AssemblyLoadContext.GetLoadContext(editor.Assembly).LoadFromAssemblyPath(Path.Combine(AppDirectory,"MajdataPreview.dll")).GetType("MajdataSlidePath",true);
        Func<string,string,string,string,object[]> arrows = (from,shape,via,to) => { object found = paths.GetMethod("Arrows").Invoke(null,new object[] {from,shape,via,to}); return found == null ? null : Notes(found); };
        Func<object[],string> sensors = list => string.Join(" ",list.Select(a => (string)Value(a,"Sensor")).Where((s,i) => i == 0 || s != (string)Value(list[i - 1],"Sensor")));
        Func<object,string,float> number = (arrow,field) => (float)Value(arrow,field);
        // The same arrows as Majdata's own straight slide.
        object[] line = arrows("1","-","","5");
        Check(line.Length == 19 && Math.Abs(number(line[0],"X") - 1.657) < 0.03 && Math.Abs(number(line[0],"Y") - 4.012) < 0.03 && Math.Abs(number(line[0],"Angle") + 112.5) < 0.01,"straight arrows stand like Majdata's");
        // The sensors in the approved guide picture. Circles inside only touch the edge of the E sensors, so theirs depend on the exact step.
        foreach (var sample in new[] { new { Text="B1-5",Sensors="B1 C B5 A5" }, new { Text="1-B5",Sensors="A1 B1 C B5" }, new { Text="C-C",Sensors="" }, new { Text="B7vB1",Sensors="B7 C B1" }, new { Text="1VB73",Sensors="A1 E1 B8 B7 C B3 A3" }, new { Text="B1V35",Sensors="B1 B2 E3 A3 D4 E4 A4 E5 D5 A5" }, new { Text="E1-E4",Sensors="E1 B1 C B3 E4" }, new { Text="B1<5",Sensors="B1 E1 B8 E8 A7 D7 A6 D6 A5" } })
        {
            object[] parts = Notes(paths.GetMethod("GetSegments").Invoke(null,new object[] {sample.Text + "[4:1]",1.0,1.0,120f}));
            string found = parts.Length == 0 ? "" : sensors(arrows((string)Value(parts[0],"From"),(string)Value(parts[0],"Shape"),(string)Value(parts[0],"Via"),(string)Value(parts[0],"To")));
            Check(found == sample.Sensors,"sensors of " + sample.Text + ": " + found);
        }
        // Circles: the way round, and the distance from the middle.
        foreach (var sample in new[] { new { Text="B1>B3",Way=-90 }, new { Text="B1<B3",Way=270 }, new { Text="B4>B6",Way=270 }, new { Text="B4<B6",Way=-90 }, new { Text="B1^B3",Way=-90 }, new { Text="B1^B7",Way=90 }, new { Text="B8^B2",Way=-90 }, new { Text="B1^B5",Way=-180 }, new { Text="B5^B1",Way=180 }, new { Text="B2>B2",Way=-360 }, new { Text="E1>8",Way=-337 } })
        {
            string from = sample.Text.Substring(0,2), to = sample.Text.Substring(3);
            object[] found = arrows(from,sample.Text.Substring(2,1),"",to);
            double turned = 0, before = 0;
            float[] start = (float[])paths.GetMethod("Position").Invoke(null,new object[] {from}), end = (float[])paths.GetMethod("Position").Invoke(null,new object[] {to});
            before = Math.Atan2(start[1],start[0]);
            foreach (double angle in found.Select(a => Math.Atan2(number(a,"Y"),number(a,"X"))).Append(Math.Atan2(end[1],end[0])))
            {
                turned += Math.IEEERemainder(angle - before,2 * Math.PI);
                before = angle;
            }
            Check(Math.Abs(turned * 180 / Math.PI - sample.Way) < 1,sample.Text + " turns " + sample.Way + " degrees, not " + turned * 180 / Math.PI);
        }
        object[] ring = arrows("B1",">","","B5");
        Check(ring.All(a => Math.Abs(Math.Sqrt(number(a,"X") * number(a,"X") + number(a,"Y") * number(a,"Y")) - 2.3) < 0.01),"a circle inside keeps its distance");
        // The bar uses the time of every part.
        object chain = Notes(editor.Parse("1-B4-7[4:1]"))[0];
        object[] split = Notes(paths.GetMethod("GetSegments").Invoke(null,new object[] {Value(chain,"noteContent"),1.5,1.0,120f}));
        double first = arrows("1","-","","B4").Length + 1, second = arrows("B4","-","","7").Length + 1;
        Check(split.Length == 2 && Math.Abs((double)Value(split[0],"Duration") - first / (first + second)) < 1e-9 && Math.Abs((double)Value(split[1],"Time") + (double)Value(split[1],"Duration") - 2.5) < 1e-9,"the bar splits a touch slide chain by its arrows");
        // Arrows go together with their sensor, and all are gone at the end.
        List<int> steps = (List<int>)paths.GetMethod("Steps").Invoke(null,new[] {paths.GetMethod("Arrows").Invoke(null,new object[] {"1","-","","B5"})});
        Check(steps[0] == 0 && steps.SequenceEqual(steps.OrderBy(s => s)) && steps.Last() == steps.Count - 1 && steps.Distinct().Count() == 5,"arrows disappear one sensor at a time " + string.Join(" ",steps));
        // Slides after a * start on the same area.
        foreach (var sample in new[] { new { Text="B1b-5[4:1]*-4[4:1]",Second="B1-4[4:1]" }, new { Text="C1-5[4:1]*-B4[4:1]m",Second="C-B4[4:1]" }, new { Text="E3*-4[4:1]",Second="E3-4[4:1]" }, new { Text="1-5[4:1]*-4[4:1]",Second="1-4[4:1]" } })
        {
            object[] notes = Notes(editor.Parse(sample.Text));
            Check(notes.Length == 2 && (string)Value(notes[1],"noteContent") == sample.Second && (bool)Value(notes[1],"isSlideNoHead") && (char)Value(notes[1],"touchArea") == (char)Value(notes[0],"touchArea"),"the second slide keeps the start of " + sample.Text + ": " + Value(notes[1],"noteContent"));
        }
        // The start sounds like a touch, and the way like a slide.
        foreach (var sample in new[] { new { Text="B1-5[4:1]",Sounds="hasAnswer hasSlide hasTouch" }, new { Text="B1x-5[4:1]",Sounds="hasAnswer hasSlide hasTouch" }, new { Text="B1b-5[4:1]",Sounds="hasAnswer hasBreak hasJudgeBreak hasSlide" }, new { Text="B1!-5[4:1]",Sounds="hasSlide" }, new { Text="B1m-5[4:1]",Sounds="hasAnswer hasSlide" }, new { Text="1-B5[4:1]",Sounds="hasAnswer hasJudge hasSlide" } })
        {
            string sounds = string.Join(" ",Fields(editor.Sound(sample.Text)).SelectMany(s => s).Where(p => p.Key.StartsWith("has") && (bool)p.Value).Select(p => p.Key).Distinct().OrderBy(n => n));
            Check(sounds == sample.Sounds,"sounds of " + sample.Text + ": " + sounds);
        }
        CheckMirror(editor,paths);
    }

    // A mirrored or turned slide must take the mirrored or turned way.
    private static void CheckMirror(Editor editor, Type paths)
    {
        MethodInfo handle = editor.Assembly.GetType("MajdataEdit.Mirror",true).GetMethod("NoteMirrorHandle");
        Func<string,int,string> mirror = (text,type) => (string)handle.Invoke(null,new object[] {text,Enum.ToObject(handle.GetParameters()[1].ParameterType,type)});
        Func<string,double[][]> way = text => {
            object[] parts = Notes(paths.GetMethod("GetSegments").Invoke(null,new object[] {text,1.0,1.0,120f}));
            Check(parts.Length == 1,"a mirrored slide can be drawn " + text);
            Func<string,string> get = field => (string)Value(parts[0],field);
            return Notes(paths.GetMethod("Arrows").Invoke(null,new object[] {get("From"),get("Shape"),get("Via"),get("To")})).Select(a => new[] {(double)(float)Value(a,"X"),(double)(float)Value(a,"Y")}).ToArray();
        };
        Func<double[],int,double[]> move = (p,type) => {
            double c = Math.Cos(Math.PI / 4), s = type == 3 ? -c : c;
            return type == 0 ? new[] {-p[0],p[1]} : type == 1 ? new[] {p[0],-p[1]} : type == 2 ? new[] {-p[0],-p[1]} : new[] {p[0] * c - p[1] * s,p[0] * s + p[1] * c};
        };
        string[] places = "1 2 3 4 5 6 7 8 A1 A6 B2 B3 B7 D1 D2 D3 D4 D5 D6 D7 D8 E1 E3 E6 E7".Split(' ');
        foreach (string from in places)
            foreach (string to in places)
                foreach (string shape in new[] {"-","<",">","VB4"})
                    for (int type = 0; type < 5; type++)
                    {
                        string text = from + shape + to + "[4:1]";
                        if (Notes(paths.GetMethod("GetSegments").Invoke(null,new object[] {text,1.0,1.0,120f})).Length == 0) continue;
                        string turned = mirror(text,type);
                        double[][] before = way(text), after = way(turned);
                        Check(before.Length == after.Length && before.Zip(after,(p,q) => { double[] m = move(p,type); return Math.Abs(m[0] - q[0]) + Math.Abs(m[1] - q[1]); }).Max() < 0.001,"menu " + type + " turns " + text + " into " + turned);
                    }
        // Text around a slide, the slides after a *, and the middle.
        foreach (var sample in new[] { new { Text="(120){4}<HS*2>D3>5[4:1]*>7[4:1]/1,",Type=0,Result="(120){4}<HS*2>D7>4[4:1]*>2[4:1]/8," }, new { Text="2b>5[4:1]*<7[4:1],",Type=3,Result="3b<6[4:1]*>8[4:1]," }, new { Text="C1-5[4:1]/C2/1-C[4:1]/1-C1-3[4:1]",Type=3,Result="C1-6[4:1]/C2/2-C[4:1]/2-C1-4[4:1]" }, new { Text=">5[4:1]",Type=1,Result=">8[4:1]" }, new { Text="1h[4:1]/B3/D3f/12",Type=0,Result="8h[4:1]/B6/D7f/87" } })
            Check(mirror(sample.Text,sample.Type) == sample.Result,"menu " + sample.Type + " turns " + sample.Text + " into " + mirror(sample.Text,sample.Type));
    }

    // The bar skips what is out of sight and draws the wave in columns, without changing what can be seen.
    private static void CheckBar(Editor editor)
    {
        Assembly preview = AssemblyLoadContext.GetLoadContext(editor.Assembly).LoadFromAssemblyPath(Path.Combine(AppDirectory,"MajdataPreview.dll"));
        Type renderer = preview.GetType("MajdataPreviewBar",true);
        Func<string,double,double> away = (text,now) => {
            object timing = Activator.CreateInstance(editor.Timing,new object[] {1.0,0,0,text,120f,1f});
            return (double)renderer.GetMethod("AwayNotes").Invoke(null,new object[] {1.0,now,text,120f,timing});
        };
        // The text, and when its last visible part ends.
        var ends = new[] { new { Text="1",End=1.0 }, new { Text="1/2h[1:4]",End=9.0 }, new { Text="Ch[1:4]",End=9.0 }, new { Text="1-5[1:4]",End=9.5 }, new { Text="1-5[4:1]*-4[1:4]",End=9.5 }, new { Text="C1f",End=2.0 }, new { Text="Chf[1:4]",End=10.0 } };
        for (int again = 0; again < 2; again++)
            foreach (var note in ends)
            {
                Check(Math.Abs(away(note.Text,0.25) - 0.75) < 1e-9,"a coming note keeps its distance " + note.Text);
                Check(away(note.Text,note.End - 0.01) < 0.0101,"a note is near until its last part ends " + note.Text);
                Check(Math.Abs(away(note.Text,note.End + 10) - 9) < 1e-6,"a note is far after its last part " + note.Text + " " + away(note.Text,note.End + 10));
            }
        foreach (string endless in new[] {"1h[0:1]","1h[0:0]"}) Check(away(endless,500) == 0,"a hold without a length is always drawn " + endless);

        MethodInfo wave = renderer.GetMethod("DrawWave");
        Type graphics = wave.GetParameters()[0].ParameterType, pen = wave.GetParameters()[1].ParameterType, point = wave.GetParameters()[2].ParameterType.GetElementType();
        Type bitmap = graphics.Assembly.GetType("System.Drawing.Bitmap",true);
        Random random = new Random(3);
        // 20 points on a pixel is the normal zoom. With less than one, the line is wider than a pixel.
        foreach (int count in new[] {14000,900,300})
        {
            Array points = Array.CreateInstance(point,count);
            for (int i = 0; i < count; i++) points.SetValue(Activator.CreateInstance(point,new object[] {i * 720f / count,(float)(37 + 30 * Math.Sin(i * 15.0 / count) * (random.NextDouble() * 2 - 1))}),i);
            bool[][] pictures = new bool[2][];
            for (int k = 0; k < 2; k++)
            {
                object picture = Activator.CreateInstance(bitmap,new object[] {720,75}), draw = graphics.GetMethod("FromImage").Invoke(null,new[] {picture});
                object gray = Activator.CreateInstance(pen,new[] {renderer.GetMethod("WaveColor").Invoke(null,null),720f / count});
                if (k == 0) graphics.GetMethod("DrawLines",new[] {pen,point.MakeArrayType()}).Invoke(draw,new[] {gray,points});
                else wave.Invoke(null,new[] {draw,gray,points,picture});
                graphics.GetMethod("Flush",Type.EmptyTypes).Invoke(draw,null);
                pictures[k] = new bool[720 * 75];
                for (int i = 0; i < pictures[k].Length; i++)
                {
                    object color = bitmap.GetMethod("GetPixel").Invoke(picture,new object[] {i % 720,i / 720});
                    pictures[k][i] = (byte)color.GetType().GetProperty("A").GetValue(color) > 0;
                }
            }
            for (int x = 0; x < 719; x++)
            {
                int[] line = Enumerable.Range(0,75).Where(y => pictures[0][y * 720 + x]).ToArray(), filled = Enumerable.Range(0,75).Where(y => pictures[1][y * 720 + x]).ToArray();
                Check(filled.Length > 0 && filled.Length == filled.Last() - filled.First() + 1 && filled.Intersect(line).Any(),"the wave has no holes with " + count + " points at " + x);
            }
            // A peak between two pixels may be on the other one.
            int different = pictures[0].Where((drawn,i) => drawn != pictures[1][i]).Count(), all = pictures[0].Count(drawn => drawn);
            Check(different <= all / 10,"the wave looks the same with " + count + " points: " + different + " of " + all + " pixels differ");
        }
        wave.Invoke(null,new object[] {null,null,Array.CreateInstance(point,0),null});
    }

    // Rings and squares have the pixels that the original drawing gives them.
    private static void CheckMarks(Editor editor)
    {
        Type renderer = AssemblyLoadContext.GetLoadContext(editor.Assembly).LoadFromAssemblyPath(Path.Combine(AppDirectory,"MajdataPreview.dll")).GetType("MajdataPreviewBar",true);
        Type[] types = renderer.GetMethod("DrawTap").GetParameters().Select(p => p.ParameterType).ToArray();
        Type graphics = types[0], bitmap = graphics.Assembly.GetType("System.Drawing.Bitmap",true);
        object color = renderer.GetMethod("WaveColor").Invoke(null,null);
        color = color.GetType().GetMethod("FromArgb",new[] {typeof(int),typeof(int),typeof(int)}).Invoke(null,new object[] {255,182,193});
        Random random = new Random(5);
        int different = 0, all = 0;
        for (int i = 0; i < 4000; i++)
        {
            bool round = i % 2 == 0;
            int[][] pictures = new int[2][];
            object[] place = { null, Activator.CreateInstance(types[1],new[] {color,2f}), (float)(random.NextDouble() * 50 - 5), (i / 2 % 9) * 6.875f + 5.5f, 5f, 5f };
            for (int k = 0; k < 2; k++)
                using (IDisposable picture = (IDisposable)Activator.CreateInstance(bitmap,new object[] {40,75}))
                using (IDisposable draw = (IDisposable)graphics.GetMethod("FromImage").Invoke(null,new object[] {picture}))
                {
                    place[0] = draw;
                    if (k == 0) graphics.GetMethod(round ? "DrawEllipse" : "DrawRectangle",types.Skip(1).ToArray()).Invoke(draw,place.Skip(1).ToArray());
                    else renderer.GetMethod(round ? "DrawTap" : "DrawTouch").Invoke(null,place);
                    graphics.GetMethod("Flush",Type.EmptyTypes).Invoke(draw,null);
                    MethodInfo pixel = bitmap.GetMethod("GetPixel"), number = color.GetType().GetMethod("ToArgb");
                    int top = (int)(float)place[3] - 2, left = Math.Max(0,(int)Math.Floor((float)place[2]) - 2);
                    pictures[k] = Enumerable.Range(0,120).Select(n => left + n % 10 < 40 && top + n / 10 < 75 ? (int)number.Invoke(pixel.Invoke(picture,new object[] {left + n % 10,top + n / 10}),null) : 0).ToArray();
                }
            different += pictures[0].Where((drawn,n) => drawn != pictures[1][n]).Count();
            all += pictures[0].Count(drawn => drawn != 0);
            Check(pictures[0].Any(drawn => drawn != 0) == pictures[1].Any(drawn => drawn != 0),"a mark at " + place[2] + " is drawn on both");
        }
        Console.WriteLine("Marks: " + different + " of " + all + " pixels differ");
        Check(different < all / 100,"marks look the same: " + different + " of " + all + " pixels differ");
    }

    // An unchanged chart is not read again, and the time at the cursor stays the same.
    private static void CheckLastChart(Editor editor,Editor original)
    {
        string[] charts = {
            "(120){4}1,2/3,,4h[4:1],\n|| a comment, with (100){8}1,\n{8}5-1[4:1],,(200)6`7`8,\n<HS*2>C,\nB1,1,E", "|| first a comment\n(150){4}1,2,", "(120){4}1,(130),(", "", "no beat,,1,",
            "(170){16}" + string.Concat(Enumerable.Range(0,400).Select(i => i % 8 + 1 + (i % 7 == 0 ? "/C" : "") + (i % 16 == 15 ? ",\n" : ","))) + "E" };
        Random random = new Random(9);
        // Without a tempo, the next note is endlessly far away.
        JsonSerializerOptions endless = new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
        TextWriter output = Console.Out;
        Console.SetOut(TextWriter.Null);
        Func<Editor,string,long,double> read = (one,text,position) => (double)one.Process.GetMethod("Serialize").Invoke(null,new object[] {text,position});
        Func<Editor,string,object> list = (one,name) => one.Process.GetField(name).GetValue(null);
        foreach (float first in new[] {0f,1.5f})
            foreach (string chart in charts)
            {
                foreach (Editor one in new[] {editor,original}) { one.Process.GetField("first").SetValue(null,first); one.Process.GetField("other_commands").SetValue(null,""); }
                double start = read(editor,chart,0), expected = read(original,chart,0);
                bool fails = chart.EndsWith("(");
                Check(start.Equals(expected),"the time at the start of " + chart.Split('\n')[0]);
                object notes = list(editor,"notelist"), timings = list(editor,"timinglist");
                foreach (int position in Enumerable.Range(0,Math.Min(chart.Length + 3,120)).Concat(Enumerable.Range(0,300).Select(i => random.Next(chart.Length + 3))))
                    Check(read(editor,chart,position).Equals(read(original,chart,position)),"the time at " + position + " in " + chart.Split('\n')[0]);
                Check(fails || list(editor,"notelist") == notes && list(editor,"timinglist") == timings,"an unchanged chart is not read again");
                foreach (string name in new[] {"notelist","timinglist"})
                    Check(JsonSerializer.Serialize(Fields(list(editor,name),true),endless) == JsonSerializer.Serialize(Fields(list(original,name),true),endless),"the same " + name + " for " + chart.Split('\n')[0]);
            }
        string text = "(120){4}1,2,3,";
        read(editor,text,0);
        object before = list(editor,"notelist");
        editor.Process.GetField("first").SetValue(null,3f);
        Check(read(editor,text,0) == 3 && list(editor,"notelist") != before,"another start time reads the chart again");
        editor.Process.GetMethod("ClearData").Invoke(null,null);
        read(editor,text,0);
        Check(((ICollection)list(editor,"notelist")).Count == 3,"an emptied list reads the chart again");
        read(editor,text + "4,",0);
        Check(((ICollection)list(editor,"notelist")).Count == 4,"another text reads the chart again");
        Console.SetOut(output);
    }

    // Which mines the player sets off, and the impossible note check without mines.
    private static void CheckMines(Editor editor)
    {
        Assembly preview = AssemblyLoadContext.GetLoadContext(editor.Assembly).LoadFromAssemblyPath(Path.Combine(AppDirectory,"MajdataPreview.dll"));
        Type check = preview.GetType("MajdataMineCheck",true);
        object window = FormatterServices.GetUninitializedObject(editor.Window);
        Action<string> read = text => {
            editor.Process.GetField("other_commands").SetValue(null,"");
            editor.Process.GetMethod("Serialize").Invoke(null,new object[] {text,0L});
        };
        // Every group is a sixteenth of a second after the one before it.
        foreach (var sample in new[] {
            new { Chart="1m,", Hit="" }, new { Chart="1/1m,", Hit="1" }, new { Chart="1/2m,", Hit="" },
            // A tap or the end of a hold lets go early, the middle of a hold cannot.
            new { Chart="3,3m,", Hit="" }, new { Chart="{128}3,,3m,", Hit="3" }, new { Chart="2h[4:1],2m,", Hit="2" }, new { Chart="2h[4:1],,,,,,,,2m,", Hit="" }, new { Chart="2h[4:1],,,,,,,2m,", Hit="2" },
            new { Chart="6h[4:1]m,6,", Hit="6h[4:1]" }, new { Chart="Ch[4:1]m,B1,", Hit="" },
            // Slides: over a mine, past it, along a mine slide, across one, and the other way.
            new { Chart="1-5[4:1],,,,,,,,,,,,Cm,", Hit="C" }, new { Chart="1-5[4:1],,,,,,,,,,,,B2m,", Hit="" }, new { Chart="1-5[4:1],,,,,,Cm,", Hit="" }, new { Chart="1-5[4:1]/1-5[4:1]m,", Hit="1-5[4:1]" }, new { Chart="1-5[4:1]/3-7[4:1]m,", Hit="" }, new { Chart="5-1[4:1]/1-5[4:1]m,", Hit="" },
            new { Chart="1-5[4:1]/1w5[4:1]m,", Hit="" }, new { Chart="1w5[4:1]/1-5[4:1]m,", Hit="1-5[4:1]" }, new { Chart="B1-5[4:1],,,,,,,,,,Cm,", Hit="C" },
            // Mines never set off mines, and a mistake in a slide changes nothing.
            new { Chart="1m-5m[4:1]/3m-7m[4:1]/Cm,", Hit="" }, new { Chart="1-1[4:1],1m,", Hit="" } })
        {
            read("(120){32}" + sample.Chart + ",,,,");
            object plan = check.GetMethod("Plan").Invoke(null,new[] {window});
            string hit = string.Join(" ",Notes(Value(plan,"Mines")).Where(mine => (bool)mine.GetType().GetProperty("GoesOff").GetValue(mine)).Select(mine => (string)Value(mine,"Note")));
            Check(hit == sample.Hit,"mines the player touches in " + sample.Chart + ": " + hit);
        }
        // The list names the place in the text.
        string chart = "(120){4}2h[1:1],2m,\n|| 3,3m,\n{8}<HS*2>5/\n6,(130){8}6m/\n5m/7,3m,";
        read(chart);
        object[] rows = Notes(check.GetMethod("Rows").Invoke(null,new[] {chart,check.GetMethod("Plan").Invoke(null,new[] {window})}));
        Func<object,string> place = row => chart.Substring((int)Value(row,"Start"),(int)Value(row,"Length"));
        Check(rows.Length == 1 && place(rows[0]) == "2m" && (string)Value(rows[0],"Text") == "Line 1, 0:00.50: 2h[1:1] touches the mine 2","mine check lists " + string.Join(" | ",rows.Select(row => Value(row,"Text") + " at " + place(row))));
        chart = "(120){4},,\r\n|| 3,3m,\r\n{8}<HS*2>5h[1:1]/\r\n6h[1:1],(130){8}6m/\r\n5m/7,3m,".Replace("\r","");
        read(chart);
        rows = Notes(check.GetMethod("Rows").Invoke(null,new[] {chart,check.GetMethod("Plan").Invoke(null,new[] {window})}));
        Check(rows.Length == 2 && rows.All(row => place(row) == "6m/\n5m/7"),"a group over two lines is selected whole: " + string.Join(" | ",rows.Select(row => Value(row,"Text") + " at " + place(row))));

        Type muri = editor.Assembly.GetType("MajdataEdit.MuriCheck",true);
        Type json = muri.GetField("SLIDE_TIME").FieldType;
        object detector = FormatterServices.GetUninitializedObject(muri);
        muri.GetField("SLIDE_TIME").SetValue(detector,json.GetMethod("Parse",new[] {typeof(string)}).Invoke(null,new object[] {File.ReadAllText(Path.Combine(AppDirectory,"slide_time.json"))}));
        foreach (var sample in new[] {
            new { Chart="1/2/3,", Hands=1, Slides=0 }, new { Chart="1/2/3m,", Hands=0, Slides=0 }, new { Chart="1/2/3h[4:1]m,", Hands=0, Slides=0 }, new { Chart="1/2/B3m,", Hands=0, Slides=0 }, new { Chart="1/B3,", Hands=-1, Slides=-1 },
            new { Chart="1m-5[4:1]/2/3,", Hands=0, Slides=0 }, new { Chart="1-5[4:1]m/2/3,", Hands=1, Slides=0 }, new { Chart="1m-5m[4:1]/2/3,", Hands=0, Slides=0 }, new { Chart="1m-5[4:1]*-4[4:1]/2/3,", Hands=0, Slides=0 },
            new { Chart="1m-5[1:1],,,,,,,,,2,2/3,", Hands=1, Slides=0 }, new { Chart="1-5m[1:1],,,,,,,,,2,2/3,", Hands=0, Slides=0 },
            new { Chart="1-3[16:3],,,,,,,,,,,,,,3,", Hands=0, Slides=1 }, new { Chart="1-3[16:3],,,,,,,,,,,,,,3m,", Hands=0, Slides=0 }, new { Chart="1-3m[16:3],,,,,,,,,,,,,,3,", Hands=0, Slides=0 }, new { Chart="1-3[16:3],,,,,,,,,,,,,,3m-7[4:1],", Hands=0, Slides=0 } })
        {
            read("(120){32}" + sample.Chart + ",,,,");
            if (sample.Hands < 0) continue;
            int hands = (int)muri.GetMethod("multNoteDetect",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(detector,null), slides = (int)muri.GetMethod("slideDetect",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(detector,new object[] {0.15});
            Check(hands > 0 == sample.Hands > 0 && slides > 0 == sample.Slides > 0,"impossible notes in " + sample.Chart + ": " + hands + " " + slides);
        }
    }

    // The file must be the same as when every sample is added on its own, in the order of Majdata.
    private static void CheckExportSound(Editor editor)
    {
        Type export = AssemblyLoadContext.GetLoadContext(editor.Assembly).LoadFromAssemblyPath(Path.Combine(AppDirectory,"MajdataPreview.dll")).GetType("MajdataExportSound",true);
        string[] names = {"Answer","Judge","JudgeBreak","JudgeEX","Break","Hanabi","TouchHold","Track","Slide","Touch","AllPerfect","FullComboFanfare","Clock","BreakSlideStart","BreakSlide","JudgeBreakSlide"};
        float[] levels = {0.7f,0.6f,0.65f,0.4f,0.55f,0.3f,0.45f,0.2f,0.15f};
        int[] volumes = {1,2,7,3,7,4,4,-1,6,5,0,0,0,6,8,8};
        const int count = 20000;
        Random random = new Random(5);
        Func<int,short[]> noise = length => Enumerable.Range(0,length).Select(i => (short)random.Next(-32768,32768)).ToArray();
        short[] music = noise(count + 10), start = noise(300), lead = new short[500];
        Dictionary<string,short[]> tracks = names.Where(name => name != "Track").ToDictionary(name => name,name => new short[count]);
        foreach (short[] track in tracks.Values)
            foreach (int at in new[] {0,700,900,count - 50,count + 5})
            {
                short[] sound = noise(400), before = (short[])track.Clone();
                export.GetMethod("Place").Invoke(null,new object[] {track,at,sound});
                Check(Enumerable.Range(0,count).All(i => track[i] == (i >= at && i < at + 400 ? sound[i - at] : before[i])),"a hit sound is placed at " + at);
            }
        string folder = Path.Combine(Path.GetTempPath(),"maidit-k","export-sound");
        Directory.CreateDirectory(folder);
        export.GetMethod("Write").Invoke(null,new object[] {new byte[] {1,2,3},lead,start,music,(long)count,tracks,levels[0],levels[1],levels[2],levels[3],levels[4],levels[5],levels[6],levels[7],levels[8],folder});
        byte[] written = File.ReadAllBytes(Path.Combine(folder,"out.wav"));
        Check(written.Length == 3 + 1000 + count * 2 && written.Take(3).SequenceEqual(new byte[] {1,2,3}),"the exported sound has its header and length");
        for (int i = 0; i < 500; i++) Check(BitConverter.ToInt16(written,3 + i * 2) == (i < 300 ? start[i] : 0),"the start sound is in the lead at " + i);
        for (int i = 0; i < count; i++)
        {
            float sum = music[i] * levels[0];
            foreach (string name in tracks.Keys) sum += tracks[name][i] * levels[volumes[Array.IndexOf(names,name)]] * (name == "Break" ? 0.75f : 1);
            Check(BitConverter.ToInt16(written,1003 + i * 2) == (short)Math.Clamp((int)sum,-32768,32767),"the sounds are mixed at " + i);
        }
        Directory.Delete(folder,true);
    }

    // One note group every second from second 2.
    private static void WriteChart(Editor editor, string folder, string[] groups, double[] times = null)
    {
        Directory.CreateDirectory(folder);
        object[] timings = groups.Select((text,i) => {
            double at = times == null ? 2.0 + i : times[i];
            object timing = Activator.CreateInstance(editor.Timing,new object[] {at,0,i,text,120f,1f});
            return (object)new {time=at,currentBpm=120f,HSpeed=1f,rawTextPositionY=i,noteList=Fields(editor.Timing.GetMethod("getNotes").Invoke(timing,null))};
        }).ToArray();
        File.WriteAllText(Path.Combine(folder,"chart.json"),JsonSerializer.Serialize(new {title="Touch slides",artist="Test",designer="Test",difficulty="MASTER",level="1",diffNum=4,timingList=timings}));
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
            Check(!(bool)Value(notes[0],"isBreak"),"a mine is no break " + sample.Text);
            Check(!((string)Value(notes[0],"noteContent")).Contains('m'),"clean slide parser content " + sample.Text);
            string json = JsonSerializer.Serialize(Fields(notes));
            Check(json.Contains("\"isMine\":"),"mine survives JSON " + sample.Text);
            patched.Sound(sample.Text);
            Checks++;
        }
        // The head and the path are separate: b has no effect only on the part that is a mine.
        object mineHeadOnly = Notes(patched.Parse("1bm-5[4:1]b"))[0], minePathOnly = Notes(patched.Parse("1b-5[4:1]bm"))[0];
        Check(!(bool)Value(mineHeadOnly,"isBreak") && (bool)Value(mineHeadOnly,"isSlideBreak"),"a break path stays a break after a mine head");
        Check((bool)Value(minePathOnly,"isBreak") && !(bool)Value(minePathOnly,"isSlideBreak"),"a break head stays a break before a mine path");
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
        CheckTouchSlides(patched);
        CheckBar(patched);
        CheckMarks(patched);
        CheckLastChart(patched,original);
        CheckMines(patched);
        CheckExportSound(patched);
        Console.WriteLine("PASS: " + Checks + " editor checks (ordinary regression, mine parsing, JSON, sound, gray waveform, chain segment timing).");
        if (args.Length > 2)
        {
            var timings = new List<object>();
            WriteChart(patched,Path.Combine(Path.GetDirectoryName(args[2]),"touchslides"),new[] {"B1-5[4:1]","1-B5[4:1]","B7b-4[4:1]b","B1m-5m[4:1]","B1-5[4:1]*-4[4:1]/B5","B1-5[4:1]/1-4[4:1]","1-B4-7[4:1]","E3>E1[4:1]","1VB73[4:1]","C-A3[4:1]/D1vD4[4:1]","B1-5p2[4:1]","B1!-5[4:1]","1/5/B1-5[4:1]","1/B1x-5[4:1]","B3^B8[4:1]/B3","B1b/1","Chb[4:1]","E2b/E4b/A1hb[4:1]","B1bm-5[4:1]bm","1m/3bm/B5m/E3bm","Ch[4:1]m/A5h[4:1]bm","1w5[4:1]m/3w7[4:1]bm","1h[4:1]m/5h[4:1]bm"});
            // Every slide shape from button 1 and from button 6, two at a time.
            Func<int,int,int> button = (from,steps) => (from + steps - 1) % 8 + 1;
            Func<int,IEnumerable<string>> shapes = from => new[] { new { Shape="-",Steps="23456" }, new { Shape="<",Steps="01234567" }, new { Shape=">",Steps="01234567" }, new { Shape="^",Steps="123567" }, new { Shape="v",Steps="123567" }, new { Shape="p",Steps="01234567" }, new { Shape="q",Steps="01234567" }, new { Shape="pp",Steps="01234567" }, new { Shape="qq",Steps="01234567" }, new { Shape="s",Steps="4" }, new { Shape="z",Steps="4" }, new { Shape="w",Steps="4" }, new { Shape="V" + button(from,2),Steps="4567" }, new { Shape="V" + button(from,6),Steps="1234" } }.SelectMany(shape => shape.Steps.Select(steps => from + shape.Shape + button(from,steps - '0') + "[4:1]"));
            WriteChart(patched,Path.Combine(Path.GetDirectoryName(args[2]),"sensors"),shapes(1).Zip(shapes(6),(one,six) => one + "/" + six).ToArray());
            WriteChart(patched,Path.Combine(Path.GetDirectoryName(args[2]),"presses"),new[] {"1","2h[4:1]","B3","Ch[4:1]","1m","1h[4:1]m","B1m","Ch[4:1]m","1m-5[4:1]m","E2/D3","1-5[4:1]m","1m-5[4:1]"});
            // Alone, two at once, two that overlap by 0.3 and by a few milliseconds, holds, areas at the edge, and mines. The slide sets off the last one.
            WriteChart(patched,Path.Combine(Path.GetDirectoryName(args[2]),"fireworks"),new[] {"Cf","B1f/B5f","B2f","B6f","Chf[4:1]","A3f","D7f","Cmf","E3f","E7f","Cbf","1-5[4:1]","Cmf","E8f/A8/A7/E1/E7","E8","A7f","E7f","Chf[4:1]","E3f"},
                new[] {2,4,6,6.6,9,12,14,16,18,18.89,20,22,22.77,25,25.6,27,27.04,29,29.5});
            // Long notes that run for more than 5 seconds, and a mine that a slide sets off among the notes before them.
            WriteChart(patched,Path.Combine(Path.GetDirectoryName(args[2]),"long"),new[] {"1","1-5[4:1]","Cm","2h[1:8]/Ch[1:8]","3-7[1:8]/8w4[1:9]","4/B3","6bh[1:7]","5/E5f","1"},
                new[] {1,1.5,2.25,2.3,2.5,4,5,12.2,16});
            // The player sets off the mines at 3.5, 6.77, 9 and 13. The wifi and the chain at the end are avoided.
            WriteChart(patched,Path.Combine(Path.GetDirectoryName(args[2]),"mines"),new[] {"1m","2h[2:1]","2m","3","3m","1-5[4:1]","Cm","4m/B7m","6h[2:1]m","6","1-5[4:1]m","2-6[4:1]/2-6[4:1]m","Ch[4:1]m","7bm","8b","1m-5m[4:1]","3mw7[4:1]m","5/1m-3-5[2:1]m"},
                new[] {2,3,3.5,5,5.08,6,6.77,8,9,9.5,11,13,15,16,17,18,19,20});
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
