// SPDX-License-Identifier: GPL-3.0-or-later
// What the player touches in a chart, and which mines that sets off. The editor and the viewer both use this file, so
// Mine Check, the sensors and the picture always agree. Slides use the closest sensor, like AstroDX. Mines press none.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

public sealed class MajdataAutoplay
{
    public sealed class Press
    {
        public int Sensor;
        // In seconds. Early is when the player can let go at the earliest, and Left when they do to avoid a mine.
        public double From, To, Early, Left;
        public string Note;
    }

    public sealed class Mine
    {
        public double Time, End;
        // One for each sensor, and for slides also when the star is on it.
        public List<Press> Places = new List<Press>();
        public bool IsPath;
        public string Note;
        public JToken Timing;
        // What sets it off. Empty when the player avoids it.
        public List<Press> Touched = new List<Press>();
        public bool GoesOff { get { return Touched.Count > 0; } }
    }

    // How long a tap or a touch holds its sensor.
    private const double Short = 0.12;
    // A mine counts as touched this long before and after its time.
    private const double Window = 0.05;

    public readonly List<Press> Presses = new List<Press>();
    public readonly List<Mine> Mines = new List<Mine>();

    // The chart as the editor writes it for the viewer.
    public MajdataAutoplay(JToken chart)
    {
        foreach (JToken timing in chart["timingList"])
            foreach (JToken note in timing["noteList"])
            {
                // The same order as SimaiNoteType: tap, slide, hold, touch, touch hold.
                int type = (int)note["noteType"];
                string text = (string)note["noteContent"];
                double time = (double)timing["time"], length = type == 2 || type == 4 ? (double)note["holdTime"] : 0;
                if (type != 1 || !(bool)note["isSlideNoHead"])
                {
                    int sensor = MajdataSlidePath.SensorOf(MajdataSlidePath.PlaceText((char)note["touchArea"], (int)note["startPosition"]));
                    Press press = new Press { Sensor = sensor, From = time, To = time + Math.Max(length, Short), Early = Math.Max(time, time + length - Window), Note = text };
                    if (!(bool)note["isMine"]) Presses.Add(press);
                    else Mines.Add(new Mine { Time = time, End = time + length, Places = { press }, Note = text, Timing = timing });
                }
                if (type != 1) continue;
                double start = (double)note["slideStartTime"], duration = (double)note["slideTime"];
                List<Press> way = new List<Press>();
                try { way = MajdataSlidePath.GetSegments(text, start, duration, (float)timing["currentBpm"]).SelectMany(Way).ToList(); }
                catch (Exception) { } // The viewer does not show a slide with a mistake either.
                foreach (Press press in way) press.Note = text;
                if (!(bool)note["isSlideMine"]) Presses.AddRange(way);
                else Mines.Add(new Mine { Time = start, End = start + duration, Places = way, IsPath = true, Note = text, Timing = timing });
            }
        foreach (Press press in Presses) press.Left = press.To;
        ILookup<int, Press> sensors = Presses.ToLookup(press => press.Sensor);
        foreach (Mine mine in Mines.Where(mine => !mine.IsPath))
            foreach (Press press in sensors[mine.Places[0].Sensor])
                if (press.Early <= mine.Time - Window && press.Left > mine.Time - Window) press.Left = mine.Time - Window;
        foreach (Mine mine in Mines)
        {
            Press[][] touched = mine.Places.Select(place => {
                double from = (mine.IsPath ? place.From : mine.Time) - Window, to = mine.IsPath ? place.To + Window : Math.Max(mine.Time + Window, mine.End - Window);
                return sensors[place.Sensor].Where(press => press.From < to && press.Left > from).ToArray();
            }).ToArray();
            // Only a hand that follows a slide all the way sets it off.
            if (touched.All(presses => presses.Length > 0)) mine.Touched.AddRange(touched.SelectMany(presses => presses).Distinct());
        }
    }

    // The mine of a note in the viewer, which knows its times as float.
    public Mine Find(float time, int sensor, float length)
    {
        return Mines.FirstOrDefault(mine => !mine.IsPath && (float)mine.Time == time && mine.Places[0].Sensor == sensor && Math.Abs(mine.End - mine.Time - length) < 0.001);
    }

    public Mine FindPath(double start, string note) { return Mines.FirstOrDefault(mine => mine.IsPath && mine.Time == start && mine.Note == note); }

    // Whether the player touches each sensor, in the order of MajdataSlidePath.Sensors.
    public bool[] Held(double time, bool avoid)
    {
        bool[] held = new bool[MajdataSlidePath.Sensors.Length];
        foreach (Press press in Presses) held[press.Sensor] |= time >= press.From && time < (avoid ? press.Left : press.To);
        return held;
    }

