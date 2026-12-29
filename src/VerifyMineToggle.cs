// SPDX-License-Identifier: GPL-3.0-or-later
// Checks the "make mine" shortcut and the editor texts against the real editor.
// Usage: dotnet VerifyMineToggle.dll app-folder [folder with charts]
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using System.Threading;

internal static class VerifyMineToggle
{
    private static string AppDirectory;
    private static Assembly Preview;
    private static Type Process;
    private static MethodInfo ToggleText, ToggleSelection;
    private static int Checks;

    private static object Value(object target,string field) { return target.GetType().GetField(field).GetValue(target); }
    private static void Check(bool condition,string description)
    {
        Checks++;
        if (!condition) throw new Exception("FAIL: " + description);
    }

    private static string Toggle(string text) { return (string)ToggleText.Invoke(null,new object[] {text}); }
    private static string ToggleIn(string chart,int start,int length)
    {
        return chart.Substring(0,start) + (string)ToggleSelection.Invoke(null,new object[] {chart,start,length}) + chart.Substring(start + length);
    }

    private sealed class Parsed
    {
        public string Fields;
        public bool Head, Path, NeedsHead, IsSlide;
        public bool IsMine { get { return (Head || !NeedsHead) && (Path || !IsSlide); } }
    }

    // Every note of the chart as the editor reads it, or null when it cannot read the chart.
    private static List<Parsed> Parse(string chart)
    {
        Process.GetField("notelist").SetValue(null,null);
        Process.GetField("first").SetValue(null,0f);
        // The parser prints every ` group.
        TextWriter output = Console.Out;
        Console.SetOut(TextWriter.Null);
        try { Process.GetMethod("Serialize").Invoke(null,new object[] {chart,0L}); }
        finally { Console.SetOut(output); }
        IEnumerable timings = (IEnumerable)Process.GetField("notelist").GetValue(null);
        if (timings == null) return null;
        List<Parsed> result = new List<Parsed>();
        foreach (object timing in timings)
            foreach (object note in (IEnumerable)timing.GetType().GetMethod("getNotes").Invoke(timing,null))
            {
                bool slide = Value(note,"noteType").ToString() == "Slide";
                Check(!((bool)Value(note,"isMine") && (bool)Value(note,"isBreak") || (bool)Value(note,"isSlideMine") && (bool)Value(note,"isSlideBreak")),"a mine is no break");
                result.Add(new Parsed {
                    Fields = Value(timing,"time") + "|" + Value(timing,"rawTextPositionY") + "|" + Value(timing,"currentBpm") + "|" + Value(timing,"HSpeed") + "|" + string.Join("|",note.GetType().GetFields()
                        .Where(f => !new[] {"isMine","isSlideMine","isBreak","isSlideBreak"}.Contains(f.Name)).Select(f => f.Name + "=" + f.GetValue(note))),
                    Head = (bool)Value(note,"isMine"), Path = (bool)Value(note,"isSlideMine"), IsSlide = slide,
                    NeedsHead = !slide || !(bool)Value(note,"isSlideNoHead") });
            }
        return result;
    }

    private static bool SameFields(List<Parsed> a,List<Parsed> b)
    {
        return a != null && b != null && a.Select(n => n.Fields).SequenceEqual(b.Select(n => n.Fields));
    }

    private static string WithoutMines(string chart)
    {
        // Only notes have an m in the test charts.
        return chart.Replace("m","");
    }

    private static string Split(string text) { return Regex.Replace(text,@"(?<=^|[,`}\s])([1-8])([1-8])(?=[,`]|$)","$1/$2"); }

    private static void CheckAll(string text,int count)
    {
        string mines = Toggle(text), chart = "(120){4}" + text + ",", description = text + " -> " + mines;
        List<Parsed> before = Parse(chart), after = Parse("(120){4}" + mines + ",");
        Check(before != null && before.Count == count,"the editor reads " + count + " notes in " + text);
        Check(SameFields(before,after),"nothing but the mine flags changes " + description);
        Check(after.All(n => n.IsMine),"every note becomes a mine " + description);
        Check(!before.Any(n => n.Head || n.Path) && Toggle(mines) == Split(text),"the second use restores the text " + description);
        Check(WithoutMines(mines) == Split(text),"only m is added " + description);
        Check(ToggleIn(chart,8,text.Length) == "(120){4}" + mines + ",","the selection in a chart gives the same text " + description);
    }

