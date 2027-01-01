// SPDX-License-Identifier: GPL-3.0-or-later
// Finds the chart text that Majdata v4.3.1 drops, stops at, or cannot draw. The rules follow its
// SimaiProcess.Serialize and getNotes (editor) and JsonDataLoader.InstantiateStarGroup (viewer).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public sealed class SyntaxProblem
{
    public int Line;
    public int Column;
    public int Start;
    public int Length;
    public bool IsWarning;
    public string Code;
    public string Text;
    public string Detail; // the part of Text the message points at, such as a missing "]"
}

public static class MajdataSyntaxChecker
{
    // {0} is the bad text, {1} the detail. Order: zh-CN, en-US, ja.
    private static readonly Dictionary<string, string[]> Messages = new Dictionary<string, string[]> {
        { "MissingBracket", new[] { "{0} 缺少 \"{1}\"", "missing \"{1}\" in {0}", "{0} に \"{1}\" がありません" } },
        { "ExtraBracket", new[] { "{0} 多了 \"{1}\"", "extra \"{1}\" in {0}", "{0} に余分な \"{1}\" があります" } },
        { "BadBpm", new[] { "{0} 的 BPM 必须是大于 0 的数字", "bpm must be a number above 0 in {0}", "{0} のBPMは0より大きい数字にしてください" } },
        { "BadBeat", new[] { "{0} 的节拍必须是大于 0 的整数", "beat must be a whole number above 0 in {0}", "{0} の拍数は0より大きい整数にしてください" } },
        { "BadSpeed", new[] { "{0} 的流速应写成 <HS*1.5>", "speed must be written like <HS*1.5> in {0}", "{0} の速度は <HS*1.5> の形で書いてください" } },
        { "NoBpm", new[] { "{0} 之前没有 BPM，例如 (120)", "no bpm such as (120) before {0}", "{0} の前に (120) のようなBPMがありません" } },
        { "Unexpected", new[] { "{0} 中有不能使用的 \"{1}\"", "unexpected \"{1}\" in {0}", "{0} に使えない \"{1}\" があります" } },
        { "Ignored", new[] { "{0} 中的 \"{1}\" 会被忽略", "\"{1}\" is ignored in {0}", "{0} の \"{1}\" は無視されます" } },
        { "MissingSeparator", new[] { "{0} 中的 {1} 之前缺少 \"/\" 或 \",\"", "missing \"/\" or \",\" before {1} in {0}", "{0} の {1} の前に \"/\" か \",\" がありません" } },
        { "MissingComma", new[] { "{0} 后面缺少 \",\"，不会播放", "missing \",\" after {0}, so it is never played", "{0} の後に \",\" がないため再生されません" } },
        { "EmptyPart", new[] { "{0} 中 \"{1}\" 旁边没有音符", "empty note next to \"{1}\" in {0}", "{0} の \"{1}\" の横にノーツがありません" } },
        { "NoButton", new[] { "{0} 没有起始按键", "no start button in {0}", "{0} に開始ボタンがありません" } },
        { "BadButton", new[] { "{0} 中的按键 {1} 不在 1 到 8 之间", "button {1} is not 1 to 8 in {0}", "{0} のボタン {1} は1から8ではありません" } },
        { "BadTouch", new[] { "{0} 的触摸区 {1} 需要 1 到 8 的数字", "touch area {1} needs a number 1 to 8 in {0}", "{0} のタッチエリア {1} には1から8の数字が必要です" } },
        { "NoDuration", new[] { "{0} 缺少时长，例如 [4:1]", "missing duration such as [4:1] in {0}", "{0} に [4:1] のような長さがありません" } },
        { "BadDuration", new[] { "{0} 的时长 {1} 无效", "bad duration {1} in {0}", "{0} の長さ {1} が正しくありません" } },
        { "NoEnd", new[] { "{0} 中 \"{1}\" 后面缺少按键", "missing button after \"{1}\" in {0}", "{0} の \"{1}\" の後にボタンがありません" } },
        { "BadSlide", new[] { "{0} 中的 {1} 不是可用的星星", "impossible slide {1} in {0}", "{0} の {1} は使えないスライドです" } },
        { "TouchShape", new[] { "{0} 中的 {1} 不能使用触摸区", "{1} cannot use a touch area in {0}", "{0} の {1} ではタッチエリアを使えません" } },
        { "BadChain", new[] { "{0} 需要在最后写一个时长，或每段各写一个", "one duration at the end or one for each part is needed in {0}", "{0} には最後に1つ、または各部分に1つずつ長さが必要です" } },
        { "WifiChain", new[] { "{0} 中 w 不能与其他形状组合", "w cannot be chained with other shapes in {0}", "{0} の w は他の形とつなげられません" } },
        { "AfterStar", new[] { "{0} 中 \"*\" 后面应是不带起始按键的星星", "\"*\" must be followed by a slide without a start button in {0}", "{0} の \"*\" の後には開始ボタンのないスライドが必要です" } },
        { "MissingEnd", new[] { "结尾缺少 \"E\"", "missing \"E\" at the end", "最後に \"E\" がありません" } } };

