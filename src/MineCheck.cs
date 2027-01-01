// SPDX-License-Identifier: GPL-3.0-or-later
// Mines in the editor's checks: the list of mines the player touches, and the impossible note check without mines.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using Newtonsoft.Json.Linq;

public static class MajdataMineCheck
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static T Get<T>(object target, string name) { return (T)target.GetType().GetField(name, Any).GetValue(target); }
    private static void Set(object target, string name, object value) { target.GetType().GetField(name, Any).SetValue(target, value); }

    // The chart that the editor has read last.
    public static MajdataAutoplay Plan(Window editor)
    {
        Type process = editor.GetType().Assembly.GetType("MajdataEdit.SimaiProcess");
        object timings = ((IEnumerable)process.GetField("notelist", Any).GetValue(null)).Cast<object>().Select(timing => new {
            time = Get<double>(timing, "time"), currentBpm = Get<float>(timing, "currentBpm"), rawTextPositionX = Get<int>(timing, "rawTextPositionX"),
            rawTextPositionY = Get<int>(timing, "rawTextPositionY"), noteList = timing.GetType().GetMethod("getNotes").Invoke(timing, null) }).ToArray();
        return new MajdataAutoplay(JObject.FromObject(new { timingList = timings }));
    }

    // Whether the sound for ALL PERFECT plays at the end. It does not after a mine that goes off.
    public static bool AllPerfect(bool plays, Window editor)
    {
        return plays && !(Get<bool>(Get<object>(editor, "editorSetting"), "avoidMines") && Plan(editor).Mines.Any(mine => mine.GoesOff));
    }

    // What stands before the notes of a group: speeds, beats and comments.
    private static readonly Regex Before = new Regex(@"\G(\s|\([^)]*\)|\{[^}]*\}|<HS\*[^>]*>|\|\|[^\n]*)*");

    public static List<MajdataSyntaxWindow.Row> Rows(string chart, MajdataAutoplay plan)
    {
        string[] lines = chart.Split('\n');
        return plan.Mines.Where(mine => mine.GoesOff).OrderBy(mine => mine.Time).Select(mine => {
            int line = (int)mine.Timing["rawTextPositionY"];
            // The position is right after the comma that ends the group.
            int end = Math.Clamp(lines.Take(line).Sum(text => text.Length + 1) + (int)mine.Timing["rawTextPositionX"] - 1, 0, chart.Length);
            int start = end == 0 ? 0 : chart.LastIndexOf(',', end - 1) + 1;
            start = Math.Min(start + Before.Match(chart, start).Length, end);
            string by = string.Join(", ", mine.Touched.Select(press => press.Note).Distinct());
            TimeSpan time = TimeSpan.FromSeconds(Math.Max(mine.Time, 0));
            return new MajdataSyntaxWindow.Row { Start = start, Length = end - start,
                Text = string.Format(MajdataText.Get("MineTouched"), line + 1, (int)time.TotalMinutes + time.ToString(@"\:ss\.ff"), mine.Note, by) };
        }).ToList();
    }

    // Marks a slide whose start is a mine. It cannot be seen in a message.
    private const string Mark = "\u200B";

    // The notes of one group that the player has to hit, for the impossible note check.
    public static object WithoutMines(object group)
    {
        object[] all = ((IList)group).Cast<object>().ToArray();
        IList notes = (IList)Activator.CreateInstance(group.GetType());
        foreach (object note in all)
        {
            // The same order as SimaiNoteType: tap, slide, hold, touch, touch hold.
            bool isSlide = Convert.ToInt32(Get<object>(note, "noteType")) == 1, noHead = isSlide && Get<bool>(note, "isSlideNoHead");
            // The second slide of 1m-3*-5 has no start of its own.
            bool mineHead = Get<bool>(note, "isMine") || noHead && all.Any(other => Get<bool>(other, "isMine") && Convert.ToInt32(Get<object>(other, "noteType")) == 1
                && !Get<bool>(other, "isSlideNoHead") && Get<int>(other, "startPosition") == Get<int>(note, "startPosition"));
            if (isSlide && Get<bool>(note, "isSlideMine"))
            {
                if (mineHead || noHead) continue;
                Set(note, "noteType", Enum.ToObject(Get<object>(note, "noteType").GetType(), 0));
            }
            else if (mineHead)
            {
                if (!isSlide) continue;
                Set(note, "noteContent", Mark + Get<string>(note, "noteContent"));
            }
            notes.Add(note);
        }
        return notes;
    }

    // The check sorts all touches before it compares them. The starts of marked slides leave here.
    public static void Sort(object list, object order)
    {
        IList touches = (IList)list;
        for (int i = touches.Count - 1; i >= 0; i--)
        {
            string note = Get<string>(touches[i], "noteContent");
            if (note == null || !note.StartsWith(Mark, StringComparison.Ordinal)) continue;
            // Both checks number a start in their own way.
            if (Get<int>(touches[i], "ntype") == (touches[i].GetType().GetField("startTime", Any) != null ? 1 : 0)) touches.RemoveAt(i);
            else Set(touches[i], "noteContent", note.Substring(Mark.Length));
        }
        list.GetType().GetMethod("Sort", new[] { order.GetType() }).Invoke(list, new[] { order });
    }
}