    private static void CheckNotes()
    {
        string[,] examples = {
            {"1","1m"},{"1b","1bm"},{"1x","1xm"},{"1$","1$m"},{"1$$","1$$m"},{"1bx$","1bx$m"},{"1f","1fm"},
            {"1h","1hm"},{"1h[4:1]","1hm[4:1]"},{"1hb[4:1]","1hbm[4:1]"},{"1h[4:1]b","1hm[4:1]b"},{"1h[#1.5]","1hm[#1.5]"},
            {"A1","A1m"},{"B2f","B2fm"},{"C","Cm"},{"C1","C1m"},{"Ch[4:1]","Chm[4:1]"},{"E3hf[4:1]","E3hfm[4:1]"},
            {"1-5[4:1]","1m-5m[4:1]"},{"1b-5[4:1]","1bm-5m[4:1]"},{"B1-5[4:1]","B1m-5m[4:1]"},{"1-B5[4:1]","1m-B5m[4:1]"},{"C-B5[4:1]*vC[4:1]","Cm-B5m[4:1]*vCm[4:1]"},{"1VB73-C[4:1]","1mVB73-Cm[4:1]"},{"B1m-5m[4:1]","B1-5[4:1]"},{"1-5b[4:1]","1m-5bm[4:1]"},{"1-5[4:1]b","1m-5m[4:1]b"},{"1x-5[4:1]","1xm-5m[4:1]"},
            {"1w5[4:1]","1mw5m[4:1]"},{"1V35[4:1]","1mV35m[4:1]"},{"1pp5[4:1]","1mpp5m[4:1]"},{"1qq5[4:1]","1mqq5m[4:1]"},{"1>5[4:1]","1m>5m[4:1]"},
            {"1-3-5[4:1]","1m-3-5m[4:1]"},{"1-3[4:1]-5[4:1]","1m-3[4:1]-5m[4:1]"},
            {"1-5[4:1]*-4[4:1]","1m-5m[4:1]*-4m[4:1]"},{"1-5[4:1]*-4[4:1]*V35[4:1]","1m-5m[4:1]*-4m[4:1]*V35m[4:1]"},
            {"1?-5[4:1]","1?-5m[4:1]"},{"1!-5[4:1]","1!-5m[4:1]"},{"12","1m/2m"},{"1/2","1m/2m"},{"1`2","1m`2m"},{"12`34","1m/2m`3m/4m"},
            // Marks that are already there stay, wherever they are.
            {"1m/5","1m/5m"},{"1m-5[4:1]","1m-5m[4:1]"},{"1-5[4:1]m","1m-5[4:1]m"},{"m1/2","m1/2m"},{"1mh[4:1]/2","1mh[4:1]/2m"},{"12,3m","1m/2m,3m"},
            {"1m","1"},{"1mb","1b"},{"1h[4:1]m","1h[4:1]"},{"Cm","C"},{"1m-5[4:1]m","1-5[4:1]"},{"1m-3m[4:1]-5m[4:1]","1-3[4:1]-5[4:1]"},{"1m-5m[4:1]*-4[4:1]m","1-5[4:1]*-4[4:1]"},{"1?-5m[4:1]","1?-5[4:1]"},{"1m?-5m[4:1]","1?-5[4:1]"},
            {"(120){8}<HS*1.5>1,2,||12, 1-5[4:1]\n3","(120){8}<HS*1.5>1m,2m,||12, 1-5[4:1]\n3m"},
            {"1, 1 - 5 [4:1] ,\r\n{16}3 4,\r\nE","1m, 1m - 5m [4:1] ,\r\n{16}3m/ 4m,\r\nE"},
            {"1||a\n-5[4:1],","1m||a\n-5m[4:1],"},{"1{8}2,","1{8}2m,"} };
        for (int i = 0; i < examples.GetLength(0); i++)
            Check(Toggle(examples[i,0]) == examples[i,1],"example " + examples[i,0] + " -> " + examples[i,1] + ", got " + Toggle(examples[i,0]));
        foreach (string same in new[] {"","E",",,,","(120){4},","{16}","<HS*2>","|| 1,2","abc","9","0","19","1-5","1-[4:1]","1-9[4:1]","-5[4:1]","5[4:1]","1h[4]","1h[4:1","1hb","Ch","A9","F1","1-5[#1.5]","4:1]","12/","m1","123","1a","1-5[4:1]junk","{8"})
            Check(Toggle(same) == same,"text without a complete note stays " + same + ", got " + Toggle(same));
        // The parts of the selected text that the chart around it gives another meaning.
        foreach (string chart in new[] {"(120){16}12,1-5[16:57],1h[12:34]||12,3\n,4,","(120){8}12,<HS*2>1-3-5[4:1]*-4[8:1],E"})
            for (int start = 0; start <= chart.Length; start++)
                for (int length = 0; start + length <= chart.Length; length++) CheckSelection(chart,Parse(chart),start,length,true);

        string[] tapMarks = {"","b","x","$","$$","f","bx","xb","b$","x$$","bxf"};
        string[] lengths = {"[4:1]","[8:3]","[120#4:1]","[120#1.25]","[0.5##1.25]"};
        List<string> notes = new List<string>();
        foreach (string mark in tapMarks)
            foreach (string button in new[] {"1","8"}) notes.Add(button + mark);
        foreach (string mark in new[] {"","f","b","x","bxf"})
            foreach (string area in new[] {"A1","B8","C","C1","C2","D4","E5"})
            {
                notes.Add(area + mark);
                foreach (string length in lengths.Append("[#1.5]"))
                    notes.AddRange(new[] {area + "h" + mark + length,area + mark + "h" + length,area + "h" + length + mark});
            }
        foreach (string mark in new[] {"","b","x","bx","f"})
        {
            notes.Add("3" + mark + "h");
            foreach (string length in lengths.Append("[#1.5]"))
                notes.AddRange(new[] {"3h" + mark + length,"3" + mark + "h" + length,"3h" + length + mark});
        }
        string[] shapes = {"-","^","v","<",">","p","q","pp","qq","s","z","w","V3"};
        List<string> slides = new List<string>();
        foreach (string shape in shapes)
            foreach (string length in lengths)
                foreach (string head in new[] {"","b","x","$","$$","bx","?","!","b?","!x"})
                    foreach (string path in new[] {"5" + length,"5b" + length,"5" + length + "b","5-7" + length,"5-7b" + length,"5" + length + "-7" + length,"5" + length + "V31b" + length})
                        slides.Add("1" + head + shape + path);
        foreach (string start in new[] {"B1","C","C2","D4","1"})
            foreach (string shape in new[] {"-","v","V3","VB3","<"})
                foreach (string end in new[] {"B5","E8","C","5"})
                    foreach (string head in new[] {"","b","x","!"})
                        foreach (string length in lengths) slides.Add(start + head + shape + end + length);
        foreach (string note in notes.Concat(slides)) CheckAll(note,1);
        foreach (string shape in shapes)
            foreach (string other in shapes)
            {
                CheckAll("1" + shape + "5[4:1]*" + other + "4[8:3]",2);
                CheckAll("1bx" + shape + "5b[4:1]*" + other + "4-6[8:3]b*" + shape + "7[4:1]",3);
            }
        for (int a = 1; a <= 8; a++)
            for (int b = 1; b <= 8; b++) CheckAll("" + a + b,2);

        // Random beats with every separator, spaces, comments and settings between them.
        Random random = new Random(1);
        string[] all = notes.Concat(slides).ToArray();
        for (int i = 0; i < 3000; i++)
        {
            string text = "";
            int count = 0;
            for (int beat = random.Next(1,6); beat > 0; beat--)
            {
                if (random.Next(5) == 0) text += new[] {"{8}","(150)","<HS*1.5>","{16}\n","|| 1-5[4:1], 23.\n"," ","\r\n"}[random.Next(7)];
                int group = random.Next(4);
                for (int n = 0; n < group; n++,count++) text += (n == 0 ? "" : random.Next(6) == 0 ? "`" : "/") + all[random.Next(all.Length)];
                if (beat > 1) text += ",";
            }
            CheckAll(text,count);
            // Marks at random places: every note still ends up as a mine, then as a normal note.
            string mixed = Regex.Replace(text.Contains("||") ? "1,2" : text,@"(?<=[1-8C\]bx$h])(?=[-^v<>Vpqszw/,\[]|$)(?<!HS.*)",m => random.Next(3) == 0 ? "m" : "");
            List<Parsed> before = Parse("(120){4}" + mixed + ",");
            string mines = Toggle(mixed);
            if (before.All(n => n.IsMine)) mines = Toggle(mines);
            Check(SameFields(before,Parse("(120){4}" + mines + ",")) && Parse("(120){4}" + mines + ",").All(n => n.IsMine),"partly marked notes become mines " + mixed + " -> " + mines);
            List<Parsed> plain = Parse("(120){4}" + Toggle(mines) + ",");
            Check(SameFields(before,plain) && !plain.Any(n => n.Head || n.Path),"marked notes become normal " + mixed);
        }
        // Broken notes: one character is lost, doubled or swapped.
        for (int i = 0; i < 20000; i++)
        {
            string note = all[random.Next(all.Length)];
            int at = random.Next(note.Length);
            note = note.Substring(0,at) + new[] {"",note.Substring(at,1) + note[at],"" + "19bxh[]:#-V?A.zE"[random.Next(16)]}[random.Next(3)] + note.Substring(at + 1);
            string toggled = Toggle(note);
            List<Parsed> before = Parse("(120){4}" + note + ","), after = Parse("(120){4}" + toggled + ",");
            Check(SameFields(before,after) && (before.Count > 0 || toggled == note),"a broken note is not changed " + note + " -> " + toggled);
        }
    }

