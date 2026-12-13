// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text.RegularExpressions;

public static class MajdataPreviewBar
{
    public sealed class Segment
    {
        public int Position;
        public double Time;
        public double Duration;
    }

    private static readonly Regex Parts = new Regex(@"(?:(?<shape>V)(?<via>[1-8])|(?<shape>pp|qq|[-^v<>pqszw]))(?<end>[1-8])(?:\[(?<duration>[^\[\]]+)\])?", RegexOptions.Compiled);
    // The supplied viewer divides a shared duration by prefab child counts, including the judgment child.
    private static readonly int[] Lines = { 0, 0, 14, 19, 20, 19, 14, 0 };
    private static readonly int[] Circles = { 64, 8, 16, 24, 32, 40, 48, 56 };
    private static readonly int[] Loops = { 34, 31, 28, 25, 22, 43, 40, 37 };
    private static readonly int[] DoubleLoops = { 36, 29, 23, 50, 50, 49, 47, 42 };
    private static readonly int[] Corners = { 0, 33, 35, 33, 29, 0, 0, 0 };

    public static Color WaveColor() { return Color.FromArgb(82, 136, 136, 136); }

    private static int Weight(int start, string shape, int via, int end)
    {
        int relative = (end - start + 8) % 8;
        int mirrored = (8 - relative) % 8;
        bool upper = start <= 2 || start >= 7;
        switch (shape)
        {
            case "-": return Lines[relative];
            case "^": return relative == 0 || relative == 4 ? 0 : Circles[Math.Min(relative, mirrored)];
            case ">": return Circles[upper ? relative : mirrored];
            case "<": return Circles[upper ? mirrored : relative];
            case "v": return relative == 4 ? 0 : relative == 0 ? 21 : 20;
            case "p": return Loops[relative];
            case "q": return Loops[mirrored];
            case "pp": return DoubleLoops[relative];
            case "qq": return DoubleLoops[mirrored];
            case "s": case "z": return relative == 4 ? 31 : 0;
            case "w": return relative == 4 ? 12 : 0;
            case "V":
                int corner = (via - start + 8) % 8;
                return corner == 6 ? Corners[relative] : corner == 2 ? Corners[mirrored] : 0;
            default: return 0;
        }
    }

    private static bool TryDuration(string text, double bpm, out double duration)
    {
        duration = 0;
        string[] hashes = text.Split('#');
        if (hashes.Length == 3) return double.TryParse(hashes[2], out duration) && double.IsFinite(duration) && duration >= 0;
        if (hashes.Length > 3) return false;
        if (hashes.Length == 2)
        {
            text = hashes[1];
            if (!text.Contains(':')) return double.TryParse(text, out duration) && double.IsFinite(duration) && duration >= 0;
            if (!double.TryParse(hashes[0], out bpm)) return false;
        }
        string[] beats = text.Split(':');
        double divisor, count;
        if (beats.Length != 2 || !double.TryParse(beats[0], out divisor) || !double.TryParse(beats[1], out count) || divisor <= 0 || bpm <= 0) return false;
        duration = 60 / bpm * 4 / divisor * count;
        return double.IsFinite(duration) && duration >= 0;
    }

    public static List<Segment> GetSegments(string content, double startTime, double totalDuration, float bpm)
    {
        List<Segment> result = new List<Segment>();
        if (string.IsNullOrEmpty(content) || content[0] < '1' || content[0] > '8' || !double.IsFinite(startTime) || !double.IsFinite(totalDuration) || totalDuration < 0) return result;
        MatchCollection matches = Parts.Matches(content, 1);
        List<int> weights = new List<int>();
        int position = content[0] - '0', cursor = 1, totalWeight = 0, durations = 0;
        foreach (Match match in matches)
        {
            if (match.Index != cursor) return new List<Segment>();
            int end = match.Groups["end"].Value[0] - '0';
            int via = match.Groups["via"].Success ? match.Groups["via"].Value[0] - '0' : 0;
            int weight = Weight(position, match.Groups["shape"].Value, via, end);
            if (weight == 0) return new List<Segment>();
            double duration = 0;
            if (match.Groups["duration"].Success)
            {
                if (!TryDuration(match.Groups["duration"].Value, bpm, out duration)) return new List<Segment>();
                durations++;
            }
            result.Add(new Segment { Position = position, Duration = duration });
            weights.Add(weight);
            totalWeight += weight;
            position = end;
            cursor = match.Index + match.Length;
        }
        if (cursor != content.Length || result.Count == 0) return new List<Segment>();
        if (durations != result.Count && (durations != 1 || !matches[matches.Count - 1].Groups["duration"].Success)) return new List<Segment>();
        int passedWeight = 0;
        double passedTime = 0;
        for (int i = 0; i < result.Count; i++)
        {
            Segment segment = result[i];
            if (durations == result.Count)
            {
                segment.Time = startTime + passedTime;
                passedTime += segment.Duration;
            }
            else
            {
                segment.Time = startTime + (double)passedWeight / totalWeight * totalDuration;
                segment.Duration = (double)weights[i] / totalWeight * totalDuration;
                passedWeight += weights[i];
            }
        }
        return result;
    }

    public static void DrawSlide(Graphics graphics, Pen pen, float x1, float y1, float x2, float y2, string content, double startTime, double totalDuration, float bpm, double secondsPerSample, int firstSample, float pixelsPerSample)
    {
        List<Segment> segments = GetSegments(content, startTime, totalDuration, bpm);
        if (segments.Count <= 1 || secondsPerSample <= 0 || !double.IsFinite(secondsPerSample))
        {
            graphics.DrawLine(pen, x1, y1, x2, y2);
            return;
        }
        foreach (Segment segment in segments)
        {
            float left = (float)(segment.Time / secondsPerSample - firstSample) * pixelsPerSample;
            float right = (float)(segment.Duration / secondsPerSample) * pixelsPerSample + left;
            float row = segment.Position * 6.875f + 8f;
            graphics.DrawLine(pen, left, row, right, row);
        }
    }
}