    internal static int LanguageIndex(string language) { return language == "zh-CN" ? 0 : language == "ja" ? 2 : 1; }

    public static string Describe(SyntaxProblem problem, string language)
    {
        int index = LanguageIndex(language);
        string text = string.Join(" ", problem.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length > 60) text = text.Substring(0, 60) + "...";
        string line = new[] { "第 {0} 行：", "Line {0}: ", "{0}行目: " }[index];
        string warning = problem.IsWarning ? new[] { "警告：", "warning: ", "警告: " }[index] : "";
        return string.Format(line, problem.Line) + warning + string.Format(Messages[problem.Code][index], text, problem.Detail);
    }

    public static List<SyntaxProblem> Check(string chart) { return new Checker(chart ?? "").Run(); }

    private sealed class Checker
    {
        private const string SlideMarks = "-^v<>Vpqszw";
        private readonly string text;
        private readonly List<SyntaxProblem> problems = new List<SyntaxProblem>();
        // The text since the last comma without spaces, line breaks and comments, and where each character came from.
        private readonly StringBuilder pending = new StringBuilder();
        private readonly List<int> places = new List<int>();
        private string slot;
        private bool hasBpm, ended;

        public Checker(string chart) { text = chart; }

        public List<SyntaxProblem> Run()
        {
            bool hasComma = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '|' && i + 1 < text.Length && text[i + 1] == '|')
                {
                    while (i < text.Length && text[i] != '\n') i++;
                }
                else if (c == '(') { i = Setting(i, i + 1, ')', "BadBpm"); hasBpm = true; }
                else if (c == '{') i = Setting(i, i + 1, '}', "BadBeat");
                else if (c == 'H' && i + 1 < text.Length && text[i + 1] == 'S')
                {
                    bool open = pending.Length > 0 && pending[pending.Length - 1] == '<';
                    int from = open ? places[pending.Length - 1] : i;
                    if (open) { pending.Length--; places.RemoveAt(pending.Length); }
                    int count = problems.Count, star = i + 2 < text.Length && text[i + 2] == '*' ? 3 : 0;
                    i = Setting(from, i + star, '>', "BadSpeed");
                    if (!open && problems.Count == count) Add("MissingBracket", from, i + 1, "<", true);
                }
                else if (c == ',')
                {
                    if (!hasBpm)
                    {
                        hasBpm = true;
                        Add("NoBpm", places.Count > 0 ? places[0] : i, places.Count > 0 ? places[places.Count - 1] + 1 : i + 1, "");
                    }
                    hasComma = true;
                    Flush(true);
                }
                else if (c != ' ' && c != '\n' && c != '\r') { pending.Append(c); places.Add(i); }
            }
            Flush(false);
            if (hasComma && !ended)
            {
                int end = text.TrimEnd().Length;
                Add("MissingEnd", end, end, "E", true);
            }
            problems.Sort((a, b) => a.Start.CompareTo(b.Start));
            int line = 1, lineStart = 0, at = 0;
            foreach (SyntaxProblem problem in problems)
            {
                for (; at < problem.Start; at++)
                    if (text[at] == '\n') { line++; lineStart = at + 1; }
                problem.Line = line;
                problem.Column = problem.Start - lineStart + 1;
            }
            return problems;
        }

        private void Add(string code, int from, int to, string detail, bool warning = false)
        {
            problems.Add(new SyntaxProblem { Code = code, Start = from, Length = to - from, Text = text.Substring(from, to - from), Detail = detail, IsWarning = warning });
        }

        private bool Report(string code, int from, int to, string detail, bool warning = false)
        {
            Add(code, places[from], places[to - 1] + 1, detail, warning);
            return false;
        }

        // A bpm, beat or speed. Returns the last character it used.
        private int Setting(int from, int valueStart, char close, string code)
        {
            int count = problems.Count;
            Flush(false);
            int end = valueStart >= text.Length ? -1 : text.IndexOf(close, valueStart, Math.Min(64, text.Length - valueStart));
            if (end >= 0)
            {
                string value = text.Substring(valueStart, end - valueStart);
                float number;
                int whole;
                if (code == "BadBeat" ? int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out whole) && whole > 0
                    : float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && float.IsFinite(number) && (number > 0 || code == "BadSpeed")) return end;
            }
            // The app would read on to any later bracket; stopping early keeps the following notes checked.
            for (end = valueStart; end < text.Length && text[end] != close && "(){}[]<>,\n\r".IndexOf(text[end]) < 0;) end++;
            bool closed = end < text.Length && text[end] == close;
            if (closed) end++;
            // Losing the note before it is part of the same mistake, as in 1(,
            if (!closed) problems.RemoveRange(count, problems.Count - count);
            Add(closed ? code : "MissingBracket", from, end, closed ? "" : close.ToString());
            return end - 1;
        }

        private static bool Digit(char c) { return c >= '0' && c <= '9'; }

        private static bool Blank(char c)
        {
            return char.IsWhiteSpace(c) || char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format;
        }

        private static string Show(char c) { return !Blank(c) ? c.ToString() : c == '\t' ? "Tab" : "U+" + ((int)c).ToString("X4"); }

        // Checks the collected text. Without a comma behind it the app never plays it.
        private void Flush(bool played)
        {
            slot = pending.ToString();
            pending.Clear();
            Slot(played);
            places.Clear();
        }

        private void Slot(bool played)
        {
            int first = slot.IndexOfAny("1234567890ABCDE".ToCharArray());
            int stray = 0, strayEnd = first < 0 ? slot.Length : first;
            while (stray < strayEnd && Blank(slot[stray])) stray++;
            while (strayEnd > stray && Blank(slot[strayEnd - 1])) strayEnd--;
            // The app looks for a speed after any H, so one H can blank the whole chart.
            int speed = slot.IndexOf('H');
            if (speed >= 0) { Report("Unexpected", stray, slot.Length, "H"); return; }
            int start = Math.Max(first, 0);
            if (strayEnd > stray)
            {
                string ignored = slot.Substring(stray, strayEnd - stray);
                bool separators = ignored.All(c => c == '/' || c == '`');
                if (ignored.All(c => ")}>]".IndexOf(c) >= 0)) Report("ExtraBracket", stray, strayEnd, ignored.Substring(0, 1), true);
                else if (first < 0)
                {
                    if (played) Report("NoButton", stray, strayEnd, "");
                    else if (hasBpm && !ended) Report("Ignored", stray, strayEnd, ignored, true);
                }
                else if (ignored.IndexOfAny((SlideMarks + "[*").ToCharArray()) >= 0)
                {
                    int next = slot.IndexOfAny(new[] { '/', '`' }, first);
                    Report("NoButton", stray, next < 0 ? slot.Length : next, "");
                    if (next < 0) return;
                    start = next + 1;
                }
                else Report(separators ? "EmptyPart" : "Ignored", stray, slot.Length, separators ? ignored.Substring(0, 1) : ignored, true);
            }
            if (first < 0) return;
            int length = slot.Length;
            while (length > start && Blank(slot[length - 1])) length--;
            if (!played)
            {
                if (ended || start >= length) return;
                // E followed by anything but its number is the end of the chart, whatever comes after it.
                bool end = slot[start] == 'E' && (start + 1 >= length || !Digit(slot[start + 1]));
                ended = end || slot[length - 1] == 'E';
                if (!end) Report("MissingComma", start, ended ? length - 1 : length, ",");
                return;
            }
            if (length == start + 1 && slot[start] == 'E') { ended = true; return; }
            foreach ((int from, int to) in Split('`', start, slot.Length))
                if (from == to) Empty('`', from, true);
                else if (to - from == 2 && Digit(slot[from]) && Digit(slot[from + 1]))
                {
                    if (Button(from, from, to)) Button(from + 1, from, to);
                }
                else if (to - from == 2 && Digit(slot[from]) && slot[from + 1] >= '\t' && slot[from + 1] <= '\r')
                    // The app takes a digit and a tab for two digits and drops both.
                    Report("Unexpected", from, to, Show(slot[from + 1]));
                else
                    foreach ((int a, int b) in Split('/', from, to))
                        if (a == b) Empty('/', a, false);
                        else SameHead(a, b);
        }

        private List<(int, int)> Split(char separator, int from, int to)
        {
            List<(int, int)> parts = new List<(int, int)>();
            for (int i = from; i <= to; i++)
                if (i == to || slot[i] == separator) { parts.Add((from, i)); from = i + 1; }
            return parts;
        }

        private void Empty(char separator, int at, bool warning)
        {
            // One message for a run such as 1///2.
            if (at > 1 && slot[at - 1] == separator && slot[at - 2] == separator) return;
            Report("EmptyPart", 0, slot.Length, separator.ToString(), warning);
        }

        private static bool Area(char c) { return c >= 'A' && c <= 'E'; }

        private bool Button(int at, int from, int to)
        {
            return slot[at] >= '1' && slot[at] <= '8' || Report("BadButton", from, to, slot[at].ToString());
        }

        private void SameHead(int from, int to)
        {
            List<(int, int)> parts = Split('*', from, to);
            for (int i = 0; i < parts.Count; i++)
            {
                (int a, int b) = parts[i];
                if (a == b)
                {
                    if (i == 0) Report("NoButton", from, to, ""); else Report("AfterStar", from, to, "");
                    return;
                }
                if (i == 0) Note(a, b, null);
                else if (Digit(slot[a]) || Area(slot[a]) || slot.IndexOfAny(SlideMarks.ToCharArray(), a, b - a) < 0) Report("AfterStar", a - 1, b, "");
                else Note(a, b, slot[from] == 'C' ? "C" : slot.Substring(from, Area(slot[from]) ? 2 : 1));
            }
        }

        // One note, reported at most once. head is the shared start of a part after *, otherwise null.
        private bool Note(int from, int to, string head)
        {
            bool touch = head == null && Area(slot[from]);
            bool slide = false, hold = false, inside = false, harmless = true;
            for (int i = from; i < to; i++)
            {
                if (slot[i] == '[') inside = true;
                bool mark = SlideMarks.IndexOf(slot[i]) >= 0;
                slide |= mark && !inside;
                hold |= slot[i] == 'h' && !inside;
                // The app also finds these inside a duration. Without them it plays a tap and skips the rest.
                harmless &= !mark && slot[i] != 'h' && (inside || !Digit(slot[i]) || i == from || touch && i == from + 1);
                if (slot[i] == ']') inside = false;
            }
            hold &= !slide;
            int rest = head == null ? from + 1 : from;
            string ignored = null; // the first text the app skips but still plays the note
            if (touch)
            {
                if (slot[from] != 'C')
                {
                    if (rest == to || slot[rest] < '1' || slot[rest] > '8') return Report("BadTouch", from, to, slot[from].ToString());
                    rest++;
                }
                // Only the number of a plain touch may be odd.
                else if (rest < to && Digit(slot[rest]) && (!slide || slot[rest] == '1' || slot[rest] == '2'))
                {
                    if (slot[rest] != '1' && slot[rest] != '2') ignored = slot[rest].ToString();
                    rest++;
                }
            }
            else if (head == null)
            {
                if (!Digit(slot[from])) return Report("NoButton", from, to, "");
                if (!Button(from, from, to)) return false;
            }
            if (head == null) head = slot[from] == 'C' ? "C" : slot.Substring(from, touch ? 2 : 1);

            int open = -1;
            for (int i = rest; i < to; i++)
                if (slot[i] == '[')
                {
                    if (open >= 0) return Report("ExtraBracket", from, to, "[", harmless);
                    open = i;
                }
                else if (slot[i] == ']')
                {
                    if (open < 0)
                    {
                        bool extra = slot[i - 1] == ']';
                        // The app only looks at the first ] of a hold, so check its duration first.
                        if (extra && hold) continue;
                        return Report(extra ? "ExtraBracket" : "MissingBracket", from, to, extra ? "]" : "[", harmless);
                    }
                    open = -1;
                }
            if (open >= 0) return Report("MissingBracket", from, to, "]", harmless);
            return slide ? Slide(from, rest, to, head) : Plain(from, rest, to, hold, touch, ignored);
        }

        private bool Plain(int from, int rest, int to, bool hold, bool touch, string ignored)
        {
            // m is removed before the app looks for a last h, which alone means a hold without length.
            int last = to - 1;
            while (slot[last] == 'm') last--;
            bool needsDuration = hold && (touch || slot[last] != 'h'), hasDuration = false;
            for (int i = rest; i < to; i++)
            {
                if (slot[i] == '[')
                {
                    int end = slot.IndexOf(']', i);
                    string duration = slot.Substring(i, end + 1 - i);
                    if (needsDuration && !Duration(duration, false) || duration.IndexOfAny((SlideMarks + "h").ToCharArray()) >= 0) return Report("BadDuration", from, to, duration);
                    if (!hold) ignored = ignored ?? duration;
                    hasDuration = true;
                    i = end;
                }
                else if (Digit(slot[i])) return Report("MissingSeparator", from, to, slot.Substring(i, to - i));
                else if ("bxfmh$".IndexOf(slot[i]) < 0 && !Blank(slot[i])) ignored = ignored ?? slot[i].ToString();
            }
            if (needsDuration && !hasDuration) return Report("NoDuration", from, to, "");
            return ignored == null || Report(ignored == "]" ? "ExtraBracket" : "Ignored", from, to, ignored, true);
        }

        private bool Slide(int from, int rest, int to, string place)
        {
            // The app removes these anywhere in the note, and ? only when there is no !
            string modifiers = slot.IndexOf('!', from, to - from) >= 0 ? "mbx$!" : "mbx$?";
            StringBuilder clean = new StringBuilder();
            bool inside = false;
            for (int i = rest; i < to; i++)
            {
                if (slot[i] == '[') inside = true;
                if (inside || modifiers.IndexOf(slot[i]) < 0) clean.Append(slot[i]);
                if (slot[i] == ']') inside = false;
            }
            string path = clean.ToString();
            int parts = 0, durations = 0, wifis = 0, at = 0;
            bool lastTimed = false;
            while (at < path.Length)
            {
                char mark = path[at];
                if (Digit(mark)) return Report("MissingSeparator", from, to, path.Substring(at));
                if (SlideMarks.IndexOf(mark) < 0) return Report("Unexpected", from, to, Show(mark));
                int shapeStart = at++;
                if ((mark == 'p' || mark == 'q') && at < path.Length && path[at] == mark) at++;
                string shape = path.Substring(shapeStart, at - shapeStart);
                string via = "", end = "";
                for (int i = mark == 'V' ? 0 : 1; i < 2; i++)
                {
                    if (at >= path.Length || !Digit(path[at]) && !Area(path[at])) return Report("NoEnd", from, to, path.Substring(shapeStart, at - shapeStart));
                    via = end;
                    char area = path[at];
                    end = path[at++].ToString();
                    if (area == 'C')
                    {
                        // C1 and C2 are the same place. In 1VC1 the 1 is the end.
                        bool numbered = at < path.Length && (path[at] == '1' || path[at] == '2');
                        if (numbered && (i == 1 || at + 1 < path.Length && (Digit(path[at + 1]) || Area(path[at + 1])))) at++;
                        continue;
                    }
                    if (Area(area))
                    {
                        if (at >= path.Length || path[at] < '1' || path[at] > '8') return Report("BadTouch", from, to, end);
                        end += path[at++];
                    }
                    else if (area == '0' || area == '9') return Report("BadButton", from, to, end);
                }
                if (Area(place[0]) || Area(end[0]) || via != "" && Area(via[0]))
                {
                    if (MajdataSlidePath.TouchShapes.IndexOf(shape, StringComparison.Ordinal) < 0) return Report("TouchShape", from, to, shape);
                    if (!MajdataSlidePath.CanDraw(place, shape, via, end)) return Report("BadSlide", from, to, place + path.Substring(shapeStart, at - shapeStart));
                }
                else if (place[0] >= '1' && place[0] <= '8' && !Possible(shape, via == "" ? 0 : (via[0] - place[0] + 8) % 8, (end[0] - place[0] + 8) % 8))
                    return Report("BadSlide", from, to, place + path.Substring(shapeStart, at - shapeStart));
                lastTimed = at < path.Length && path[at] == '[';
                if (lastTimed)
                {
                    int close = path.IndexOf(']', at);
                    string duration = path.Substring(at, close + 1 - at);
                    if (!Duration(duration, durations == 0)) return Report("BadDuration", from, to, duration);
                    durations++;
                    at = close + 1;
                }
                if (mark == 'w') wifis++;
                parts++;
                place = end;
            }
            if (durations == 0) return Report("NoDuration", from, to, "");
            if (durations != parts && (durations != 1 || !lastTimed)) return Report("BadChain", from, to, "");
            return wifis == 0 || wifis == parts || Report("WifiChain", from, to, "");
        }

        // via and end count buttons clockwise from the start button.
        private static bool Possible(string shape, int via, int end)
        {
            switch (shape)
            {
                case "-": return end >= 2 && end <= 6;
                case "^": return end != 0 && end != 4;
                case "v": return end != 4;
                case "s": case "z": case "w": return end == 4;
                case "V": return via == 2 ? end >= 4 : via == 6 && end >= 1 && end <= 4;
                default: return true;
            }
        }

        // The first duration of a slide also gives the waiting time, so the part before # must be filled in there.
        private static bool Duration(string duration, bool waits)
        {
            string[] parts = duration.Substring(1, duration.Length - 2).Split('#');
            double number;
            if (parts.Length == 1) return Beats(parts[0]);
            if (parts.Length == 2) return parts[1].Contains(':') ? Seconds(parts[0], out number) && number > 0 && Beats(parts[1])
                : Seconds(parts[1], out number) && (parts[0] == "" ? !waits : Seconds(parts[0], out number) && number > 0);
            return parts.Length == 3 && parts[1] == "" && Seconds(parts[2], out number) && (parts[0] == "" ? !waits : Seconds(parts[0], out number));
        }

        // No signs: the app takes any - inside the brackets for a slide.
        private const NumberStyles Unsigned = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;

        private static bool Seconds(string value, out double number)
        {
            return double.TryParse(value, Unsigned | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);
        }

        private static bool Beats(string value)
        {
            string[] parts = value.Split(':');
            int divide, count;
            return parts.Length == 2 && int.TryParse(parts[0], Unsigned, CultureInfo.InvariantCulture, out divide) && divide > 0
                && int.TryParse(parts[1], Unsigned, CultureInfo.InvariantCulture, out count);
        }
    }
}