    // Places on a slide with touch areas at which the closest sensor is looked up.
    private const int Steps = 200;

    // The sensors under Majdata's own slides from button 1, each with the step of 200 at which the star leaves it. They come
    // from the arrows in the viewer, which the editor does not have. The other slides are turned or mirrored ones of these, only 1-7 is not exactly a mirrored 1-3.
    private const string Table =
        "-3 A1:37 D2:76 E2:94 A2:128 E3:146 D3:185 A3:200; -4 A1:36 E2:70 B2:105 B3:141 E4:175 A4:200; -5 A1:36 B1:82 C:134 B5:180 A5:200; -7 A1:38 D1:69 E1:95 A8:124 E8:151 D8:182 A7:200; " +
        "v1 A1:35 B1:78 C:129 B1:172 A1:200; v2 A1:36 B1:82 C:134 B2:180 A2:200; v3 A1:36 B1:82 C:133 B3:179 A3:200; v4 A1:36 B1:82 C:132 B4:178 A4:200; " +
        ">1 A1:7 D2:20 A2:32 D3:45 A3:58 D4:70 A4:83 D5:96 A5:108 D6:121 A6:134 D7:147 A7:159 D8:172 A8:185 D1:197 A1:200; >2 A1:58 D2:172 A2:200; " +
        ">3 A1:27 D2:81 A2:134 D3:187 A3:200; >4 A1:18 D2:53 A2:88 D3:122 A3:157 D4:192 A4:200; >5 A1:14 D2:39 A2:65 D3:91 A3:117 D4:142 A4:168 D5:194 A5:200; " +
        ">6 A1:11 D2:31 A2:52 D3:72 A3:93 D4:113 A4:134 D5:154 A5:175 D6:195 A6:200; " +
        ">7 A1:9 D2:26 A2:43 D3:60 A3:77 D4:94 A4:111 D5:128 A5:145 D6:162 A6:179 D7:196 A7:200; " +
        ">8 A1:8 D2:22 A2:37 D3:51 A3:66 D4:80 A4:95 D5:110 A5:124 D6:139 A6:153 D7:168 A7:182 D8:197 A8:200; " +
        "V35 A1:18 D2:36 E2:44 A2:60 E3:68 D3:86 A3:121 D4:139 E4:147 A4:163 E5:171 D5:189 A5:200; " +
        "V36 A1:16 D2:31 E2:38 A2:52 E3:60 D3:76 A3:110 E4:129 B4:149 B5:169 E6:188 A6:200; " +
        "V37 A1:15 D2:29 E2:36 A2:49 E3:56 D3:71 A3:105 B3:131 C:160 B7:185 A7:200; " +
        "V38 A1:15 D2:31 E2:38 A2:52 E3:60 D3:76 A3:110 E3:129 B2:149 B1:169 E1:188 A8:200; " +
        "p1 A1:20 E1:38 B8:58 B7:76 B6:95 B5:113 B4:132 B3:150 B2:170 E2:188 A1:200; p2 A1:22 E1:42 B8:63 B7:84 B6:104 B5:124 B4:145 B3:166 E3:187 A2:200; " +
        "p3 A1:24 E1:47 B8:70 B7:93 B6:115 B5:138 B4:162 E4:185 A3:200; p4 A1:27 E1:52 B8:79 B7:104 B6:130 B5:157 E5:182 A4:200; " +
        "p5 A1:31 E1:60 B8:90 B7:119 B6:149 E6:179 A5:200; p6 A1:15 E1:30 B8:45 B7:60 B6:74 B5:89 B4:104 B3:118 B2:133 B1:147 B8:162 B7:177 E7:192 A6:200; " +
        "p7 A1:17 E1:32 B8:49 B7:65 B6:80 B5:96 B4:112 B3:127 B2:143 B1:159 B8:175 E8:191 A7:200; " +
        "p8 A1:18 E1:35 B8:53 B7:70 B6:87 B5:104 B4:121 B3:138 B2:155 B1:173 E1:190 A8:200; " +
        "pp1 A1:20 B1:45 C:73 B4:93 E4:110 D4:113 A3:135 D3:156 A2:176 D2:196 A1:200; pp2 A1:25 B1:56 C:92 B4:117 E4:138 D4:142 A3:168 D3:195 A2:200; " +
        "pp3 A1:31 B1:71 C:117 B4:149 E4:175 D4:181 A3:200; " +
        "pp4 A1:14 B1:32 C:52 B4:67 E4:79 D4:81 A3:96 D3:111 A2:126 D2:127 E2:140 B1:154 C:174 B4:192 A4:200; " +
        "pp5 A1:14 B1:32 C:53 B4:67 E4:79 D4:81 A3:96 D3:111 A2:127 E2:140 B1:154 C:174 B5:192 A5:200; " +
        "pp6 A1:15 B1:33 C:54 B4:68 E4:81 D4:83 A3:98 D3:114 A2:129 D2:130 E2:143 B1:158 C:170 B7:177 B6:190 E7:191 A6:200; " +
        "pp7 A1:15 B1:34 C:56 B4:71 E4:84 D4:86 A3:102 D3:118 A2:135 E2:149 B1:163 B8:177 E8:190 A7:200; " +
        "pp8 A1:17 B1:38 C:63 B4:80 E4:95 D4:97 A3:115 D3:133 A2:151 D2:152 E2:168 B1:175 E1:186 D1:195 A8:200; " +
        "s5 A1:22 E1:42 B8:63 B7:86 C:118 B3:141 B4:162 E5:183 A5:200";
    private static readonly Dictionary<string, string[]> Ways = Table.Split(';').Select(way => way.Trim().Split(' ')).ToDictionary(way => way[0], way => way.Skip(1).ToArray());

