// SPDX-License-Identifier: GPL-3.0-or-later
// Mines in the viewer's autoplay: what becomes of them, how they count, and how they leave the picture.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

public static class ViewerAutoplay
{
    // One note in the counts of the viewer. A slide with a start is two.
    private sealed class Hit
    {
        public double Start;
        public float Time;
        public int Kind;
        public MajdataAutoplay.Mine Mine;
        public bool IsMiss { get { return IsHit(Mine); } }
    }

    public const int Tap = 0, Hold = 1, Slide = 2, Touch = 3, Break = 4;

    // The chart of the last request.
    public static MajdataAutoplay Plan { get; private set; }
    // The setting. Without it, mines are hit like other notes.
    public static bool Avoids;

    private static readonly List<Hit> Hits = new List<Hit>();
    private static readonly int[] MineSums = new int[5], MineCounts = new int[5];
    // The notes up to the last miss, which the combo leaves out.
    private static int Lost;
    // A play in the middle counts everything before this time as hit.
    private static double PlayedFrom;

    public static void Read(JObject chart)
    {
        Plan = new MajdataAutoplay(chart);
        Hits.Clear();
    }

    public static void Add(double start, float time, int kind, MajdataAutoplay.Mine mine) { Hits.Add(new Hit { Start = start, Time = time, Kind = kind, Mine = mine }); }

    // Whether the player sets off this mine although it should not.
    public static bool IsHit(MajdataAutoplay.Mine mine) { return Avoids && mine != null && mine.GoesOff; }

    private static void Count(ObjectCounter counter, Func<Hit, bool> passed)
    {
        int[] sums = new int[5], counts = new int[5];
        Array.Clear(MineSums, 0, 5);
        Array.Clear(MineCounts, 0, 5);
        float missed = float.MinValue;
        foreach (Hit hit in Hits)
        {
            sums[hit.Kind]++;
            if (hit.Mine != null) MineSums[hit.Kind]++;
            if (!passed(hit)) continue;
            if (hit.IsMiss) missed = Mathf.Max(missed, hit.Time);
            else
            {
                counts[hit.Kind]++;
                if (hit.Mine != null) MineCounts[hit.Kind]++;
            }
        }
        Lost = Hits.Count(hit => !hit.IsMiss && passed(hit) && hit.Time <= missed);
        counter.tapSum = sums[Tap];
        counter.holdSum = sums[Hold];
        counter.slideSum = sums[Slide];
        counter.touchSum = sums[Touch];
        counter.breakSum = sums[Break];
        counter.tapCount = counts[Tap];
        counter.holdCount = counts[Hold];
        counter.slideCount = counts[Slide];
        counter.touchCount = counts[Touch];
        counter.breakCount = counts[Break];
    }

    public static void CountAt(ObjectCounter counter, float time) { Count(counter, hit => time > hit.Time); }

    // Called when the viewer has loaded the notes from this time on.
    public static void Started(float from)
    {
        PlayedFrom = from;
        if (Hits.Count > 0) Count(GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>(), hit => hit.Start < from);
    }

    // One mine of a play has ended.
    public static void Passed(int kind) { MineCounts[kind]++; }

    // The notes before a part of a song all end in one picture, in any order, so only the last miss counts.
    public static void Missed(float time) { Lost = Math.Max(Lost, Hits.Count(hit => !hit.IsMiss && (hit.Time <= time + 0.001f || hit.Start < PlayedFrom))); }

    public static int Combo(int hits) { return Math.Max(0, hits - Lost); }

    private static readonly FieldInfo List = typeof(ObjectCounter).GetField("table", BindingFlags.Instance | BindingFlags.NonPublic);

    // The list of counts next to the circle. Mines have their own line.
    public static string Table(string text, ObjectCounter counter)
    {
        if (MineSums.Sum() == 0) return text;
        // The box of the list only has room for six lines.
        ((Text)List.GetValue(counter)).verticalOverflow = VerticalWrapMode.Overflow;
        int[] counts = { counter.tapCount, counter.holdCount, counter.slideCount, counter.touchCount, counter.breakCount };
        int[] sums = { counter.tapSum, counter.holdSum, counter.slideSum, counter.touchSum, counter.breakSum };
        string[] names = { "TAP", "HOD", "SLD", "TOH", "BRK" };
        return string.Join("\n", names.Select((name, i) => name + ": " + (counts[i] - MineCounts[i]) + " / " + (sums[i] - MineSums[i])))
            + "\nMIN: " + MineCounts.Sum() + " / " + MineSums.Sum() + "\nALL: " + counts.Sum() + " / " + sums.Sum();
    }

    // After a miss there is no ALL PERFECT.
    public static bool AnyMiss() { return Hits.Any(hit => hit.IsMiss); }
}

// Fades a picture out and then removes it. It follows the clock of the chart, so an exported video shows it too.
public sealed class ViewerFade : MonoBehaviour
{
    private AudioTimeProvider clock;
    private float from, length;
    private SpriteRenderer[] parts;
    private float[] shades;

    public static void Add(GameObject target, float wait = 0, float length = 0.15f)
    {
        ViewerFade fade = target.AddComponent<ViewerFade>();
        fade.clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        fade.from = fade.clock.AudioTime + wait;
        fade.length = length;
        fade.parts = target.GetComponentsInChildren<SpriteRenderer>();
        fade.shades = fade.parts.Select(part => part.color.a).ToArray();
    }

    private void LateUpdate()
    {
        float gone = (clock.AudioTime - from) / length;
        if (gone >= 1) Destroy(gameObject);
        for (int i = 0; i < parts.Length; i++)
        {
            Color color = parts[i].color;
            color.a = shades[i] * (1 - Mathf.Clamp01(gone));
            parts[i].color = color;
        }
    }
}
