// SPDX-License-Identifier: GPL-3.0-or-later
// The picture of the touch sensors behind the notes. The ones the player touches can light up.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed class ViewerSensors : MonoBehaviour
{
    // Seconds until the light is gone after the player lets go.
    private const float Fade = 0.3f;

    private static ViewerSensors Current;
    private static bool Lights;
    private AudioTimeProvider clock;
    private MeshRenderer[] lit;
    private MaterialPropertyBlock shade;

    // Called by every request that brings settings.
    public static void Show(bool show, bool lights)
    {
        Lights = lights;
        // Stop reloads the scene, which removes the picture.
        if (show && Current == null) Current = new GameObject("Sensors").AddComponent<ViewerSensors>();
        if (Current != null) Current.gameObject.SetActive(show);
    }

    private void Awake()
    {
        clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        Vector2[][] shapes = MajdataSlidePath.Sensors.Select(Shape).ToArray();
        // One pixel at 720p is 0.015.
        Draw(shapes, 0, new Color(1, 1, 1, 0.04f), new Color(1, 1, 1, 0.32f), 0.024f);
        lit = shapes.Select(shape => Draw(new[] { shape }, 1, new Color(0.35f, 0.92f, 1, 0.26f), new Color(0.84f, 0.98f, 1, 0.55f), 0.045f, new Color(0.45f, 0.9f, 1, 0.17f))).ToArray();
        shade = new MaterialPropertyBlock();
    }

    // After the clock and the scrolling have set the time of this picture.
    private void LateUpdate()
    {
        // From the time alone, so a play, a scrolled picture, and an export look the same.
        float[] light = new float[lit.Length];
        foreach (MajdataAutoplay.Press press in ViewerAutoplay.Plan.Presses)
            if (Lights && clock.AudioTime >= press.From)
                light[press.Sensor] = Mathf.Max(light[press.Sensor], 1 - Mathf.Clamp01((clock.AudioTime - (float)(ViewerAutoplay.Avoids ? press.Left : press.To)) / Fade));
        for (int i = 0; i < lit.Length; i++)
        {
            lit[i].enabled = light[i] > 0;
            shade.SetColor("_Color", new Color(1, 1, 1, light[i]));
            lit[i].SetPropertyBlock(shade);
        }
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
            const float Smooth = 0.012f, GlowWidth = 0.75f;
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