    // Any selection: the chart keeps its notes, and only notes inside the selection change.
    private static void CheckSelection(string chart,List<Parsed> before,int start,int length,bool noMines)
    {
        string toggled = ToggleIn(chart,start,length), description = "selection " + start + "+" + length + " \"" + chart.Substring(start,Math.Min(length,60)) + "\"";
        if (toggled == chart) { Checks++; return; }
        List<Parsed> after = Parse(toggled);
        Check(SameFields(before,after),"the chart keeps its notes, " + description);
        // Notes come in text order, so the notes before and after the selection are counted from the ends.
        string beats = Regex.Replace(chart,@"\|\|[^\n]*",m => new string(' ',m.Length));
        int first = start == 0 ? 0 : beats.LastIndexOf(',',start - 1) + 1, end = beats.IndexOf(',',Math.Max(0,start + length - 1));
        int lead = Parse(chart.Substring(0,first)).Count;
        int tail = end < 0 ? 0 : before.Count - Parse(chart.Substring(0,end + 1)).Count;
        for (int i = 0; i < before.Count; i++)
            if (i < lead || i >= before.Count - tail) Check(before[i].Head == after[i].Head && before[i].Path == after[i].Path,"notes outside stay, " + description);
        if (!noMines) return;
        int grown = toggled.Length - chart.Length;
        string back = ToggleIn(toggled,start,length + grown);
        Check(Split(chart) == Split(back),"round trip, " + description);
    }

