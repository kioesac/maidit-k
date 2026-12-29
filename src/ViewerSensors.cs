// SPDX-License-Identifier: GPL-3.0-or-later
// Which touch sensors a chart needs at every moment, and the picture of them behind the notes. The first part only
// reads the chart, so it does not depend on the picture. Slides use the closest sensor, like AstroDX. Mines use none.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

public sealed class ViewerSensors : MonoBehaviour
{
    private struct Press
    {
        public int Sensor;
        public float From, To;
    }

    // Seconds for which a tap or a touch holds its sensor.
    private const float Short = 0.12f;
    // Places on a slide at which the closest sensor is looked up.
    private const int Steps = 200;

    private static readonly List<Press> Presses = new List<Press>();
    private static string Loaded;

    public static void Load(string path)
    {
        FileInfo file = new FileInfo(path);
        string version = path + "|" + file.LastWriteTimeUtc.Ticks + "|" + file.Length;
        if (Loaded == version) return;
        Presses.Clear();
        JsonDataLoader loader = GameObject.Find("DataLoader").GetComponent<JsonDataLoader>();
        foreach (JToken timing in JObject.Parse(File.ReadAllText(path))["timingList"])
            foreach (JToken note in timing["noteList"])
            {
                // The same order as SimaiNoteType: tap, slide, hold, touch, touch hold.
                int type = (int)note["noteType"];
                bool slide = type == 1;
                float time = (float)timing["time"], length = type == 2 || type == 4 ? (float)note["holdTime"] : 0;
                if (!(bool)note["isMine"] && !(slide && (bool)note["isSlideNoHead"]))
                    Add(MajdataSlidePath.SensorOf(MajdataSlidePath.PlaceText((char)note["touchArea"], (int)note["startPosition"])), time, time + Mathf.Max(length, Short));
                if (!slide || (bool)note["isSlideMine"]) continue;
                try { AddSlide(loader, note, (float)timing["currentBpm"]); }
                catch (Exception) { } // The viewer does not show a slide with a mistake either.
            }
        Loaded = version;
    }

    // Whether each sensor is held, in the order of MajdataSlidePath.Sensors.
    public static bool[] Held(float time)
    {
        bool[] held = new bool[MajdataSlidePath.Sensors.Length];
        foreach (Press press in Presses) held[press.Sensor] |= time >= press.From && time < press.To;
        return held;
    }

    private static void Add(int sensor, float from, float to) { Presses.Add(new Press { Sensor = sensor, From = from, To = to }); }

    private static void AddSlide(JsonDataLoader loader, JToken note, float bpm)
    {
        foreach (MajdataSlidePath.Segment part in MajdataSlidePath.GetSegments((string)note["noteContent"], (double)note["slideStartTime"], (double)note["slideTime"], bpm))
        {
            if (part.Shape == "w") for (int end = 3; end <= 5; end++) AddStar(part, new List<Vector2> { Button(part.Position), Button(part.Position + end) });
            else AddStar(part, Way(loader, part));
        }
    }

    // The star goes from point to point, each in the same time.
    private static void AddStar(MajdataSlidePath.Segment part, List<Vector2> way)
    {
        int last = -1, since = 0;
        for (int i = 0; i <= Steps; i++)
        {
            float place = (way.Count - 1) * i / (float)Steps;
            int from = Mathf.Min((int)place, way.Count - 2);
            Vector2 at = Vector2.Lerp(way[from], way[from + 1], place - from);
            int sensor = MajdataSlidePath.Closest(at.x, at.y);
            if (i > 0 && (sensor != last || i == Steps))
            {
                Add(last, (float)(part.Time + part.Duration * since / Steps), (float)(part.Time + part.Duration * i / Steps));
                since = i;
            }
            last = sensor;
        }
    }

    private static Vector2 Button(int number)
    {
        float[] at = MajdataSlidePath.Position(((number - 1) % 8 + 1).ToString());
        return new Vector2(at[0], at[1]);
    }

