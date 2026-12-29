// SPDX-License-Identifier: GPL-3.0-or-later
// The text of a slide and the way it takes. The editor and the viewer both use this file, so the waveform bar, the
// syntax check and the picture always agree. Slides that touch a sensor area follow the rules of AstroDX.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class MajdataSlidePath
{
    // One shape of a slide. Places are a button such as "5", or a touch area such as "B5" or "C".
    public sealed class Segment
    {
        public string From, Shape, Via, To;
        public double Time;
        public double Duration;
        // The number of the start, which is also its row on the waveform bar. The app keeps C on 8.
        public int Position;
        public bool Touches { get { return IsArea(From) || IsArea(Via) || IsArea(To); } }
    }

    public struct Arrow
    {
        public float X, Y, Angle; // degrees, 0 is to the right and 90 is up
        public string Sensor;
    }

    public const string Place = "(?:[ABDE]?[1-8]|C[12]?)";
    // The shapes that can use a touch area.
    public const string TouchShapes = "-vV<>^";

    private static readonly Regex Start = new Regex("^" + Place, RegexOptions.Compiled);
    private static readonly Regex Parts = new Regex("(?:(?<shape>V)(?<via>" + Place + ")|(?<shape>pp|qq|[-^v<>pqszw]))(?<end>" + Place + @")(?:\[(?<duration>[^\[\]]+)\])?", RegexOptions.Compiled);
    // The supplied viewer divides a shared duration by prefab child counts, including the judgment child.
    private static readonly int[] Lines = { 0, 0, 14, 19, 20, 19, 14, 0 };
    private static readonly int[] Circles = { 64, 8, 16, 24, 32, 40, 48, 56 };
    private static readonly int[] Loops = { 34, 31, 28, 25, 22, 43, 40, 37 };
    private static readonly int[] DoubleLoops = { 36, 29, 23, 50, 50, 49, 47, 42 };
    private static readonly int[] Angles = { 0, 33, 35, 33, 29, 0, 0, 0 };
    // The arrows of Majdata's own straight slides are this far apart.
    private const double Gap = 0.4716;

    public static bool IsArea(string place) { return !string.IsNullOrEmpty(place) && place[0] >= 'A'; }

    private static int Number(string place) { return place == "C" ? 8 : place[place.Length - 1] - '0'; }

    // C1 and C2 are both the middle.
    private static string Named(string place) { return place.StartsWith("C") ? "C" : place; }

    private static int Weight(string from, string shape, string via, string to)
    {
        if (IsArea(from) || IsArea(via) || IsArea(to))
        {
            List<Arrow> arrows = Arrows(from, shape, via, to);
            return arrows == null ? 0 : arrows.Count + 1;
        }
        int start = Number(from), end = Number(to);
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
                int corner = (Number(via) - start + 8) % 8;
                return corner == 6 ? Angles[relative] : corner == 2 ? Angles[mirrored] : 0;
            default: return 0;
        }
    }

    private static bool Seconds(string text, out double number)
    {
        return double.TryParse(text, out number) && !double.IsNaN(number) && !double.IsInfinity(number) && number >= 0;
    }

    private static bool TryDuration(string text, double bpm, out double duration)
    {
        duration = 0;
        string[] hashes = text.Split('#');
        if (hashes.Length == 3) return Seconds(hashes[2], out duration);
        if (hashes.Length > 3) return false;
        if (hashes.Length == 2)
        {
            text = hashes[1];
            if (text.IndexOf(':') < 0) return Seconds(text, out duration);
            if (!double.TryParse(hashes[0], out bpm)) return false;
        }
        string[] beats = text.Split(':');
        double divisor, count;
        if (beats.Length != 2 || !double.TryParse(beats[0], out divisor) || !double.TryParse(beats[1], out count) || divisor <= 0 || bpm <= 0) return false;
        duration = 60 / bpm * 4 / divisor * count;
        return !double.IsNaN(duration) && !double.IsInfinity(duration) && duration >= 0;
    }

    // The shapes of a slide and when each one runs. Empty when the text cannot be drawn.
    public static List<Segment> GetSegments(string content, double startTime, double totalDuration, float bpm)
    {
        List<Segment> result = new List<Segment>();
        Match start = Start.Match(content ?? "");
        if (!start.Success || double.IsNaN(startTime + totalDuration) || double.IsInfinity(startTime + totalDuration) || totalDuration < 0) return result;
        MatchCollection matches = Parts.Matches(content, start.Length);
        List<int> weights = new List<int>();
        string place = Named(start.Value);
        int cursor = start.Length, totalWeight = 0, durations = 0;
        foreach (Match match in matches)
        {
            if (match.Index != cursor) return new List<Segment>();
            Segment segment = new Segment { Position = Number(place), From = place, Shape = match.Groups["shape"].Value, Via = Named(match.Groups["via"].Value), To = Named(match.Groups["end"].Value) };
            int weight = Weight(segment.From, segment.Shape, segment.Via, segment.To);
            if (weight == 0) return new List<Segment>();
            if (match.Groups["duration"].Success)
            {
                if (!TryDuration(match.Groups["duration"].Value, bpm, out segment.Duration)) return new List<Segment>();
                durations++;
            }
            result.Add(segment);
            weights.Add(weight);
            totalWeight += weight;
            place = segment.To;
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

    // In degrees, counted like the angle of an arrow.
    private static double Turn(string place)
    {
        return 67.5 - 45 * (Number(place) - 1) + (place[0] == 'D' || place[0] == 'E' ? 22.5 : 0);
    }

    // From the middle, as the viewer places its touch notes.
    private static double Radius(string place)
    {
        switch (place[0])
        {
            case 'A': case 'D': return 4.1;
            case 'B': return 2.3;
            case 'C': return 0;
            case 'E': return 3;
            default: return 4.8;
        }
    }

    private static double[] At(double turn, double radius) { return new[] { radius * Math.Cos(turn * Math.PI / 180), radius * Math.Sin(turn * Math.PI / 180) }; }

    public static float[] Position(string place)
    {
        double[] at = At(place == "C" ? 0 : Turn(place), Radius(place));
        return new[] { (float)at[0], (float)at[1] };
    }

    private static double Distance(double[] a, double[] b) { return Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1])); }

    // Whether > or < turns clockwise depends on the half in which it starts, as on buttons.
    private static bool Upper(int number) { return number <= 2 || number >= 7; }

    public static readonly string[] Sensors = "ABDE".SelectMany(area => Enumerable.Range(1, 8).Select(number => area + number.ToString())).Concat(new[] { "C" }).ToArray();
    private static readonly double[][] Middles = Sensors.Select(sensor => At(sensor == "C" ? 0 : Turn(sensor), Radius(sensor))).ToArray();

    // The number of the sensor in Sensors.
    public static int Closest(params double[] at)
    {
        int sensor = 0;
        for (int k = 1; k < Middles.Length; k++) if (Distance(Middles[k], at) < Distance(Middles[sensor], at)) sensor = k;
        return sensor;
    }

    // Button 1 is over sensor A1.
    public static int SensorOf(string place) { return Array.IndexOf(Sensors, IsArea(place) ? place : "A" + place); }

    // The corners of one shape with a touch area. Null when the shape cannot use one, or its points are too close.
    private static List<double[]> Corners(string from, string shape, string via, string to)
    {
        if (TouchShapes.IndexOf(shape, StringComparison.Ordinal) < 0) return null;
        // Bends and circles need a direction, which the middle does not have.
        if (shape != "-" && shape != "V" && (from == "C" || to == "C")) return null;
        List<double[]> corners = new List<double[]> { At(Turn(from), Radius(from)), At(Turn(to), Radius(to)) };
        if (shape == "v") corners.Insert(1, new double[] { 0, 0 });
        if (shape == "V") corners.Insert(1, At(Turn(via), Radius(via)));
        if ("<>^".IndexOf(shape, StringComparison.Ordinal) >= 0) return corners;
        // Every straight line needs room for an arrow.
        for (int i = 1; i < corners.Count; i++) if (Distance(corners[i - 1], corners[i]) < 1.5 * Gap) return null;
        return corners;
    }

    public static bool CanDraw(string from, string shape, string via, string to) { return Corners(from, shape, via, to) != null; }

    // Its arrows, or null when it cannot be drawn.
    public static List<Arrow> Arrows(string from, string shape, string via, string to)
    {
        List<double[]> points = Corners(from, shape, via, to);
        if (points == null) return null;
        if ("<>^".IndexOf(shape, StringComparison.Ordinal) >= 0)
        {
            int way = Number(to) - Number(from);
            bool clockwise = shape == "^" ? way >= -8 && way < -4 || way >= 0 && way <= 4 : (shape == ">") == Upper(Number(from));
            double span = (((clockwise ? Turn(from) - Turn(to) : Turn(to) - Turn(from)) % 360) + 360) % 360;
            if (span < 0.001) span = 360;
            const int Steps = 200;
            for (int i = 1; i < Steps; i++) points.Insert(i, At(Turn(from) + (clockwise ? -span : span) * i / Steps, Radius(from) + (Radius(to) - Radius(from)) * i / Steps));
        }
        double[] lengths = points.Skip(1).Select((point, i) => Distance(points[i], point)).ToArray();
        double total = lengths.Sum(), step = total / Math.Round(total / Gap), passed = 0;
        int count = (int)Math.Round(total / Gap) - 1;
        List<Arrow> arrows = new List<Arrow>();
        for (int i = 0; i < lengths.Length; i++)
        {
            double[] p = points[i], q = points[i + 1];
            for (; arrows.Count < count && (arrows.Count + 1) * step <= passed + lengths[i] + 1e-9;)
            {
                double share = ((arrows.Count + 1) * step - passed) / lengths[i];
                double[] at = { p[0] + (q[0] - p[0]) * share, p[1] + (q[1] - p[1]) * share };
                arrows.Add(new Arrow { X = (float)at[0], Y = (float)at[1], Angle = (float)(Math.Atan2(q[1] - p[1], q[0] - p[0]) * 180 / Math.PI), Sensor = Sensors[Closest(at)] });
            }
            passed += lengths[i];
        }
        return arrows;
    }

    // How many arrows are gone when the star has reached arrow 0, 1, 2...: all arrows of a sensor go together, as soon
    // as the star leaves it.
    public static List<int> Steps(List<Arrow> arrows)
    {
        List<int> steps = new List<int> { 0 };
        for (int i = 1; i <= arrows.Count; i++) steps.Add(i == arrows.Count || arrows[i].Sensor != arrows[i - 1].Sensor ? i : steps[i - 1]);
        return steps;
    }

    // Corrects < and > after a mirror or a rotation, and keeps C1 and C2. Majdata counts the direction from the
    // place where the shape starts, but its menus only look at the character before it. Both texts have the same length.
    public static string FixMirror(string mirrored, string original, int type)
    {
        // The same order as HandleType: left-right, up-down, half turn, 45 degrees both ways.
        bool turnsBack = type < 2;
        StringBuilder result = new StringBuilder(mirrored);
        int start = -1, place = -1;
        bool inside = false, middle = false;
        for (int i = 0; i < original.Length; i++)
        {
            char c = original[i];
            if (c == '[') inside = true;
            if (c == ']') inside = false;
            if (inside || char.IsWhiteSpace(c)) continue;
            if (middle && c >= '1' && c <= '8') result[i] = c;
            else if (c >= '1' && c <= '8')
            {
                place = i;
                if (start < 0) start = i;
            }
            // The slides after a * start where the first one does.
            else if (c == '*') place = start;
            else if ((c == '<' || c == '>') && place >= 0)
            {
                bool clockwise = (c == '>') == Upper(original[place] - '0');
                result[i] = (clockwise != turnsBack) == Upper(result[place] - '0') ? '>' : '<';
            }
            middle = c == 'C';
        }
        return result.ToString();
    }

    public static string PlaceText(char area, int number) { return area == ' ' ? number.ToString() : area == 'C' ? "C" : area + number.ToString(); }

    // The text of a note's start, for the slides after a *.
    public static string StartText(object note)
    {
        return PlaceText((char)note.GetType().GetField("touchArea").GetValue(note), (int)note.GetType().GetField("startPosition").GetValue(note));
    }
}
