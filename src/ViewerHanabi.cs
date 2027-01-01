// SPDX-License-Identifier: GPL-3.0-only
// The big firework, ported from richHanabi in Scripts/render/simaiRenderer.js of Web Mai Chart X by Susuy0725 and contributors,
// https://github.com/Susuy0725/web-mai-chart-x, commit 70fecdd07c529c492f22540ce1a6013f6bfe49b5.
// Modified for maidit-k on 2027-01-02: written in C#, drawn as one mesh. Sizes are its units, 100 for the height of the picture.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class ViewerFirework
{
    private struct Spot
    {
        public float X, Y, Far, Angle;
    }

    private struct Star
    {
        public float Angle, Near, End, Size, From, Until, Phase;
        public Color Tint;
        public bool Hollow;
    }

    private const float Radius = 53, Step = 1.85f, Sector = Mathf.PI / 30;
    // The shader of the sprites covers by the alpha and multiplies the color with it. A bright color that hardly covers adds light instead.
    private const float Cover = 1 / 256f;

    private static readonly Color[] Rays = { Hex(0x0086d6), Hex(0x9cb800), Hex(0xeab900), Hex(0xe64b00), Hex(0xd81b78) };
    private static readonly List<Spot> Spots = NewSpots();
    private static readonly List<Star> Stars = NewStars();

    // Places in the picture that has all parts. The four balls differ in brightness.
    private static readonly Rect Ball = new Rect(0, 0, 512, 512), Mist = new Rect(0, 512, 256, 256), Round = new Rect(256, 512, 64, 64),
        Full = new Rect(336, 528, 32, 32), Solid = new Rect(384, 512, 104, 104), Hollow = new Rect(512, 512, 104, 104);
    private const int Wide = 2048, High = 768;
    private static Texture2D Parts;

    private readonly List<Vector2> shape = new List<Vector2>(), rest = new List<Vector2>();

    private static Color Hex(int color) { return new Color((color >> 16) / 255f, (color >> 8 & 255) / 255f, (color & 255) / 255f); }

    private static Color Darker(Color color, float part, float alpha) { return new Color(color.r * part, color.g * part, color.b * part, alpha); }

    private static Color Light(Color color, float alpha) { return new Color(color.r * alpha / Cover, color.g * alpha / Cover, color.b * alpha / Cover, Cover); }

    // The y of the original points down.
    private static Vector2 Way(float angle) { return new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle)); }

    private static float Between(float value, float from, float to) { return Mathf.Clamp01((value - from) / (to - from)); }

    // The numbers of the original, so the mist and the stars are at the same places.
    private static System.Func<float> Chances(uint seed)
    {
        return () =>
        {
            unchecked
            {
                seed += 0x6D2B79F5;
                uint t = (seed ^ seed >> 15) * (1 | seed);
                t = t + (t ^ t >> 7) * (61 | t) ^ t;
                return (float)((t ^ t >> 14) / 4294967296d);
            }
        };
    }

    private static List<Spot> NewSpots()
    {
        List<Spot> spots = new List<Spot>();
        for (float y = -50; y <= 50; y += Step)
            for (float x = -50; x <= 50; x += Step)
            {
                float far = Mathf.Sqrt(x * x + y * y);
                if (far <= 50) spots.Add(new Spot { X = x, Y = y, Far = far, Angle = Mathf.Atan2(y, x) });
            }
        return spots.OrderBy(spot => spot.Far).ToList();
    }

    private static List<Star> NewStars()
    {
        Color[] tints = { Color.white, Color.white, Hex(0xffd6f0), Hex(0xb8f4ff), Hex(0xfff7a8), Hex(0xd6ff9e) };
        System.Func<float> chance = Chances(0x4D414921);
        List<Star> stars = new List<Star>();
        for (int i = 0; i < 24; i++)
        {
            Star star = new Star { Angle = chance() * 2 * Mathf.PI };
            bool together = i % 3 == 1;
            if (together) star.Angle = stars[i - 1].Angle + (chance() - 0.5f) * 0.18f;
            star.End = together ? Mathf.Clamp(stars[i - 1].End + (chance() - 0.5f) * 5, 12, 42) : 14 + chance() * 24;
            star.Near = 2 + chance() * 5;
            star.Size = 2.8f + chance() * 3.8f;
            // The original turns no star, but takes two numbers for it.
            chance();
            chance();
            star.From = 0.03f + chance() * 0.08f;
            star.Until = 0.42f + chance() * 0.18f;
            star.Phase = chance() * 2 * Mathf.PI;
            star.Tint = tints[(int)(chance() * 6)];
            star.Hollow = chance() < 0.22f;
            stars.Add(star);
        }
        for (int i = 0; i < 10; i++)
        {
            Star star = new Star { Angle = i / 10f * 2 * Mathf.PI + (chance() - 0.5f) * 0.4f, Near = 16 + chance() * 8, End = 34 + chance() * 14, Size = 1.5f + chance() * 1.1f };
            chance();
            chance();
            star.From = 0.16f + chance() * 0.16f;
            star.Until = 0.72f + chance() * 0.16f;
            star.Phase = chance() * 2 * Mathf.PI;
            star.Tint = tints[2 + (int)(chance() * 4)];
            stars.Add(star);
        }
        return stars;
    }

    // The ball and the stars are pictures of Majdata, which the original uses too.
    private static Texture2D NewParts()
    {
        Texture2D parts = new Texture2D(Wide, High, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        parts.SetPixels32(Enumerable.Repeat(new Color32(255, 255, 255, 0), Wide * High).ToArray());
        Color32[] ball = Pixels(GameObject.Find("ColorBall").GetComponent<SpriteRenderer>().sprite, 512);
        for (int i = 0; i < 4; i++)
        {
            float bright = 1.1f + 0.1f * i;
            parts.SetPixels32(512 * i, 0, 512, 512, ball.Select(from => (Color32)Darker(from, bright, from.a / 255f)).ToArray());
        }
        GameObject effect = GameObject.Find("DataLoader").GetComponent<JsonDataLoader>().touchPrefab.GetComponent<TouchDrop>().tapEffect;
        Sprite[] stars = effect.GetComponentsInChildren<SpriteRenderer>(true).Select(part => part.sprite).ToArray();
        parts.SetPixels32((int)Solid.x, (int)Solid.y, 104, 104, Pixels(stars.First(star => star.name == "TouchEffparts_02"), 104));
        parts.SetPixels32((int)Hollow.x, (int)Hollow.y, 104, 104, Pixels(stars.First(star => star.name == "TouchEffparts_01"), 104));
        parts.SetPixels(256, 512, 64, 64, Enumerable.Range(0, 64 * 64).Select(i => new Color(1, 1, 1, Mathf.Clamp01(32 - new Vector2(i % 64 - 31.5f, i / 64 - 31.5f).magnitude))).ToArray());
        parts.SetPixels(320, 512, 64, 64, Enumerable.Repeat(Color.white, 64 * 64).ToArray());
        parts.SetPixels((int)Mist.x, (int)Mist.y, 256, 256, NewMist());
        parts.Apply(true, true);
        return parts;
    }

    // The pictures of the app cannot be read, but they can be drawn.
    private static Color32[] Pixels(Sprite sprite, int size)
    {
        RenderTexture drawn = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32), before = RenderTexture.active;
        Graphics.Blit(sprite.texture, drawn);
        RenderTexture.active = drawn;
        Texture2D copy = new Texture2D(size, size, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        RenderTexture.active = before;
        RenderTexture.ReleaseTemporary(drawn);
        Color32[] pixels = copy.GetPixels32();
        Destroy(copy);
        return pixels;
    }

    private static Color[] NewMist()
    {
        const int Half = 128;
        System.Func<float> chance = Chances(0x534D4F4B);
        Color[] mist = new Color[4 * Half * Half];
        for (int i = 0; i < 42; i++)
        {
            float angle = chance() * 2 * Mathf.PI, far = (0.12f + chance() * 0.72f) * Half, radius = (0.14f + chance() * 0.22f) * Half;
            Vector2 at = new Vector2(Half, Half) + Way(angle) * far;
            int bright = 145 + (int)(chance() * 85);
            float alpha = 0.05f + chance() * 0.07f;
            Color gray = new Color(bright / 255f, (bright + 4) / 255f, (bright + 10) / 255f);
            for (int y = Mathf.Max(0, (int)(at.y - radius)); y < Mathf.Min(2 * Half, at.y + radius); y++)
                for (int x = Mathf.Max(0, (int)(at.x - radius)); x < Mathf.Min(2 * Half, at.x + radius); x++)
                {
                    float part = alpha * Mathf.Clamp01(1 - (new Vector2(x + 0.5f, y + 0.5f) - at).magnitude / radius);
                    // The colors stay multiplied with the alpha until the end.
                    Color old = mist[y * 2 * Half + x];
                    mist[y * 2 * Half + x] = new Color(gray.r * part, gray.g * part, gray.b * part, part) + old * (1 - part);
                }
        }
        for (int i = 0; i < mist.Length; i++)
        {
            float far = new Vector2(i % (2 * Half) + 0.5f - Half, i / (2 * Half) + 0.5f - Half).magnitude / Half, alpha = mist[i].a;
            float mask = far < 0.76f ? Mathf.Lerp(0.85f, 0.92f, Between(far, 0.15f, 0.76f)) : 0.92f * (1 - Between(far, 0.76f, 1));
            mist[i] = alpha > 0 ? new Color(mist[i].r / alpha, mist[i].g / alpha, mist[i].b / alpha, alpha * mask) : new Color(0.7f, 0.7f, 0.7f, 0);
        }
        return mist;
    }

    private void DrawBig(float time)
    {
        float life = time / BigLength;
        float shade = life < 0.04f ? life / 0.04f : 1 - Mathf.Pow(Between(life, 0.72f, 1), 1.35f);
        float reach = Radius * Slowing(Between(life, 0.06f, 0.19f)), rays = Between(life, 0.055f, 0.095f) * shade;
        if (reach > 1 && rays > 0.01f) DrawRays(time, life, reach, rays);
        if (life < 0.58f)
        {
            float ball = life < 0.12f ? Mathf.Clamp01(life / 0.04f) : 1 - Mathf.Pow(Between(life, 0.12f, 0.58f), 1.35f);
            float bright = life < 0.25f ? 1.35f - life : 1.05f;
            Rect part = Ball;
            part.x = 512 * (Mathf.Clamp((int)(bright * 10 + 0.5f), 11, 14) - 11);
            Picture(Vector2.zero, Radius * (1.02f + life * 0.1f) * (0.68f + 0.32f * Slowing(life / 0.05f)), part, Light(Color.white, ball * 0.92f * shade));
            if (life < 0.28f) Picture(Vector2.zero, Radius * 0.56f * (0.6f + 0.4f * Slowing(life / 0.04f)), part, Light(Color.white, (1 - Mathf.Pow(life / 0.28f, 1.45f)) * 0.88f * shade));
        }
        if (life < 0.86f)
        {
            float core = (life < 0.05f ? life / 0.05f : 1 - Mathf.Pow(Between(life, 0.05f, 0.86f), 1.25f)) * shade, size = life < 0.42f ? 16.5f - life * 24 : Mathf.Max(2, 6.4f - (life - 0.42f) * 10);
            Disc(Vector2.zero, 32, 1, new[] { 0, 0.28f * size, 0.62f * size, size },
                new[] { Light(Color.white, core), Light(Hex(0xfff6af), 0.92f * core), Light(Hex(0xffc3dc), 0.4f * core), Light(Color.white, 0) });
        }
        foreach (Star star in Stars)
        {
            if (life < star.From || life > star.Until) continue;
            float part = Between(life, star.From, star.Until), far = star.Near + (star.End - star.Near) * (1 - Mathf.Pow(1 - part, 2.2f));
            float grown = part < 0.16f ? part / 0.16f : Mathf.Clamp(1 - Mathf.Pow((part - 0.16f) / 0.84f, 1.8f) * 0.55f, 0.25f, 1);
            float shine = 0.65f + 0.35f * Mathf.Sin(part * 2 * Mathf.PI * 2.2f + star.Phase), alpha = shade * shine * (1 - Between(part, 0.55f, 1));
            if (alpha <= 0.02f) continue;
            Color color = Color.Lerp(Color.white, star.Tint, 0.7f) * (shine > 0.9f ? 1.2f : 1);
            color = new Color(Mathf.Min(1, color.r), Mathf.Min(1, color.g), Mathf.Min(1, color.b));
            Picture(Way(star.Angle) * far, star.Size * grown, star.Hollow ? Hollow : Solid, Light(color, alpha));
        }
    }

    private static float Slowing(float part) { return 1 - Mathf.Pow(1 - Mathf.Clamp01(part), 3); }

    // The mist, the 15 rays, and the waves of dots in them.
    private void DrawRays(float time, float life, float reach, float shade)
    {
        float open = Between(life, 0.8f, 1), hole = Mathf.Min(reach, 46 * Mathf.Pow(open, 1.1f)), start = hole / reach;
        Picture(Vector2.zero, 2 * reach, Mist, new Color(1, 1, 1, shade * 0.56f * (1 - open * 0.85f)));
        float outer = Mathf.Max(start, 0.86f), halo = shade * 0.45f;
        Disc(Vector2.zero, 48, 1, new[] { 0, start * reach, Mathf.Min(outer, start + 0.18f) * reach, outer * reach, reach },
            new[] { Fade(Hex(0xb4becd), 0), Fade(Hex(0xb4becd), 0), Fade(Hex(0xa5afbe), 0.16f * halo), Fade(Hex(0xdce4f0), 0.2f * halo), Fade(Color.white, 0) });

        float turn = life * 0.1f * 2 * Mathf.PI, second = Mathf.Min(0.98f, (hole + 10) / reach), third = Mathf.Min(0.99f, Mathf.Max(second, 0.76f));
        start = Mathf.Min(start, 0.96f);
        second = Mathf.Max(start, second);
        float[] stops = { start, second, third, 1 };
        int step = Mathf.FloorToInt(-time * 6.66f);
        for (int i = 0; i < 15; i++)
        {
            Color color = Rays[((i - step) % 5 + 5) % 5];
            Color[] shades = { start > 0.01f ? Fade(color, 0) : Darker(color, 0.68f, 0.78f), Darker(color, 0.84f, 0.9f), Darker(color, 0.84f, 0.9f), Fade(color, 0) };
            float middle = (2 * i + 1) * 2 * Sector + turn;
            int first = points.Count;
            for (int k = 0; k < 4; k++)
            {
                // The outer two lines are clear, which smooths the edges.
                float angle = middle + (k < 2 ? -Sector : Sector);
                Vector2 way = Way(angle), aside = k == 0 || k == 3 ? Way(angle + (k == 0 ? -1 : 1) * Mathf.PI / 2) * 2 * smooth : Vector2.zero;
                for (int j = 0; j < 4; j++) Point(way * reach * stops[j] + aside, Fade(shades[j], k == 0 || k == 3 ? 0 : shades[j].a * shade * 0.92f));
            }
            for (int k = 0; k < 3; k++)
                for (int j = 0; j < 3; j++) Square(first + k * 4 + j, first + k * 4 + j + 1, 4);
        }

        float dots = Between(life, 0.08f, 0.14f) * shade;
        if (dots <= 0.01f) return;
        Color[] lights = Rays.Select(color => Light(Color.Lerp(color, Color.white, 0.36f), 0.92f * dots * 0.35f)).ToArray();
        float inner = Mathf.Min(reach, hole + 14), edge = reach * 0.68f, wave = -life * Mathf.PI * 2.2f;
        foreach (Spot spot in Spots)
        {
            if (spot.Far > reach) break;
            if (spot.Far < hole) continue;
            int slice = Mathf.FloorToInt((spot.Angle - turn + Sector) / (2 * Sector) + 30) % 30;
            if (slice % 2 == 0) continue;
            float size = (Mathf.Sin(spot.Far * Mathf.PI * 0.08f + wave) + 1.2f) / 2;
            if (spot.Far < inner) size *= (spot.Far - hole) / (inner - hole);
            else if (spot.Far > edge) size *= (reach - spot.Far) / (reach - edge);
            if (size > 0.05f) Dot(spot, size, slice * 2 * Sector + turn, lights[((slice / 2 - step) % 5 + 5) % 5]);
        }
    }

    // A dot, cut at the edges of its ray. Big dots end where the next one begins, so none is twice as bright there.
    private void Dot(Spot spot, float size, float middle, Color color)
    {
        float half = Mathf.Min(size, Step / 2);
        Vector2 at = new Vector2(spot.X, -spot.Y);
        shape.Clear();
        shape.Add(at + new Vector2(-half, -half));
        shape.Add(at + new Vector2(-half, half));
        shape.Add(at + new Vector2(half, half));
        shape.Add(at + new Vector2(half, -half));
        for (int side = -1; side <= 1; side += 2)
        {
            // Points into the ray.
            Vector2 inside = Way(middle + side * (Sector - Mathf.PI / 2));
            if (Vector2.Dot(at, inside) > half * 1.42f) continue;
            rest.Clear();
            for (int i = 0; i < shape.Count; i++)
            {
                Vector2 a = shape[i], b = shape[(i + 1) % shape.Count];
                float from = Vector2.Dot(a, inside), to = Vector2.Dot(b, inside);
                if (from >= 0) rest.Add(a);
                if (from >= 0 != to >= 0) rest.Add(Vector2.Lerp(a, b, from / (from - to)));
            }
            shape.Clear();
            shape.AddRange(rest);
        }
        int first = points.Count;
        foreach (Vector2 corner in shape) Point(corner, color, Round.center + (corner - at) / size * 32);
        for (int i = 2; i < shape.Count; i++) Triangle(first, first + i - 1, first + i);
    }

    private void Picture(Vector2 at, float size, Rect part, Color color)
    {
        int first = points.Count;
        for (int i = 0; i < 4; i++)
        {
            Vector2 corner = new Vector2(i / 2, i % 2);
            Point(at + (corner - Vector2.one / 2) * size, color, part.position + Vector2.Scale(corner, part.size));
        }
        Square(first, first + 1, 2);
    }

    private void Point(Vector2 at, Color color, Vector2 part)
    {
        points.Add(center + at * scale);
        spots.Add(new Vector2(part.x / Wide, part.y / High));
        colors.Add(color);
    }
}