    public static IEnumerable<Press> Way(MajdataSlidePath.Segment part)
    {
        if (part.Shape == "w") return new[] { 3, 4, 5 }.SelectMany(end => Follow(part, Line(Corner(part.Position), Corner(part.Position + end))));
        if (!part.Touches) return Known(part);
        List<double[]> points = new List<double[]> { Corner(part.From) };
        points.AddRange(MajdataSlidePath.Arrows(part.From, part.Shape, part.Via, part.To).Select(arrow => new double[] { arrow.X, arrow.Y }));
        return Follow(part, points);
    }

    private static List<double[]> Line(double[] from, double[] to) { return new List<double[]> { from, to }; }

    private static double[] Corner(string place) { return MajdataSlidePath.Position(place).Select(at => (double)at).ToArray(); }

    private static double[] Corner(int button) { return Corner(((button - 1) % 8 + 1).ToString()); }

    private static Press Station(MajdataSlidePath.Segment part, int sensor, int from, int to)
    {
        Press press = new Press { Sensor = sensor, From = part.Time + part.Duration * from / Steps, To = part.Time + part.Duration * to / Steps };
        // A slide has to go all the way.
        press.Early = press.To;
        return press;
    }

    // The star goes from point to point, each in the same time.
    private static IEnumerable<Press> Follow(MajdataSlidePath.Segment part, List<double[]> way)
    {
        int last = -1, since = 0;
        for (int i = 0; i <= Steps; i++)
        {
            double place = (way.Count - 1) * i / (double)Steps;
            int from = Math.Min((int)place, way.Count - 2);
            double share = place - from;
            int sensor = MajdataSlidePath.Closest(way[from][0] + (way[from + 1][0] - way[from][0]) * share, way[from][1] + (way[from + 1][1] - way[from][1]) * share);
            if (i > 0 && (sensor != last || i == Steps))
            {
                yield return Station(part, last, since, i);
                since = i;
            }
            last = sensor;
        }
    }

    private static int Around(int number) { return (number + 15) % 8 + 1; }

    private static IEnumerable<Press> Known(MajdataSlidePath.Segment part)
    {
        int turn = part.Position - 1, end = Around(int.Parse(part.To) - turn), via = part.Via == "" ? 0 : Around(int.Parse(part.Via) - turn);
        string shape = part.Shape;
        // In the lower half > and < go the other way, and ^ takes the shorter one.
        if ((shape == ">" || shape == "<") && turn > 1 && turn < 6) shape = shape == ">" ? "<" : ">";
        if (shape == "^") shape = end < 5 ? ">" : "<";
        bool mirror = shape == "<" || shape == "q" || shape == "qq" || shape == "z" || via == 7 || shape == "-" && end == 6 || shape == "v" && end > 5;
        if (mirror)
        {
            end = Around(2 - end);
            shape = shape == "<" ? ">" : shape == "z" ? "s" : shape.Replace('q', 'p');
        }
        int since = 0;
        foreach (string station in Ways[shape + (via > 0 ? "3" : "") + end])
        {
            string[] parts = station.Split(':');
            int number = parts[0] == "C" ? 0 : parts[0][1] - '0', leaves = int.Parse(parts[1]);
            // D1 and E1 are between the buttons 8 and 1.
            if (mirror) number = (parts[0][0] >= 'D' ? 3 : 2) - number;
            yield return Station(part, MajdataSlidePath.SensorOf(parts[0] == "C" ? "C" : parts[0][0] + Around(number + turn).ToString()), since, leaves);
            since = leaves;
        }
    }
}
