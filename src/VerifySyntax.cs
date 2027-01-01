// SPDX-License-Identifier: GPL-3.0-or-later
// Usage: VerifySyntax.dll app-folder [chart-folder]. Checks the syntax rules against the app's own parser.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.Serialization;
using System.Text;

internal static class VerifySyntax
{
    private static int Checks;
    private static MethodInfo Serialize, GetNotes, DetectShape, GetSegments;
    private static FieldInfo NoteList;
    private static object Loader;
    private static HashSet<string> Prefabs;

    private static void Check(bool condition, string description)
    {
        Checks++;
        if (!condition) throw new Exception("FAIL: " + description);
    }

    private static object Value(object target, string field) { return target.GetType().GetField(field).GetValue(target); }

    private static Assembly Load(string path)
    {
        AssemblyLoadContext context = new AssemblyLoadContext(path, false);
        context.Resolving += (sender, name) => {
            string file = Path.Combine(Path.GetDirectoryName(path), name.Name + ".dll");
            return File.Exists(file) ? sender.LoadFromAssemblyPath(file) : null;
        };
        return context.LoadFromAssemblyPath(path);
    }

    private static void LoadApp(string directory)
    {
        Assembly editor = Load(Path.Combine(directory, "MajdataEdit.dll"));
        Type process = editor.GetType("MajdataEdit.SimaiProcess", true);
        process.GetField("first").SetValue(null, 0f);
        Serialize = process.GetMethod("Serialize");
        NoteList = process.GetField("notelist");
        GetNotes = editor.GetType("MajdataEdit.SimaiTimingPoint", true).GetMethod("getNotes");
        Type viewer = Load(Path.Combine(directory, "MajdataView_Data", "Managed", "Assembly-CSharp.dll")).GetType("JsonDataLoader", true);
        Loader = FormatterServices.GetUninitializedObject(viewer);
        GetSegments = Load(Path.Combine(directory, "MajdataView_Data", "Managed", "MajdataMineRuntime.dll")).GetType("MajdataSlidePath", true).GetMethod("GetSegments");
        DetectShape = viewer.GetMethod("detectShapeFromText", BindingFlags.Instance | BindingFlags.NonPublic);
        Prefabs = new HashSet<string>(((IDictionary)viewer.GetField("SLIDE_PREFAB_MAP", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).Keys.Cast<string>());
    }

    // The steps of the viewer's InstantiateStarGroup up to the prefabs, with its own shape test. Throws where it throws.
    private static void ViewSlide(string content)
    {
        if (content.IndexOfAny("ABCDE".ToCharArray()) >= 0)
        {
            if (((IList)GetSegments.Invoke(null, new object[] { content, 1.0, 1.0, 120f })).Count == 0) throw new Exception("touch slide");
            return;
        }
        int position = content[0] - '0', at = 1, timed = 0, shapes = 0;
        while (at < content.Length)
        {
            if (char.IsNumber(content[at])) throw new Exception("number");
            string part = position.ToString() + content[at++];
            if (part[part.Length - 1] == 'V') part += content[at++];
            else if (content[at] == part[part.Length - 1]) part += content[at++];
            position = content[at] - '0';
            part += content[at++];
            if (content[at] == '[')
            {
                timed = timed == 0 ? 2 : timed == 1 ? 3 : timed == 3 ? throw new Exception("chain") : timed;
                while (content[at] != ']') part += content[at++];
                part += content[at++];
            }
            else timed = timed == 0 ? 1 : timed == 1 ? 1 : throw new Exception("chain");
            string shape = (string)DetectShape.Invoke(Loader, new object[] { part });
            if (!Prefabs.Contains(shape.TrimStart('-'))) throw new Exception("shape");
            if (content.Contains('w') && (part[1] != 'w' || part[2] == 'w')) throw new Exception("wifi");
            shapes++;
        }
        if (timed < 2 || shapes == 0) throw new Exception("no duration");
    }

    // The number of notes the app plays, or -1 if any written note is lost or cannot be drawn.
    private static int Play(string chart)
    {
        // Serialize only replaces the list when it reads the whole chart.
        object before = Activator.CreateInstance(NoteList.FieldType);
        NoteList.SetValue(null, before);
        TextWriter console = Console.Out;
        // It prints every ` group and every exception.
        Console.SetOut(TextWriter.Null);
        Serialize.Invoke(null, new object[] { chart, 0L });
        Console.SetOut(console);
        IList timings = (IList)NoteList.GetValue(null);
        if (timings == before) return -1;
        int count = 0;
        foreach (object timing in timings)
        {
            object[] notes = ((IEnumerable)GetNotes.Invoke(timing, null)).Cast<object>().ToArray();
            string content = (string)Value(timing, "notesContent");
            if (notes.Length == 0 && content != "" && content.Trim() != "E") return -1;
            foreach (object note in notes)
            {
                int button = (int)Value(note, "startPosition");
                if (button < 1 || button > 8 || !double.IsFinite((double)Value(note, "holdTime")) || !double.IsFinite((double)Value(note, "slideTime"))) return -1;
                if (Value(note, "noteType").ToString() != "Slide") continue;
                try { ViewSlide((string)Value(note, "noteContent")); }
                catch (Exception) { return -1; }
            }
            count += notes.Length;
        }
        return count;
    }

    // How many notes were written, counting two digits as two. A part without a button is no note.
    private static int Written(string chart)
    {
        string text = chart;
        foreach (string pattern in new[] { @"\|\|[^\n]*\n?", @"\([^)]*\)", @"\{[^}]*\}", @"<HS[^>]*>", @"\s" }) text = System.Text.RegularExpressions.Regex.Replace(text, pattern, "");
        return text.Split(',').SkipLast(1).Select(slot => slot.Substring(Math.Max(0, slot.IndexOfAny("1234567890ABCDE".ToCharArray())))).Where(slot => slot != "E").SelectMany(slot => slot.Split('`'))
            .Sum(group => group.Length == 2 && group.All(char.IsDigit) ? 2 : group.Split('/', '*').Count(part => part.IndexOfAny("0123456789ABCDE".ToCharArray()) >= 0));
    }

    private static string List(string chart)
    {
        return string.Join(" | ", MajdataSyntaxChecker.Check(chart).Select(p => p.Code + " " + MajdataSyntaxChecker.Describe(p, "en-US")));
    }

    private static void Valid(string note)
    {
        string chart = "(120){4}" + note + ",1,\nE\n";
        Check(MajdataSyntaxChecker.Check(chart).Count == 0, "valid text is not reported: " + note + " -> " + List(chart));
        int played = Play(chart);
        Check(played == Written(chart), "the app plays every note of " + note + ": " + played);
    }

    // The app loses something in this text, so it must be reported as an error, and exactly once.
    private static void Broken(string chart, string code, string bad, string english, bool dropped = true)
    {
        List<SyntaxProblem> problems = MajdataSyntaxChecker.Check(chart);
        Check(problems.Count == 1, "one problem in " + chart + " -> " + List(chart));
        SyntaxProblem problem = problems[0];
        Check(problem.Code == code && problem.Text == bad, code + " with " + bad + " in " + chart + " -> " + problem.Code + " " + problem.Text);
        Check(chart.Substring(problem.Start, problem.Length) == problem.Text, "range matches the text in " + chart);
        int line = 1 + chart.Take(problem.Start).Count(c => c == '\n');
        int column = problem.Start - (problem.Start == 0 ? 0 : chart.LastIndexOf('\n', problem.Start - 1) + 1) + 1;
        Check(problem.Line == line && problem.Column == column, "line and column in " + chart);
        string message = MajdataSyntaxChecker.Describe(problem, "en-US");
        Check(message == "Line " + line + ": " + english, "message in " + chart + " -> " + message);
        string chinese = MajdataSyntaxChecker.Describe(problem, "zh-CN"), japanese = MajdataSyntaxChecker.Describe(problem, "ja");
        string shown = string.Join(" ", bad.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        Check(chinese.StartsWith("第 " + line + " 行：") && japanese.StartsWith(line + "行目: "), "line in Chinese and Japanese for " + chart);
        Check(chinese != japanese && chinese.Contains(shown) && japanese.Contains(shown) && !(chinese + japanese + message).Contains('{') | shown.Contains('{'), "text in Chinese and Japanese for " + chart);
        Check(MajdataSyntaxChecker.Describe(problem, "fr-FR") == message, "other languages use English");
        Check(problem.IsWarning == english.StartsWith("warning: "), "severity in " + chart);
        int played = Play(chart);
        if (dropped) Check(!problem.IsWarning && played != Written(chart), "the app really loses something in " + chart);
        if (problem.IsWarning) Check(played > 0, "the app still plays " + chart);
    }

    private static void Rules()
    {
        Action<string, string, string> note = (text, code, english) => Broken("(120){4}1,\n\n2," + text + ",3,\nE", code, text, english, code != "MissingSeparator" || text.Contains('-')); // the app plays 123 as a lone 1
        Action<string, string, string> warning = (text, code, english) => Broken("(120){4}1,\r\n" + text + ",3,\nE", code, text, "warning: " + english, false);
        note("5h[4:1", "MissingBracket", "missing \"]\" in 5h[4:1");
        note("5h4:1]", "MissingBracket", "missing \"[\" in 5h4:1]");
        note("1-5[4:1]]", "ExtraBracket", "extra \"]\" in 1-5[4:1]]");
        note("1-5[[4:1]", "ExtraBracket", "extra \"[\" in 1-5[[4:1]");
        note("1-5)[4:1]", "Unexpected", "unexpected \")\" in 1-5)[4:1]");
        note("4-", "NoEnd", "missing button after \"-\" in 4-");
        note("1pp[4:1]", "NoEnd", "missing button after \"pp\" in 1pp[4:1]");
        note("1V3[4:1]", "NoEnd", "missing button after \"V3\" in 1V3[4:1]");
        note("1--5[4:1]", "NoEnd", "missing button after \"-\" in 1--5[4:1]");
        note("1-5", "NoDuration", "missing duration such as [4:1] in 1-5");
        note("1-3-5", "NoDuration", "missing duration such as [4:1] in 1-3-5");
        note("1hb", "NoDuration", "missing duration such as [4:1] in 1hb");
        note("Ch", "NoDuration", "missing duration such as [4:1] in Ch");
        foreach (string bad in new[] { "[]", "[4]", "[4:]", "[4:1.5]", "[4.5:1]", "[0:1]", "[-4:1]", "[4:-1]", "[abc]", "[3##4:1]", "[3##150#4:1]", "[#4:1]", "[x#4:1]", "[0#4:1]", "[##x]", "[150#]", "[NaN#4:1]", "[1:2:3]" })
        {
            if (bad != "[1:2:3]" && bad != "[4:-1]" && bad != "[-4:1]") note("5h" + bad, "BadDuration", "bad duration " + bad + " in 5h" + bad);
            else Check(List("(120){4}5h" + bad + ",E").StartsWith("BadDuration"), "odd duration " + bad);
        }
        foreach (string bad in new[] { "[#2]", "[##2]", "[x##2]" }) note("1-5" + bad, "BadDuration", "bad duration " + bad + " in 1-5" + bad);
        note("1-9[4:1]", "BadButton", "button 9 is not 1 to 8 in 1-9[4:1]");
        note("9", "BadButton", "button 9 is not 1 to 8 in 9");
        note("0h[4:1]", "BadButton", "button 0 is not 1 to 8 in 0h[4:1]");
        note("19", "BadButton", "button 9 is not 1 to 8 in 19");
        note("A9", "BadTouch", "touch area A needs a number 1 to 8 in A9");
        note("B", "BadTouch", "touch area B needs a number 1 to 8 in B");
        note("A9-5[4:1]", "BadTouch", "touch area A needs a number 1 to 8 in A9-5[4:1]");
        note("1-B[4:1]", "BadTouch", "touch area B needs a number 1 to 8 in 1-B[4:1]");
        note("1-B9[4:1]", "BadTouch", "touch area B needs a number 1 to 8 in 1-B9[4:1]");
        note("B1-[4:1]", "NoEnd", "missing button after \"-\" in B1-[4:1]");
        note("1VB3[4:1]", "NoEnd", "missing button after \"VB3\" in 1VB3[4:1]");
        note("B1-5", "NoDuration", "missing duration such as [4:1] in B1-5");
        note("B1w5[4:1]", "TouchShape", "w cannot use a touch area in B1w5[4:1]");
        foreach (string shape in new[] { "p", "q", "pp", "qq", "s", "z", "w" })
        {
            note("B1" + shape + "B5[4:1]", "TouchShape", shape + " cannot use a touch area in B1" + shape + "B5[4:1]");
            note("1" + shape + "E5[4:1]", "TouchShape", shape + " cannot use a touch area in 1" + shape + "E5[4:1]");
        }
        foreach (string close in new[] { "A1-1", "1-A1", "B1-B1", "C-C", "B1VB1B2" }) note(close + "[4:1]", "BadSlide", "impossible slide " + close + " in " + close + "[4:1]");
        foreach (string middle in new[] { "Cv1", "B1vC", "C>1", "1<C", "B1^C" }) note(middle + "[4:1]", "BadSlide", "impossible slide " + middle + " in " + middle + "[4:1]");
        note("B1-B52[4:1]", "MissingSeparator", "missing \"/\" or \",\" before 2[4:1] in B1-B52[4:1]");
        note("C3-5[4:1]", "MissingSeparator", "missing \"/\" or \",\" before 3-5[4:1] in C3-5[4:1]");
        note("B1f-5[4:1]", "Unexpected", "unexpected \"f\" in B1f-5[4:1]");
        note("B1-5-B3[4:1]-7", "BadChain", "one duration at the end or one for each part is needed in B1-5-B3[4:1]-7");
        Broken("(120){4}B1-5[4:1]*B1-4[4:1],3,E", "AfterStar", "*B1-4[4:1]", "\"*\" must be followed by a slide without a start button in *B1-4[4:1]");
        Broken("(120){4}B1-5[4:1]*-B1[4:1],3,E", "BadSlide", "-B1[4:1]", "impossible slide B1-B1 in -B1[4:1]");
        note("1//2", "EmptyPart", "empty note next to \"/\" in 1//2");
        note("1/", "EmptyPart", "empty note next to \"/\" in 1/");
        note("1g-5[4:1]", "Unexpected", "unexpected \"g\" in 1g-5[4:1]");
        note("1@-5[4:1]", "Unexpected", "unexpected \"@\" in 1@-5[4:1]");
        note("1f-5[4:1]", "Unexpected", "unexpected \"f\" in 1f-5[4:1]");
        note("1h-5[4:1]", "Unexpected", "unexpected \"h\" in 1h-5[4:1]");
        note("1!?-5[4:1]", "Unexpected", "unexpected \"?\" in 1!?-5[4:1]");
        note("1H[4:1]", "Unexpected", "unexpected \"H\" in 1H[4:1]");
        note("1\t", "Unexpected", "unexpected \"Tab\" in 1");
        note("123", "MissingSeparator", "missing \"/\" or \",\" before 23 in 123");
        note("1b2b", "MissingSeparator", "missing \"/\" or \",\" before 2b in 1b2b");
        note("1b\n2b", "MissingSeparator", "missing \"/\" or \",\" before 2b in 1b 2b");
        note("12-5[4:1]", "MissingSeparator", "missing \"/\" or \",\" before 2-5[4:1] in 12-5[4:1]");
        note("1-5[4:1]6", "MissingSeparator", "missing \"/\" or \",\" before 6 in 1-5[4:1]6");
        note("1-3[4:1]-5", "BadChain", "one duration at the end or one for each part is needed in 1-3[4:1]-5");
        note("1-3-5[4:1]-7[4:1]", "BadChain", "one duration at the end or one for each part is needed in 1-3-5[4:1]-7[4:1]");
        note("1w5-2[4:1]", "WifiChain", "w cannot be chained with other shapes in 1w5-2[4:1]");
        Broken("(120){4}1,g,3,E", "NoButton", "g", "no start button in g", false);
        Broken("(120){4}1/-5[4:1],3,E", "NoButton", "-5[4:1]", "no start button in -5[4:1]");
        Broken("(120){4}-5[4:1],3,E", "NoButton", "-5[4:1]", "no start button in -5[4:1]", false);
        Broken("(120){4}1-5[4:1]*5-4[4:1],3,E", "AfterStar", "*5-4[4:1]", "\"*\" must be followed by a slide without a start button in *5-4[4:1]");
        Broken("(120){4}1-5[4:1]*,3,E", "AfterStar", "1-5[4:1]*", "\"*\" must be followed by a slide without a start button in 1-5[4:1]*");
        Broken("(120){4}1-5[4:1]*-4[4:1,3,E", "MissingBracket", "-4[4:1", "missing \"]\" in -4[4:1");
        Broken("(120){4}1-5[4:1]*-2[4:1],3,E", "BadSlide", "-2[4:1]", "impossible slide 1-2 in -2[4:1]");
        // Settings: every broken one blanks the whole chart in the app.
        foreach (string bad in new[] { "()", "(abc)", "(12x)" }) Broken(bad + "{4}1,\n2,\nE", "BadBpm", bad, "bpm must be a number above 0 in " + bad);
        foreach (string bad in new[] { "(0)", "(-120)", "(NaN)" }) Check(List(bad + "{4}1,2,E") == "BadBpm Line 1: bpm must be a number above 0 in " + bad, "bpm " + bad);
        foreach (string bad in new[] { "{}", "{4.5}", "{#0.5}", "{x}" }) Broken("(120){4}1,\n" + bad + "2,E", "BadBeat", bad, "beat must be a whole number above 0 in " + bad);
        foreach (string bad in new[] { "{0}", "{-4}" }) Check(List("(120)" + bad + "1,E") == "BadBeat Line 1: beat must be a whole number above 0 in " + bad, "beat " + bad);
        foreach (string bad in new[] { "<HS*>", "<HS*x>", "<HS1.5>" }) Broken("(120){4}1,\n" + bad + "2,E", "BadSpeed", bad, "speed must be written like <HS*1.5> in " + bad);
        Broken("(120{4}1,2,E", "MissingBracket", "(120", "missing \")\" in (120");
        Broken("(120){4 1,2,E", "MissingBracket", "{4 1", "missing \"}\" in {4 1");
        Broken("(120){4}<HS*1.5 1,2,E", "MissingBracket", "<HS*1.5 1", "missing \">\" in <HS*1.5 1");
        Broken("(120){4}HS*1.5>1,2,E", "MissingBracket", "HS*1.5>", "warning: missing \"<\" in HS*1.5>", false);
        Broken("(120)){4}1,2,E", "ExtraBracket", ")", "warning: extra \")\" in )", false);
        Broken("(120){4}1(130)2,E", "MissingComma", "1", "missing \",\" after 1, so it is never played");
        Broken("(120){4}1{8}2,E", "MissingComma", "1", "missing \",\" after 1, so it is never played");
        Broken("(120){4}1<HS*2>2,E", "MissingComma", "1", "missing \",\" after 1, so it is never played");
        Broken("(120){4}1,2\nE", "MissingComma", "2", "missing \",\" after 2, so it is never played", false);
        Broken("(120){4}1,2E", "MissingComma", "2", "missing \",\" after 2, so it is never played", false);
        Broken("{4}1,2,E", "NoBpm", "1", "no bpm such as (120) before 1", false);
        Broken("(120){4}1,2,\n3,\n\n", "MissingEnd", "", "warning: missing \"E\" at the end", false);
        // Odd text that the app plays anyway.
        warning("1g", "Ignored", "\"g\" is ignored in 1g");
        warning("1[4:1]", "Ignored", "\"[4:1]\" is ignored in 1[4:1]");
        warning("m1", "Ignored", "\"m\" is ignored in m1");
        warning("C3", "Ignored", "\"3\" is ignored in C3");
        warning("1`", "EmptyPart", "empty note next to \"`\" in 1`");
        warning("/1", "EmptyPart", "empty note next to \"/\" in /1");
        warning("5h[4:1]]", "ExtraBracket", "extra \"]\" in 5h[4:1]]");
        // Recovery, positions, comments and empty charts.
        List<SyntaxProblem> many = MajdataSyntaxChecker.Check("(12x){4}1,4-,\r\n{y}2,|| 4-, (x\r\n5h[4:1,A9/3,\r\n3/6-,E");
        Check(string.Join(" ", many.Select(p => p.Line + ":" + p.Column + p.Code)) == "1:1BadBpm 1:11NoEnd 2:1BadBeat 3:1MissingBracket 3:8BadTouch 4:3NoEnd", "every line is checked after an error");
        Check(List("(120){4}-1/(130)2,E").StartsWith("NoButton"), "a broken note right before a bpm");
        foreach (string clean in new[] { "", "\n\n", "|| only a comment", "(120)", "(120){4},,,,E", "(120){4}1,\nE\nnotes by someone", "(120){4}1||x-\n/2,E", "( 120 ){ 8 }<HS* 1 >1 / 2 ,\t3,\nE" })
            Check(MajdataSyntaxChecker.Check(clean).Count == 0, "nothing to report in " + clean + " -> " + List(clean));
        Check(MajdataSyntaxChecker.Check(null).Count == 0, "no chart");
    }

    private static readonly string[] Marks = { "-", "^", "v", "<", ">", "p", "q", "pp", "qq", "s", "z", "w" };
    private static readonly string[] Durations = { "[4:1]", "[8:3]", "[1:0]", "[150#4:1]", "[150.5#1.25]", "[0.5##1.25]", "[0##2]" };

    // Every start, turn and end button of every shape must agree with the viewer's own test.
    private static List<string> Shapes()
    {
        List<string> possible = new List<string>();
        IEnumerable<string> paths = Marks.Concat(Enumerable.Range(1, 8).Select(turn => "V" + turn));
        foreach (string mark in paths)
            for (int start = 1; start <= 8; start++)
                for (int end = 1; end <= 8; end++)
                {
                    string path = start + mark + end, chart = "(120){4}" + path + "[4:1],1,E";
                    bool plays = Play(chart) == 2;
                    List<SyntaxProblem> problems = MajdataSyntaxChecker.Check(chart);
                    Check(plays ? problems.Count == 0 : problems.Count == 1 && problems[0].Code == "BadSlide" && problems[0].Detail == path, "shape agrees with the viewer: " + path);
                    if (plays) possible.Add(path);
                }
        return possible;
    }

    // Every pair of places with at least one touch area, and some with a third place for V.
    private static List<string> TouchShapes()
    {
        string[] places = new[] { "", "A", "B", "D", "E" }.SelectMany(area => Enumerable.Range(1, 8).Select(number => area + number)).Append("C").ToArray();
        List<string> possible = new List<string>();
        for (int a = 0; a < places.Length; a++)
            for (int b = 0; b < places.Length; b++)
                foreach (string mark in new[] { "-", "v", "<", ">", "^", "V" + places[(a * 7 + b * 3) % places.Length] })
                {
                    string path = places[a] + mark + places[b], chart = "(120){4}" + path + "[4:1],1,E";
                    if (path.IndexOfAny("ABCDE".ToCharArray()) < 0) continue;
                    bool plays = Play(chart) == 2;
                    List<SyntaxProblem> problems = MajdataSyntaxChecker.Check(chart);
                    Check(plays ? problems.Count == 0 : problems.Count == 1 && problems[0].Code == "BadSlide" && problems[0].Detail == path, "touch slide agrees with the viewer: " + path + " " + List(chart));
                    if (plays) possible.Add(path);
                }
        Check(possible.Count > 7000, "most touch slides are possible: " + possible.Count);
        return possible;
    }

    private static List<string> ValidNotes(List<string> shapes)
    {
        List<string> notes = new List<string>();
        List<string> touches = TouchShapes();
        for (int i = 0; i < touches.Count; i += 11)
        {
            string shape = touches[i], duration = Durations[i % Durations.Length];
            int head = shape.IndexOfAny("-v<>^V".ToCharArray());
            notes.Add(shape + duration + new[] { "", "m", "b", "mb" }[i % 4]);
            notes.Add(shape.Insert(head, new[] { "b", "x", "m", "$", "!", "?", "bm" }[i % 7]) + new[] { "", "m", "b" }[i % 3] + duration);
            notes.Add(shape + "[4:1]*" + shape.Substring(head) + "[8:1]m");
        }
        notes.AddRange(new[] { "1-B4-7[4:1]", "B1-5p2[4:1]", "1p5-B2[4:1]", "B1-5[8:1]w1[8:1]".Replace("w1", "-1"), "1VB73[4:1]", "B1V35[4:1]", "C1-5[4:1]", "C2-B5[4:1]", "1-C1[4:1]", "1VC5[4:1]", "1VC1[4:1]", "1VC15[4:1]", "1-C2-5[4:1]", "B1*-5[4:1]", "C*-5[4:1]*-4[4:1]", "Ch[4:1]*-5[4:1]", "B1-5[4:1]/1-4[4:1]", "E1-E3[4:1]/E5-D7[4:1]", "1/B1-5[4:1]*-4[4:1]*vB5[4:1]", "D1 - B 5 [4:1]" });
        foreach (string button in new[] { "1", "8", "A1", "B8", "C", "C1", "C2", "D4", "E5" })
            foreach (string modifier in new[] { "", "b", "x", "f", "m", "bx", "xb", "bm", "mbx", "$", "$$" })
            {
                notes.Add(button + modifier);
                foreach (string duration in Durations.Append("[#2]").Append("[##2]"))
                {
                    notes.Add(button + modifier + "h" + duration);
                    notes.Add(button + "h" + modifier + duration);
                    notes.Add(button + "h" + duration + modifier);
                }
                if (button.Length == 1 && button != "C") notes.Add(button + modifier + "h");
            }
        notes.Add("1hm");
        foreach (string shape in shapes)
            for (int i = 0; i < Durations.Length; i++)
            {
                string head = shape.Substring(0, 1), path = shape.Substring(1), duration = Durations[i];
                notes.Add(shape + duration);
                notes.Add(head + new[] { "b", "x", "m", "$", "!", "?", "bx$$m" }[i] + path + duration);
                notes.Add(shape + new[] { "b", "m", "bm", "x", "!", "?", "mb" }[i] + duration);
                notes.Add(shape + duration + new[] { "m", "b", "mb", "x", "?", "!", "bm" }[i]);
            }
        // Chains: any possible second part, with one shared duration or one for each part.
        foreach (string first in shapes.Where((shape, i) => i % 5 == 0))
            foreach (string second in shapes.Where((shape, i) => shape[0] == first[first.Length - 1] && i % 7 == 0))
            {
                if (first.Contains('w') != second.Contains('w')) continue;
                notes.Add(first + second.Substring(1) + "[4:1]");
                notes.Add(first + "[4:1]" + second.Substring(1) + "m[#2]b");
                notes.Add(first + "m" + second.Substring(1) + "[150#4:1]*" + first.Substring(1) + "[4:1]m");
            }
        notes.AddRange(new[] { "12", "1/2", "1`2", "12`3/5", "1/2/3h[4:1]/A1f", "1-5[4:1]*-4[4:1]", "1-5[4:1]*-4[4:1]*v3[4:1]/7", "1*-5[4:1]", "1 - 5 [4:1]", "1/\n2", "", "E1/E2" });
        return notes;
    }

    private static void Mutations(List<string> valid)
    {
        Random random = new Random(1);
        const string Characters = "123456789012345678-^v<>Vpqszw[]:#.bxfmh$!?@*/`,ABCDE(){}|HSg \n\t";
        int broken = 0;
        for (int i = 0; i < 40000; i++)
        {
            StringBuilder text = new StringBuilder(valid[random.Next(valid.Count)]);
            for (int edits = random.Next(1, 4); edits > 0; edits--)
            {
                int at = random.Next(text.Length + 1), kind = random.Next(3);
                if (kind > 0 && at < text.Length) text.Remove(at, 1);
                if (kind < 2) text.Insert(at, Characters[random.Next(Characters.Length)]);
            }
            string chart = "(120){4}" + text + ",1,\nE\n";
            List<SyntaxProblem> problems = MajdataSyntaxChecker.Check(chart);
            foreach (SyntaxProblem problem in problems)
            {
                Check(problem.Length >= 0 && chart.Substring(problem.Start, problem.Length) == problem.Text, "range of " + chart);
                MajdataSyntaxChecker.Describe(problem, "ja");
            }
            bool plays = Play(chart) == Written(chart);
            if (!plays) broken++;
            if (problems.All(problem => problem.IsWarning)) Check(plays, "text the app cannot play is reported: " + chart + " -> " + List(chart));
        }
        // Any text at all must be checked without a crash.
        for (int i = 0; i < 100000; i++)
        {
            string junk = new string(Enumerable.Range(0, random.Next(30)).Select(at => Characters[random.Next(Characters.Length)]).ToArray());
            foreach (SyntaxProblem problem in MajdataSyntaxChecker.Check(junk)) MajdataSyntaxChecker.Describe(problem, "zh-CN");
        }
        Check(broken > 10000, "enough broken text was tried: " + broken);
    }

    private static void RealCharts(string folder)
    {
        foreach (string file in Directory.GetFiles(folder, "maidata*.txt", SearchOption.AllDirectories))
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                if (!lines[i].StartsWith("&inote_")) continue;
                int first = i;
                string chart = lines[i].Substring(lines[i].IndexOf('=') + 1) + "\n";
                while (i + 1 < lines.Length && !lines[i + 1].StartsWith("&")) chart += lines[++i] + "\n";
                List<SyntaxProblem> problems = MajdataSyntaxChecker.Check(chart);
                int played = Play(chart), written = Written(chart);
                Stopwatch watch = Stopwatch.StartNew();
                for (int run = 0; run < 50; run++) MajdataSyntaxChecker.Check(chart);
                double time = watch.Elapsed.TotalMilliseconds / 50;
                Console.WriteLine(Path.GetFileName(Path.GetDirectoryName(file)) + "\\" + Path.GetFileName(file) + " " + lines[first].Split('=')[0] + ": " + chart.Length + " characters, " + written + " notes, app plays " + played + ", " + problems.Count + " problems, " + time.ToString("0.00") + " ms");
                foreach (SyntaxProblem problem in problems) Console.WriteLine("    " + MajdataSyntaxChecker.Describe(problem, "en-US"));
                Check(time < 20, "speed on " + file);
                if (problems.All(problem => problem.IsWarning)) Check(played == written, "the app plays all of " + file);
            }
        }
    }

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        // The app always runs in zh-CN, en-US or ja, which all use a decimal point.
        CultureInfo.CurrentCulture = new CultureInfo("en-US");
        try
        {
            LoadApp(Path.GetFullPath(args[0]));
            Rules();
            List<string> valid = ValidNotes(Shapes());
            foreach (string note in valid) Valid(note);
            Mutations(valid);
            string big = "(200){16}" + string.Concat(Enumerable.Range(0, 5000).Select(i => valid[i * 7 % valid.Count] + ",")) + "\nE";
            for (int i = 0; i < 20; i++) MajdataSyntaxChecker.Check(big);
            Stopwatch watch = Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) MajdataSyntaxChecker.Check(big);
            double time = watch.Elapsed.TotalMilliseconds / 20;
            Check(time < 20, "5000 notes in " + time + " ms");
            if (args.Length > 1) RealCharts(args[1]);
            Console.WriteLine("PASS: " + Checks + " syntax checks (rules, messages, " + valid.Count + " valid notes, 40000 random edits against the app's parser; 5000 notes take " + time.ToString("0.0") + " ms).");
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            return 1;
        }
    }
}
