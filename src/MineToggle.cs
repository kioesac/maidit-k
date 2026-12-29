// SPDX-License-Identifier: GPL-3.0-or-later
// The "make mine" shortcut: adds m to every selected note, or removes it when all of them are mines.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class MajdataMineToggle
{
    // One note between separators, as positions in the chart text without spaces and line breaks.
    private sealed class Part
    {
        public readonly List<int> Chars = new List<int>();
        public bool SameHead; // the 5 in 1-3[4:1]*-5[4:1], which has no star of its own
        public bool Alone; // not joined by / or *, so 12 means 1/2
    }

    private const string SlideMarks = "-^v<>Vpqszw";
    private const string Number = @"(?:\d+\.?\d*|\.\d+)";
    private const string Path = @"(?:(?:V" + MajdataSlidePath.Place + "|pp|qq|[-^v<>pqszw])" + MajdataSlidePath.Place + @"[bxf$!?]*(?:\[(?:(?:" + Number + @"#)?\d+:\d+|" + Number + "##?" + Number + @")\][bxf$!?]*)?)+$";
    // Only what the editor's parser accepts. Other text stays as it is.
    private static readonly Regex Note = new Regex(
        @"^(?:[1-8]|[ABDE][1-8]|C[12]?)[bxf$]*(?:h[bxf$]*\[(?:(?:" + Number + @"#)?\d+:\d+|(?:" + Number + ")?##?" + Number + @")\][bxf$]*)?$" +
        @"|^[1-8][bxf$]*h$|^(?=.*\[)" + MajdataSlidePath.Place + "[bxf$!?]*" + Path, RegexOptions.Compiled);
    private static readonly Regex SameHeadPath = new Regex(@"^(?=.*\[)" + Path, RegexOptions.Compiled);
    private static readonly Regex TwoTaps = new Regex("^[1-8]{2}$", RegexOptions.Compiled);

    // Follows SimaiProcess.Serialize and getNotes, so both see the same notes.
    private static List<Part> Read(string chart)
    {
        List<Part> parts = new List<Part>(), beat = new List<Part>();
        Part part = new Part();
        char before = ',';
        for (int i = 0; i <= chart.Length; i++)
        {
            char c = i < chart.Length ? chart[i] : ',';
            if (c == '|' && i + 1 < chart.Length && chart[i + 1] == '|')
            {
                i = chart.IndexOf('\n', i);
                if (i < 0) i = chart.Length - 1;
                continue;
            }
            int setting = "({H".IndexOf(c);
            if (setting >= 0)
            {
                // The parser forgets everything before a setting in the same beat.
                beat.Clear();
                part = new Part();
                before = ',';
                i = chart.IndexOf(")}>"[setting], i);
                if (i < 0) break;
            }
            else if (c == ',' || c == '`' || c == '/' || c == '*')
            {
                part.SameHead = before == '*';
                part.Alone = (before == ',' || before == '`') && (c == ',' || c == '`');
                if (part.Chars.Count > 0) beat.Add(part);
                part = new Part();
                before = c;
                if (c != ',') continue;
                parts.AddRange(beat);
                beat.Clear();
            }
            else if (!char.IsWhiteSpace(c)) part.Chars.Add(i);
        }
        return parts;
    }

    public static string Toggle(string text) { return Toggle(text, 0, text.Length); }

    // Returns the new text of the selection. Reading the whole chart keeps numbers in {16} or [8:1] and notes
    // that are only partly selected unchanged, which the selected text alone cannot tell apart from notes.
    public static string Toggle(string chart, int start, int length)
    {
        Dictionary<int, string> added = new Dictionary<int, string>();
        HashSet<int> mines = new HashSet<int>();
        foreach (Part part in Read(chart))
        {
            if (part.Chars[0] < start || part.Chars[part.Chars.Count - 1] >= start + length) continue;
            List<int> found = part.Chars.Where(i => chart[i] == 'm').ToList();
            List<int> chars = part.Chars.Where(i => chart[i] != 'm').ToList();
            string note = string.Concat(chars.Select(i => chart[i]));
            if (part.Alone && found.Count == 0 && TwoTaps.IsMatch(note))
            {
                // 12m would be one note.
                added[chars[0]] = "m/";
                added[chars[1]] = "m";
                continue;
            }
            if (!(part.SameHead ? SameHeadPath : Note).IsMatch(note)) continue;
            // The parser skips an m before the first note of a beat.
            if (!part.SameHead && chart[part.Chars[0]] == 'm') continue;
            mines.UnionWith(found);
            int slide = note.IndexOfAny(SlideMarks.ToCharArray());
            int bracket = note.LastIndexOf('[');
            int last = chars[(bracket < 0 ? note.Length : bracket) - 1];
            if (slide < 0 ? found.Count == 0 : !found.Any(i => i > chars[slide])) added[last] = "m";
            // ! and ? hide the star, so only the path can be a mine.
            if (slide > 0 && note.IndexOfAny(new[] { '!', '?' }) < 0 && !found.Any(i => i < chars[slide])) added[chars[slide - 1]] = "m";
        }
        StringBuilder result = new StringBuilder();
        for (int i = start; i < start + length; i++)
        {
            if (added.Count > 0 || !mines.Contains(i)) result.Append(chart[i]);
            string mark;
            if (added.TryGetValue(i, out mark)) result.Append(mark);
        }
        return result.ToString();
    }
}
