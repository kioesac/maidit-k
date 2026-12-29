// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Drawing;

public static class MajdataPreviewBar
{
    public static Color WaveColor() { return Color.FromArgb(82, 136, 136, 136); }

    // The same picture as one line through all points, which have up to 20 on every pixel. A line of that length takes
    // most of the time of the whole bar, so this only fills each pixel column from its lowest to its highest place.
    public static void DrawWave(Graphics graphics, Pen pen, PointF[] points)
    {
        if (points.Length < 2) return;
        // Zoomed in, the points are apart and the line gets wider than a pixel.
        if (pen.Width > 1)
        {
            graphics.DrawLines(pen, points);
            return;
        }
        List<Rectangle> columns = new List<Rectangle>();
        int column = Pixel(points[0].X);
        float low = points[0].Y, high = low;
        for (int i = 1; i < points.Length; i++)
        {
            PointF from = points[i - 1], to = points[i];
            for (int last = Pixel(to.X); column < last; column++)
            {
                float edge = from.Y + (to.Y - from.Y) * (column + 0.5f - from.X) / (to.X - from.X);
                columns.Add(Column(column, Math.Min(low, edge), Math.Max(high, edge)));
                low = high = edge;
            }
            low = Math.Min(low, to.Y);
            high = Math.Max(high, to.Y);
        }
        columns.Add(Column(column, low, high));
        using (SolidBrush brush = new SolidBrush(pen.Color)) graphics.FillRectangles(brush, columns.ToArray());
    }

    private static int Pixel(float place) { return (int)MathF.Floor(place + 0.5f); }

    private static Rectangle Column(int x, float low, float high) { return new Rectangle(x, Pixel(low), 1, Pixel(high) - Pixel(low) + 1); }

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