    private static void CheckCharts(string folder)
    {
        Random random = new Random(2);
        foreach (string file in Directory.GetFiles(folder,"maidata.txt",SearchOption.AllDirectories))
        {
            string chart = Regex.Match(File.ReadAllText(file).Replace("\r",""),@"&inote_\d=([^&]*)").Groups[1].Value;
            string name = Path.GetFileName(Path.GetDirectoryName(file));
            List<Parsed> before = Parse(chart);
            Check(before != null && before.Count > 100,"the editor reads " + name);
            string mines = before.All(n => n.IsMine) ? chart : Toggle(chart), normal = Toggle(mines);
            Check(SameFields(before,Parse(mines)),"all mines keeps the notes of " + name);
            foreach (Parsed note in Parse(mines)) Check(note.IsMine,"every note becomes a mine in " + name + ": " + note.Fields);
            Check(normal == Split(WithoutMines(chart)),"removing the mines gives the chart without m, " + name);
            Check(SameFields(before,Parse(normal)) && !Parse(normal).Any(n => n.Head || n.Path),"normal notes again in " + name);
            string plain = WithoutMines(chart);
            List<Parsed> normalNotes = Parse(plain);
            for (int i = 0; i < 150; i++)
            {
                int start = random.Next(chart.Length), length = random.Next(Math.Min(chart.Length - start,random.Next(3) == 0 ? 2000 : 40) + 1);
                CheckSelection(chart,before,start,length,false);
                if (start + length <= plain.Length) CheckSelection(plain,normalNotes,start,length,true);
            }
            Console.WriteLine(name + ": " + before.Count + " notes");
        }
    }

