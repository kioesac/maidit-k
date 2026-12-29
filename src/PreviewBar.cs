// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Drawing;

public static class MajdataPreviewBar
{
    public static Color WaveColor() { return Color.FromArgb(82, 136, 136, 136); }

    // The wave has up to 20 times more points than the bar has pixels. The first, lowest, highest and last point of
    // each pixel column draw the same picture in a third of the time.
    public static PointF[] Thin(PointF[] points)
    {
        List<PointF> kept = new List<PointF>();
        for (int first = 0, next; first < points.Length; first = next)
        {
            float column = MathF.Floor(points[first].X + 0.5f);
            int low = first, high = first;
            for (next = first; next < points.Length && MathF.Floor(points[next].X + 0.5f) == column; next++)
            {
                if (points[next].Y < points[low].Y) low = next;
                if (points[next].Y > points[high].Y) high = next;
            }
            int[] order = { first, Math.Min(low, high), Math.Max(low, high), next - 1 };
            for (int i = 0; i < 4; i++) if (i == 0 || order[i] > order[i - 1]) kept.Add(points[order[i]]);
        }
        return kept.ToArray();
    }

    // How far a mark is from the middle of the bar. The bar skips marks that are further away than its half width.
    // The shorter way back leaves room for marks that reach into the bar from the left.
    public static double Away(double time, double now)
    {
        return time >= now ? time - now : (now - time) * 0.9;
    }

    private static readonly Dictionary<(string, float), double> Lengths = new Dictionary<(string, float), double>();

    // The same for notes, whose holds, slides and fireworks can still be visible long after their start.
    public static double AwayNotes(double time, double now, string content, float bpm, object timing)
    {
        if (time >= now) return time - now;
        double length;
        // Every step of the cursor makes new timing objects, so the length is remembered by text.
        if (!Lengths.TryGetValue((content, bpm), out length)) Lengths[(content, bpm)] = length = Length(timing, time);
        double end = time + length;
        // Holds without a length, such as [0:1], are endless or not a number. The bar draws both.
        return end < now ? (now - end) * 0.9 : 0;
    }

    private static double Length(object timing, double time)
    {
        double length = 0;
        foreach (object note in (System.Collections.IEnumerable)timing.GetType().GetMethod("getNotes").Invoke(timing, null))
        {
            Func<string, object> get = name => note.GetType().GetField(name).GetValue(note);
            double own = (double)get("holdTime");
            // The same order as SimaiNoteType: 1 is a slide.
            if ((int)get("noteType") == 1) own = (double)get("slideStartTime") - time + (double)get("slideTime");
            if ((bool)get("isHanabi")) own += 1;
            length = Math.Max(length, own);
        }
        return length;
    }

    public static void DrawSlide(Graphics graphics, Pen pen, float x1, float y1, float x2, float y2, string content, double startTime, double totalDuration, float bpm, double secondsPerSample, int firstSample, float pixelsPerSample)
    {
        List<MajdataSlidePath.Segment> segments = MajdataSlidePath.GetSegments(content, startTime, totalDuration, bpm);
        if (segments.Count <= 1 || secondsPerSample <= 0 || !double.IsFinite(secondsPerSample))
        {
            graphics.DrawLine(pen, x1, y1, x2, y2);
            return;
        }
        foreach (MajdataSlidePath.Segment segment in segments)
        {
            float left = (float)(segment.Time / secondsPerSample - firstSample) * pixelsPerSample;
            float right = (float)(segment.Duration / secondsPerSample) * pixelsPerSample + left;
            float row = segment.Position * 6.875f + 8f;
            graphics.DrawLine(pen, left, row, right, row);
        }
    }
}