    // The points between which the viewer moves the star: the start and then every arrow.
    private static List<Vector2> Way(JsonDataLoader loader, MajdataSlidePath.Segment part)
    {
        List<Vector2> way = new List<Vector2>();
        if (part.Touches)
        {
            float[] start = MajdataSlidePath.Position(part.From);
            way.Add(new Vector2(start[0], start[1]));
            way.AddRange(MajdataSlidePath.Arrows(part.From, part.Shape, part.Via, part.To).Select(arrow => new Vector2(arrow.X, arrow.Y)));
            return way;
        }
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
        string shape = (string)typeof(JsonDataLoader).GetMethod("detectShapeFromText", Hidden).Invoke(loader, new object[] { part.From + part.Shape + part.Via + part.To });
        bool mirrored = shape.StartsWith("-");
        IDictionary models = (IDictionary)typeof(JsonDataLoader).GetField("SLIDE_PREFAB_MAP", Hidden).GetValue(null);
        Transform model = loader.slidePrefab[(int)models[shape.TrimStart('-')]].transform;
        Quaternion turn = Quaternion.Euler(0, 0, -45 * (mirrored ? part.Position : part.Position - 1));
        way.Add(Button(part.Position));
        // The last child is the result text.
        for (int i = 0; i < model.childCount - 1; i++)
        {
            Vector3 at = model.GetChild(i).localPosition;
            if (mirrored) at.x = -at.x;
            way.Add(turn * at);
        }
        return way;
    }

    // From here on: the picture.
    private static ViewerSensors Current;
    private AudioTimeProvider clock;
    private MeshRenderer[] lit;

    // Called by every request that brings settings.
    public static void Show(bool show, string path)
    {
        // Stop reloads the scene, which removes the picture.
        if (show && Current == null) Current = new GameObject("Sensors").AddComponent<ViewerSensors>();
        if (Current != null) Current.gameObject.SetActive(show);
        if (show) Load(path);
    }

    private void Awake()
    {
        clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        Vector2[][] shapes = MajdataSlidePath.Sensors.Select(Shape).ToArray();
        // One pixel at 720p is 0.015.
        Draw(shapes, 0, new Color(1, 1, 1, 0.04f), new Color(1, 1, 1, 0.32f), 0.024f);
        lit = shapes.Select(shape => Draw(new[] { shape }, 1, new Color(0.35f, 0.92f, 1, 0.47f), new Color(0.84f, 0.98f, 1, 0.95f), 0.045f, new Color(0.45f, 0.9f, 1, 0.32f))).ToArray();
    }

    // After the clock and the scrolling have set the time of this picture.
    private void LateUpdate()
    {
        bool[] held = Held(clock.AudioTime);
        for (int i = 0; i < lit.Length; i++) lit[i].enabled = held[i];
    }

