// SPDX-License-Identifier: GPL-3.0-or-later
// The firework of a touch: a small burst of rays, drawn from the time since the hit, so it looks the same in a play and an export.
// Majdata had one firework that filled the screen and moved to the last note, so two at once showed only one.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed class ViewerFirework : MonoBehaviour
{
    private struct Show
    {
        public float At;
        public Vector2 Place;
    }

    // Seconds until the last star is gone.
    private const float Length = 0.9f;
    // The shape is described in pixels of a 720p picture. A firework without another one at the same time is bigger.
    private const float Pixel = 10.8f / 720, Alone = 1.5f, Reach = 118;

    private static readonly Color Cream = new Color(1, 0.95f, 0.79f);
    private static readonly Color[] Colors = { new Color(1, 0.37f, 0.66f), new Color(1, 0.65f, 0.24f), new Color(1, 0.88f, 0.29f), new Color(0.49f, 0.91f, 0.42f), new Color(0.33f, 0.78f, 1) };

    private static ViewerFirework Current;
    private static readonly List<Show> Shows = new List<Show>();

    private readonly List<Vector3> points = new List<Vector3>();
    private readonly List<Color> colors = new List<Color>();
    private readonly List<int> triangles = new List<int>();
    private AudioTimeProvider clock;
    private MeshRenderer picture;
    private Mesh mesh;
    private Vector2 center;
    private float scale, smooth;

    // Called before the notes of a request are loaded.
    public static void Prepare()
    {
        Shows.Clear();
        // Stop reloads the scene, which removes the picture.
        if (Current == null) Current = new GameObject("Fireworks").AddComponent<ViewerFirework>();
    }

    // The fireworks are known before they start, so none of them has to change its size.
    public static void Add(float at, float[] place) { Shows.Add(new Show { At = at, Place = new Vector2(place[0], place[1]) }); }

    // How big this firework is, or 0 when nothing of it shows at this time.
    private static float Size(Show show, float time)
    {
        if (time < show.At || time >= show.At + Length) return 0;
        return Shows.Count(other => Mathf.Abs(other.At - show.At) < Length) > 1 ? 1 : Alone;
    }

    private void Awake()
    {
        clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        mesh = new Mesh();
        mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().mesh = mesh;
        picture = gameObject.AddComponent<MeshRenderer>();
        picture.sharedMaterial = GameObject.Find("BackgroundCover").GetComponent<SpriteRenderer>().sharedMaterial;
        // In front of everything that covers the outside of the circle, and behind the texts there.
        picture.sortingLayerID = GameObject.Find("1080Circle_Rev").GetComponent<SpriteRenderer>().sortingLayerID;
    }

    // After the clock has set the time of this picture.
    private void LateUpdate()
    {
        points.Clear();
        colors.Clear();
        triangles.Clear();
        foreach (Show show in Shows)
        {
            scale = Size(show, clock.AudioTime) * Pixel;
            if (scale == 0) continue;
            center = show.Place;
            // Half a pixel of this picture on both sides of an edge.
            smooth = 5.4f / Camera.main.pixelHeight / scale;
            Draw(clock.AudioTime - show.At);
        }
        picture.enabled = points.Count > 0;
        // Green rays would become holes together with a green outside, so then the outside covers them.
        picture.sortingOrder = ViewerBackground.IsGreen() ? -1 : 1;
        if (!picture.enabled) return;
        mesh.Clear();
        mesh.SetVertices(points);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
    }

    private static Color Fade(Color color, float alpha) { return new Color(color.r, color.g, color.b, alpha); }

    private static Vector2 Turn(float part) { return new Vector2(Mathf.Sin(part * 2 * Mathf.PI), Mathf.Cos(part * 2 * Mathf.PI)); }

    private void Draw(float time)
    {
        float glow = Mathf.Clamp01(time / 0.03f) * (1 - Mathf.Clamp01((time - 0.05f) / 0.3f));
        if (glow > 0) Disc(Vector2.zero, 32, 1, new[] { 0, 0.28f * Reach, 0.62f * Reach },
            new[] { new Color(1, 0.93f, 0.75f, 0.75f * glow), new Color(1, 0.59f, 0.47f, 0.38f * glow), new Color(1, 0.35f, 0.67f, 0) });
        float ring = 1 - Mathf.Clamp01(time / 0.38f);
        if (ring > 0)
        {
            float middle = Reach * (0.18f + 0.5f * (1 - ring * ring * ring)), half = 0.5f + 2 * ring;
            Color clear = Fade(Cream, 0), full = Fade(Cream, 0.9f * ring);
            Disc(Vector2.zero, 48, 1, new[] { 0, middle - half - smooth, middle - half + smooth, middle + half - smooth, middle + half + smooth }, new[] { clear, clear, full, full, clear });
        }
        for (int i = 0; i < 20; i++)
        {
            bool inner = i % 2 == 1;
            float since = time - (inner ? 0.03f : 0), shade = 1 - Mathf.Clamp01((since - 0.45f) / 0.3f);
            if (since <= 0 || shade <= 0) continue;
            float reach = Reach * (inner ? 0.62f : 0.92f), width = (inner ? 12 : 17) * (1 - 0.35f * Mathf.Clamp01(since / 0.75f));
            Vector2 way = Turn(i / 20f), fall = Vector2.down * 10 * since * since;
            Vector2 head = way * reach * (1 - Mathf.Pow(1 - Mathf.Clamp01(since / 0.42f), 3)) + fall;
            Vector2 tail = way * reach * 0.97f * Mathf.Pow(Mathf.Clamp01((since - 0.14f) / 0.5f), 1.5f) + fall;
            Vector2 between = Vector2.Lerp(tail, head, 0.55f);
            Color color = Fade(Colors[(i / 2 + (inner ? 2 : 0)) % 5], shade);
            Band(tail, between, way, 0, 0.55f * width, Fade(color, 0.19f * shade), Fade(color, 0.88f * shade));
            Band(between, head, way, 0.55f * width, width, Fade(color, 0.88f * shade), color);
            Dot(head, width / 2, color);
            Dot(head, width / 4, new Color(1, 1, 1, 0.85f * shade));
        }
        for (int i = 0; i < 10; i++)
        {
            float life = (time - 0.3f - 0.018f * (i * 7 % 10)) / 0.42f;
            if (life <= 0 || life >= 1) continue;
            float shine = Mathf.Sin(life * Mathf.PI), size = 15 * shine;
            Color color = Fade(i % 2 == 1 ? Color.white : Colors[i / 2], shine);
            Disc(Turn((i + 0.5f) / 10) * Reach * (i % 2 == 1 ? 0.72f : 0.86f) + Vector2.down * 5 * life, 8, 0.22f, new[] { 0, Mathf.Max(0, size - 2 * smooth), size + 2 * smooth }, new[] { color, color, Fade(color, 0) });
        }
    }

    private void Dot(Vector2 at, float radius, Color color) { Disc(at, 16, 1, new[] { 0, Mathf.Max(0, radius - smooth), radius + smooth }, new[] { color, color, Fade(color, 0) }); }

    private void Point(Vector2 at, Color color)
    {
        points.Add(center + at * scale);
        colors.Add(color);
    }

    // Rings of color around a point. Every second corner can be nearer to the middle, which makes a star.
    private void Disc(Vector2 at, int corners, float every, float[] radii, Color[] shades)
    {
        int first = points.Count;
        for (int k = 0; k < radii.Length; k++)
            for (int i = 0; i < corners; i++) Point(at + Turn(i / (float)corners) * radii[k] * (i % 2 == 1 ? every : 1), shades[k]);
        for (int k = 0; k < radii.Length - 1; k++)
            for (int i = 0; i < corners; i++) Square(first + k * corners + i, first + k * corners + (i + 1) % corners, corners);
    }

    // A straight piece of a ray, which is clear at both sides.
    private void Band(Vector2 from, Vector2 to, Vector2 way, float start, float end, Color startShade, Color endShade)
    {
        int first = points.Count;
        Vector2 side = new Vector2(way.y, -way.x);
        for (int k = 0; k < 2; k++)
        {
            Vector2 at = k == 0 ? from : to;
            float half = (k == 0 ? start : end) / 2, solid = Mathf.Max(0, half - smooth);
            Color shade = k == 0 ? startShade : endShade;
            Point(at - side * (half + smooth), Fade(shade, 0));
            Point(at - side * solid, shade);
            Point(at + side * solid, shade);
            Point(at + side * (half + smooth), Fade(shade, 0));
        }
        for (int i = 0; i < 3; i++) Square(first + i, first + i + 1, 4);
    }

    // Two triangles between two points and the two that come a number of points later.
    private void Square(int a, int b, int later) { triangles.AddRange(new[] { a, b, a + later, b, b + later, a + later }); }
}
