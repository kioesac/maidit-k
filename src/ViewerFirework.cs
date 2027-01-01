// SPDX-License-Identifier: GPL-3.0-or-later
// The firework of a touch: the big one of ViewerHanabi.cs, or a small burst. Both are drawn from the time since the hit, so they look
// the same in a play and an export. Majdata had one firework that moved to the last note, so two at once showed only one.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class ViewerFirework : MonoBehaviour
{
    private struct Show
    {
        public float At;
        public Vector2 Place;
        // From a mine that the player avoids.
        public bool Avoided;
    }

    // Seconds until the last star is gone.
    private const float BigLength = 1.1f, SmallLength = 0.9f;
    // Fireworks that start within this many seconds share a moment. A touch starts its own 0.05 seconds late, a touch hold does not.
    private const float Together = 0.1f;
    // The small firework is described in pixels of a 720p picture, and is bigger when it is the only one of its moment.
    private const float Pixel = 10.8f / 720, Hundredth = 10.8f / 100, Shared = 1.35f, Alone = 2, Reach = 118;
    // Lets what is behind a firework through, so the notes stay brighter than it.
    private const float Strength = 0.7f;
    // The picture that cuts the circle out is a bit wider than the circle, so its border counts as outside everywhere.
    private const int Cut = 1120;

    private static readonly Color Cream = new Color(1, 0.95f, 0.79f);
    private static readonly Color[] Colors = { new Color(1, 0.37f, 0.66f), new Color(1, 0.65f, 0.24f), new Color(1, 0.88f, 0.29f), new Color(0.49f, 0.91f, 0.42f), new Color(0.33f, 0.78f, 1) };

    private static ViewerFirework Current;
    private static bool Small;
    private static Texture2D Hole;
    private static readonly List<Show> Shows = new List<Show>();

    private readonly List<Vector3> points = new List<Vector3>();
    private readonly List<Color> colors = new List<Color>();
    private readonly List<Vector2> spots = new List<Vector2>();
    private readonly List<int> triangles = new List<int>();
    private AudioTimeProvider clock;
    // The notes are in front of the first picture. The second one shows only outside the circle, in front of what covers the first one there.
    private MeshRenderer picture, outside;
    private Material big, plain;
    private Mesh mesh;
    private Vector2 center;
    private float scale, smooth;

    // Called before the notes of a request are loaded.
    public static void Prepare(bool small)
    {
        Small = small;
        // Stop reloads the scene, which removes the picture.
        if (Current == null) Current = new GameObject("Fireworks").AddComponent<ViewerFirework>();
    }

    public static void Clear() { Shows.Clear(); }

    // The chart gives all of its fireworks, so a play, a scrolled picture, and an export show the same ones, and none has to change its size.
    public static void Add(float at, float[] place, bool avoided) { Shows.Add(new Show { At = at, Place = new Vector2(place[0], place[1]), Avoided = avoided }); }

    private static bool Counts(Show show) { return !show.Avoided || !ViewerAutoplay.Avoids; }

    private static bool Shown(Show show, float time) { return time >= show.At && time < show.At + (Small ? SmallLength : BigLength) && Counts(show); }

    // How big this firework is, or 0 when nothing of it shows at this time.
    private static float Size(Show show, float time)
    {
        if (!Shown(show, time)) return 0;
        // A new big firework takes the place of those before it.
        if (!Small) return Shows.Any(other => Shown(other, time) && other.At > show.At + Together) ? 0 : Hundredth;
        return Pixel * (Shows.Count(other => Counts(other) && Mathf.Abs(other.At - show.At) < Together) > 1 ? Shared : Alone);
    }

    private void Awake()
    {
        clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.MarkDynamic();
        picture = NewPicture(gameObject);
        plain = GameObject.Find("BackgroundCover").GetComponent<SpriteRenderer>().sharedMaterial;
        if (Parts == null) Parts = NewParts();
        big = new Material(plain) { mainTexture = Parts };
        // In front of the background and the sensors, and right behind the combo. The ring, the slides, and the notes are in front of both.
        Canvas combo = GameObject.Find("CanvasCombo").GetComponent<Canvas>();
        picture.sortingLayerID = combo.sortingLayerID;
        picture.sortingOrder = combo.sortingOrder - 1;
        GameObject part = new GameObject("FireworksOutside");
        part.transform.SetParent(transform);
        outside = NewPicture(part);
        if (Hole == null) Hole = NewHole();
        // The shader of the texts takes only the shape from a picture, and the color from the points.
        outside.material = new Material(GameObject.Find("CanvasInfo").GetComponentInChildren<Text>().font.material.shader) { mainTexture = Hole };
        // In front of everything that covers the outside of the circle, and behind the texts there.
        outside.sortingLayerID = GameObject.Find("1080Circle_Rev").GetComponent<SpriteRenderer>().sortingLayerID;
        outside.sortingOrder = 1;
    }

    private MeshRenderer NewPicture(GameObject part)
    {
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        return part.AddComponent<MeshRenderer>();
    }

    private static Texture2D NewHole()
    {
        byte[] shape = new byte[Cut * Cut];
        for (int y = 0, i = 0; y < Cut; y++)
            for (int x = 0; x < Cut; x++, i++)
            {
                float dx = x - (Cut - 1) / 2f, dy = y - (Cut - 1) / 2f;
                shape[i] = (byte)(Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) - 539.5f) * 255 + 0.5f);
            }
        Texture2D hole = new Texture2D(Cut, Cut, TextureFormat.Alpha8, false) { wrapMode = TextureWrapMode.Clamp };
        hole.LoadRawTextureData(shape);
        hole.Apply(false, true);
        return hole;
    }

    // After the clock has set the time of this picture.
    private void LateUpdate()
    {
        points.Clear();
        colors.Clear();
        spots.Clear();
        triangles.Clear();
        foreach (Show show in Shows)
        {
            scale = Size(show, clock.AudioTime);
            if (scale == 0) continue;
            center = show.Place;
            // Half a pixel of this picture on both sides of an edge.
            smooth = 5.4f / Camera.main.pixelHeight / scale;
            if (Small) DrawSmall(clock.AudioTime - show.At);
            else DrawBig(clock.AudioTime - show.At);
        }
        picture.enabled = points.Count > 0;
        picture.sharedMaterial = Small ? plain : big;
        // Green rays would become holes together with a green outside. The big firework stays inside the circle.
        outside.enabled = picture.enabled && Small && !ViewerBackground.IsGreen();
        if (!picture.enabled) return;
        mesh.Clear();
        mesh.SetVertices(points);
        mesh.SetColors(colors);
        mesh.SetUVs(0, spots);
        mesh.SetTriangles(triangles, 0);
    }

    private static Color Fade(Color color, float alpha) { return new Color(color.r, color.g, color.b, alpha); }

    private static Vector2 Turn(float part) { return new Vector2(Mathf.Sin(part * 2 * Mathf.PI), Mathf.Cos(part * 2 * Mathf.PI)); }

    private void DrawSmall(float time)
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
        if (!Small)
        {
            Point(at, color, Full.center);
            return;
        }
        Vector2 place = center + at * scale;
        points.Add(place);
        spots.Add(place * 100 / Cut + Vector2.one / 2);
        colors.Add(Fade(color, color.a * Strength));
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
    private void Square(int a, int b, int later)
    {
        Triangle(a, b, a + later);
        Triangle(b, b + later, a + later);
    }

    private void Triangle(int a, int b, int c)
    {
        triangles.Add(a);
        triangles.Add(b);
        triangles.Add(c);
    }
}