    private MeshRenderer Draw(Vector2[][] shapes, int above, Color fill, Color line, float width, Color glow = default(Color))
    {
        List<Vector3> points = new List<Vector3>();
        List<Color> colors = new List<Color>();
        List<int> triangles = new List<int>();
        foreach (Vector2[] shape in shapes)
        {
            int first = points.Count, count = shape.Length;
            points.Add(shape.Aggregate((a, b) => a + b) / count);
            colors.Add(fill);
            for (int i = 0; i < count; i++)
            {
                points.Add(shape[i]);
                colors.Add(fill);
                triangles.AddRange(new[] { first, first + 1 + i, first + 1 + (i + 1) % count });
            }
            // Four lines around the shape. The outer two are clear, which smooths the edges.
            const float Smooth = 0.012f, GlowWidth = 1.1f;
            const int GlowSteps = 10;
            List<float> offsets = new List<float> { -width / 2 - Smooth, -width / 2 + Smooth, width / 2 - Smooth, width / 2 + Smooth };
            Color clear = new Color(line.r, line.g, line.b, 0);
            List<Color> shades = new List<Color> { clear, line, line, glow.a > 0 ? glow : clear };
            // A touch covers the small sensors, so a light around them fades out in steps.
            for (int k = 1; glow.a > 0 && k <= GlowSteps; k++)
            {
                float left = 1 - k / (float)GlowSteps;
                offsets.Add(width / 2 + Smooth + GlowWidth * (1 - left));
                shades.Add(new Color(glow.r, glow.g, glow.b, glow.a * Mathf.SmoothStep(0, 1, left)));
            }
            int lines = offsets.Count;
            int start = points.Count;
            for (int i = 0; i < count; i++)
            {
                Vector2 before = (shape[i] - shape[(i + count - 1) % count]).normalized, after = (shape[(i + 1) % count] - shape[i]).normalized;
                Vector2 side = (new Vector2(before.y, -before.x) + new Vector2(after.y, -after.x)).normalized;
                side /= Vector2.Dot(side, new Vector2(after.y, -after.x));
                for (int k = 0; k < lines; k++)
                {
                    points.Add(shape[i] + side * offsets[k]);
                    colors.Add(shades[k]);
                    if (k == lines - 1) continue;
                    int a = start + lines * i + k, b = start + lines * ((i + 1) % count) + k;
                    triangles.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });
                }
            }
        }
        Mesh mesh = new Mesh();
        mesh.SetVertices(points);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        GameObject part = new GameObject("Sensor");
        part.transform.SetParent(transform);
        part.AddComponent<MeshFilter>().mesh = mesh;
        MeshRenderer picture = part.AddComponent<MeshRenderer>();
        SpriteRenderer cover = GameObject.Find("BackgroundCover").GetComponent<SpriteRenderer>();
        picture.sharedMaterial = cover.sharedMaterial;
        // Right in front of the dimmed background, so behind everything else.
        picture.sortingLayerID = cover.sortingLayerID;
        picture.sortingOrder = cover.sortingOrder + 1 + above;
        return picture;
    }

    private static Vector2 Polar(float angle, float radius) { return Quaternion.Euler(0, 0, angle) * Vector2.right * radius; }

    // The corners of a sensor. The angle is that of its middle.
    private static Vector2[] Shape(string sensor)
    {
        float[] middle = MajdataSlidePath.Position(sensor);
        float angle = Mathf.Atan2(middle[1], middle[0]) * Mathf.Rad2Deg;
        const float Edge = 5.28f;
        switch (sensor[0])
        {
            case 'A':
                return new[] { Polar(angle - 14.9f, Edge), Polar(angle - 7.5f, Edge), Polar(angle, Edge), Polar(angle + 7.5f, Edge), Polar(angle + 14.9f, Edge),
                    Polar(angle + 14.9f, 3.95f), Polar(angle + 8.5f, 3.3f), Polar(angle - 8.5f, 3.3f), Polar(angle - 14.9f, 3.95f) };
            case 'D': return Turned(angle, 5.24f, -0.6f, 5.27f, 0, 5.24f, 0.6f, 3.9f, 0.47f, 3.9f, -0.47f);
            case 'E': return Turned(angle, 3.02f, -0.76f, 3.78f, 0, 3.02f, 0.76f, 2.26f, 0);
            case 'B': return Enumerable.Range(0, 8).Select(i => Polar(angle, 2.2f) + Polar(angle + 22.5f + 45 * i, 0.72f)).ToArray();
            default: return Enumerable.Range(0, 8).Select(i => Polar(22.5f + 45 * i, 1.08f)).ToArray();
        }
    }

    private static Vector2[] Turned(float angle, params float[] corners)
    {
        return Enumerable.Range(0, corners.Length / 2).Select(i => (Vector2)(Quaternion.Euler(0, 0, angle) * new Vector3(corners[2 * i], corners[2 * i + 1]))).ToArray();
    }
}