    private static void CheckTexts()
    {
        Type texts = Preview.GetType("MajdataText",true);
        FieldInfo language = texts.GetField("Language");
        MethodInfo get = texts.GetMethod("Get"), translate = texts.GetMethod("Translate");
        IDictionary table = (IDictionary)texts.GetField("Texts",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        Func<string,string> places = text => string.Join(",",Regex.Matches(text,@"\{\d+\}").Select(m => m.Value).OrderBy(v => v));
        foreach (string key in table.Keys)
        {
            string[] values = (string[])table[key];
            Check(values.Length == 3 && values.All(v => !string.IsNullOrWhiteSpace(v)),"three languages for " + key);
            Check(values.All(v => places(v) == places(values[0]) && v.EndsWith("\n") == values[0].EndsWith("\n")),"same format in every language for " + key);
            Check(values[1].All(c => c < 128),"English text in English for " + key);
            string[] names = {"zh-CN","en-US","ja"};
            for (int i = 0; i < 3; i++)
            {
                language.SetValue(null,names[i]);
                Check((string)get.Invoke(null,new object[] {key}) == values[i],names[i] + " gives its own text for " + key);
            }
        }
        // The real sound window: every Chinese tooltip in it must be known.
        Assembly editor = Process.Assembly;
        dynamic application = Activator.CreateInstance(Type.GetType("System.Windows.Application, PresentationFramework",true));
        MethodInfo children = Type.GetType("System.Windows.LogicalTreeHelper, PresentationFramework",true).GetMethods().First(m => m.Name == "GetChildren" && m.GetParameters()[0].ParameterType.Name == "DependencyObject");
        Type visual = Type.GetType("System.Windows.DependencyObject, WindowsBase",true);
        Func<object,IEnumerable<string>> shown = null;
        shown = element => new[] {"ToolTip","Content"}.Select(p => element.GetType().GetProperty(p)).Where(p => p != null).Select(p => p.GetValue(element) as string).Where(t => t != null)
            .Concat(((IEnumerable)children.Invoke(null,new[] {element})).Cast<object>().Where(visual.IsInstanceOfType).SelectMany(shown));
        Func<string,bool> chinese = text => Regex.IsMatch(text,"[\u4e00-\u9fff]");
        foreach (string name in new[] {"en-US","ja","zh-CN"})
        {
            object window = Activator.CreateInstance(editor.GetType("MajdataEdit.SoundSetting",true));
            string[] before = shown(window).ToArray();
            Check(before.Count(chinese) == 9,"the sound window has 9 Chinese tooltips");
            language.SetValue(null,name);
            translate.Invoke(null,new[] {window});
            string[] after = shown(window).ToArray();
            for (int i = 0; i < before.Length; i++)
                Check(name != "zh-CN" && chinese(before[i]) ? after[i] != before[i] && (name == "ja" || !chinese(after[i])) : after[i] == before[i],name + " tooltip " + before[i] + " -> " + after[i]);
        }
        language.SetValue(null,"en-US");
        Check((string)texts.GetMethod("CursorLine").Invoke(null,new object[] {"12"}) == "Line 12","cursor line label");
    }

    [STAThread]
    private static int Main(string[] args)
    {
        AppDirectory = Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving += (context,name) => {
            string file = Path.Combine(AppDirectory,name.Name + ".dll");
            return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        };
        Process = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(AppDirectory,"MajdataEdit.dll")).GetType("MajdataEdit.SimaiProcess",true);
        Preview = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(AppDirectory,"MajdataPreview.dll"));
        Type toggle = Preview.GetType("MajdataMineToggle",true);
        ToggleText = toggle.GetMethod("Toggle",new[] {typeof(string)});
        ToggleSelection = toggle.GetMethod("Toggle",new[] {typeof(string),typeof(int),typeof(int)});
        try
        {
            CheckNotes();
            if (args.Length > 1) CheckCharts(args[1]);
            CheckTexts();
        }
        catch (Exception e)
        {
            Console.WriteLine(e is TargetInvocationException ? e.ToString() : e.Message + "\n" + e.StackTrace);
            return 1;
        }
        Console.WriteLine("PASS: " + Checks + " mine shortcut and text checks.");
        return 0;
    }
}