public static class MajdataSyntaxWindow
{
    private static readonly string[] TitleText = { "语法检查", "Syntax Check", "構文チェック" };
    private static readonly string[] NoneText = { "没有发现问题", "No problems found", "問題は見つかりませんでした" };
    private static readonly string[] FoundText = { "发现 {0} 个问题。双击或按 Enter 选中该处文本。", "Problems: {0}. Double-click or press Enter to select the text.", "問題: {0}件。ダブルクリックかEnterでその部分を選択します。" };
    private static readonly string[] RefreshText = { "刷新", "Refresh", "更新" };
    // One window for each title.
    private static readonly Dictionary<string[], View> Windows = new Dictionary<string[], View>();

    public sealed class Row
    {
        public string Text;
        public int Start, Length;
        public bool IsWarning;
    }

    public static void Show(Window owner, Func<string> getChart, string language, Action<int, int> select)
    {
        Show(owner, TitleText, NoneText, FoundText, () => MajdataSyntaxChecker.Check(getChart()).Select(problem => new Row {
            Text = MajdataSyntaxChecker.Describe(problem, language), Start = problem.Start, Length = problem.Length, IsWarning = problem.IsWarning }).ToList(), language, select);
    }

    public static void Show(Window owner, string[] title, string[] none, string[] found, Func<List<Row>> find, string language, Action<int, int> select)
    {
        View window;
        if (!Windows.TryGetValue(title, out window))
        {
            Windows[title] = window = new View { Owner = owner, TitleTexts = title, NoneTexts = none, FoundTexts = found };
            window.Closed += (sender, e) => Windows.Remove(title);
        }
        window.Find = find;
        window.LanguageName = language;
        window.SelectText = select;
        window.Refresh();
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    private sealed class View : Window
    {
        public string[] TitleTexts, NoneTexts, FoundTexts;
        public Func<List<Row>> Find;
        public string LanguageName;
        public Action<int, int> SelectText;
        private readonly TextBlock summary = new TextBlock { Margin = new Thickness(6), FontSize = 13, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button refresh = new Button { Margin = new Thickness(6), Padding = new Thickness(10, 2, 10, 2) };
        private readonly ListBox list = new ListBox { FontSize = 13 };

        public View()
        {
            Width = 560;
            Height = 350;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(BackgroundProperty, "WindowBackground");
            summary.SetResourceReference(TextBlock.ForegroundProperty, "ButtonForeground");
            foreach (Control control in new Control[] { refresh, list })
            {
                control.SetResourceReference(ForegroundProperty, "ButtonForeground");
                control.SetResourceReference(BackgroundProperty, "ButtonsBackground");
            }
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            DockPanel top = new DockPanel(), all = new DockPanel();
            DockPanel.SetDock(refresh, Dock.Right);
            DockPanel.SetDock(top, Dock.Top);
            top.Children.Add(refresh);
            top.Children.Add(summary);
            all.Children.Add(top);
            all.Children.Add(list);
            Content = all;
            refresh.Click += (sender, e) => Refresh();
            Activated += (sender, e) => Refresh();
            // Only a double-click on a row, not on the scroll bar or the empty space below.
            list.MouseDoubleClick += (sender, e) => { if (ItemsControl.ContainerFromElement(list, (DependencyObject)e.OriginalSource) != null) Go(); };
            PreviewKeyDown += (sender, e) => {
                if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.Enter && !refresh.IsKeyboardFocused) Go();
                else return;
                e.Handled = true;
            };
        }

        private void Go()
        {
            ListBoxItem item = list.SelectedItem as ListBoxItem;
            if (item == null) return;
            Row row = (Row)item.Tag;
            SelectText(row.Start, row.Length);
        }

        public void Refresh()
        {
            int language = MajdataSyntaxChecker.LanguageIndex(LanguageName);
            List<Row> problems = Find();
            Title = TitleTexts[language];
            refresh.Content = RefreshText[language];
            summary.Text = problems.Count == 0 ? NoneTexts[language] : string.Format(FoundTexts[language], problems.Count);
            string[] lines = problems.Select(problem => problem.Text).ToArray();
            ListBoxItem[] old = list.Items.Cast<ListBoxItem>().ToArray();
            // Keep unchanged rows, so a double-click that also activates the window still lands on its row.
            if (old.Select(item => ((TextBlock)item.Content).Text).SequenceEqual(lines))
            {
                for (int i = 0; i < old.Length; i++) old[i].Tag = problems[i];
                return;
            }
            int selected = list.SelectedIndex;
            list.Items.Clear();
            for (int i = 0; i < lines.Length; i++)
            {
                TextBlock text = new TextBlock { Text = lines[i], TextWrapping = TextWrapping.Wrap };
                if (problems[i].IsWarning) text.Foreground = Brushes.Khaki;
                list.Items.Add(new ListBoxItem { Content = text, Tag = problems[i], Padding = new Thickness(6, 3, 6, 3) });
            }
            if (lines.Length == 0) return;
            list.SelectedIndex = Math.Clamp(selected, 0, lines.Length - 1);
            // The arrow keys work at once, without a click into the list first.
            if (!list.IsKeyboardFocusWithin) Dispatcher.BeginInvoke(new Action(() => ((ListBoxItem)list.SelectedItem)?.Focus()));
        }
    }
}
