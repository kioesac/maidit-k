// SPDX-License-Identifier: GPL-3.0-or-later
// Whole-window background, separate circle/outside dimming and outlined info text.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

public sealed class ViewerBackground : MonoBehaviour
{
    // The play circle is 1080 px wide; the margin leaves room for its smoothed edge.
    private const int Size = 1100;
    private const float Circle = 10.8f;

    private static ViewerBackground Current;
    private static float Inside;
    private static float Outside;
    private static bool Fill;
    private static Sprite Dim;
    private static Sprite Disc;
    private static Vector2 Baked = new Vector2(-1, -1);

    private SpriteRenderer background;
    private SpriteRenderer cover;
    private SpriteRenderer ring;
    private VideoPlayer video;
    private RawImage jacket;
    private RawImage[] panels;
    private SpriteMask introMask;
    private SpriteRenderer introCover;
    private Sprite defaultSprite;
    private Vector3 defaultScale;
    private Sprite defaultCover;
    private bool filled;
    // A second copy of the background above the notes, visible only outside the circle, so the
    // intro card and hit effects stay clipped to the circle as they are by the black ring.
    private SpriteRenderer outside;
    private MaterialPropertyBlock properties;
    private bool introEnds;
    private float shade;

    public static void Attach(BGManager manager)
    {
        // Stop reloads the scene; the next play request brings the settings again.
        Fill = false;
        Current = manager.gameObject.AddComponent<ViewerBackground>();
        Current.Refresh();
    }

    public static void Apply(float inside, float outside, bool fill)
    {
        Inside = Mathf.Clamp01(inside);
        Outside = Mathf.Clamp01(outside);
        Fill = fill;
        Current.Refresh();
    }

    private void Awake()
    {
        background = GetComponent<SpriteRenderer>();
        video = GetComponent<VideoPlayer>();
        cover = GameObject.Find("BackgroundCover").GetComponent<SpriteRenderer>();
        ring = GameObject.Find("1080Circle_Rev").GetComponent<SpriteRenderer>();
        jacket = GameObject.Find("Jacket").GetComponent<RawImage>();
        Transform intro = GameObject.Find("CanvasSongDetail").transform;
        introMask = intro.GetComponentInChildren<SpriteMask>();
        introCover = intro.GetComponentInChildren<SpriteRenderer>();
        defaultSprite = background.sprite;
        defaultScale = transform.localScale;
        defaultCover = cover.sprite;
        properties = new MaterialPropertyBlock();
        Transform info = GameObject.Find("CanvasInfo").transform;
        panels = info.GetComponentsInChildren<RawImage>();
        foreach (string name in new[] { "ObjectRate", "ObjectCount", "TimeText", "TimeText (1)" })
        {
            RoundOutline outline = info.Find(name).gameObject.AddComponent<RoundOutline>();
            outline.effectColor = Color.black;
            // The canvas is always 108 units high, so this is 2 px at 720p.
            outline.effectDistance = new Vector2(0.3f, 0.3f);
        }
    }

    private void Refresh()
    {
        if (Fill)
        {
            Bake();
            if (outside == null) CreateOutside();
            cover.sprite = Dim;
            cover.color = Color.black;
        }
        else if (filled)
        {
            cover.sprite = defaultCover;
            background.color = Color.white;
            Fit(Circle, 0);
        }
        filled = Fill;
        ShowOutside(false);
        LateUpdate();
    }

    private void ShowOutside(bool show)
    {
        ring.enabled = !show;
        foreach (RawImage panel in panels) panel.enabled = !show;
        if (outside != null) outside.enabled = show;
    }

    private void CreateOutside()
    {
        outside = new GameObject("BackgroundOutside").AddComponent<SpriteRenderer>();
        outside.sortingLayerID = ring.sortingLayerID;
        outside.maskInteraction = SpriteMaskInteraction.VisibleOutsideMask;
        SpriteMask circle = new GameObject("CircleMask").AddComponent<SpriteMask>();
        circle.sprite = Disc;
        Limit(circle, outside);
        // The intro has its own mask, which would otherwise cut into this copy too.
        Limit(introMask, introCover);
    }

    // Makes the mask affect only this one sprite.
    public static void Limit(SpriteMask mask, SpriteRenderer target)
    {
        mask.isCustomRangeActive = true;
        // Unity ignores a back that lies in front of the front, so the back layer has to come last.
        mask.frontSortingLayerID = target.sortingLayerID;
        mask.frontSortingOrder = target.sortingOrder;
        mask.backSortingOrder = target.sortingOrder - 1;
        mask.backSortingLayerID = target.sortingLayerID;
    }

    private static Sprite NewMask()
    {
        Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        return Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
    }

    private static void Bake()
    {
        Vector2 wanted = new Vector2(Inside, Outside);
        if (Baked == wanted) return;
        if (Disc == null)
        {
            Dim = NewMask();
            Disc = NewMask();
        }
        Color32[] dim = new Color32[Size * Size];
        Color32[] disc = new Color32[Size * Size];
        for (int y = 0, i = 0; y < Size; y++)
            for (int x = 0; x < Size; x++, i++)
            {
                float dx = x - (Size - 1) / 2f, dy = y - (Size - 1) / 2f;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                dim[i] = new Color32(255, 255, 255, (byte)(Mathf.Lerp(Outside, Inside, 540.5f - distance) * 255 + 0.5f));
                // Slightly larger than the circle, so the copy never hides its smoothed edge.
                disc[i].a = (byte)(distance < 542 ? 255 : 0);
            }
        Upload(Dim, dim);
        Upload(Disc, disc);
        Baked = wanted;
    }

    private static void Upload(Sprite mask, Color32[] pixels)
    {
        mask.texture.SetPixels32(pixels);
        mask.texture.Apply();
    }

    // Once a video starts, BGManager shows it on a square placeholder sprite.
    private bool ShowsVideo()
    {
        return background.sprite != defaultSprite && background.sprite.texture != jacket.texture;
    }

    // Scales the background, undistorted, to the smallest size that covers the given area.
    private void Fit(float width, float height)
    {
        if (background.sprite == defaultSprite)
        {
            transform.localScale = defaultScale;
            return;
        }
        Vector2 size = background.sprite.bounds.size;
        float aspect = size.x / size.y;
        if (ShowsVideo() && video.height > 0) aspect = video.width / (float)video.height;
        width = Mathf.Max(width, height * aspect);
        transform.localScale = new Vector3(width / size.x, width / aspect / size.y, 1);
    }

    // BGManager rescales the background whenever an image or video finishes loading.
    private void LateUpdate()
    {
        if (!Fill) return;
        // The built-in art labels the touch areas, so it stays in the circle with black around it.
        ShowOutside(background.sprite != defaultSprite);
        Fit(Circle * Camera.main.aspect, Circle);
        // When the closing circle ends the intro, the cover fades to black and the video starts from there.
        if (introMask != null && introMask.gameObject.activeInHierarchy)
        {
            // Fully open, the closing circle would leave a thin line around the play circle.
            introCover.enabled = introMask.transform.localScale.x < 9.9f;
            introEnds |= introCover.enabled;
        }
        if (introEnds && video.isPrepared) shade = Mathf.MoveTowards(shade, 1, Time.deltaTime / 0.5f);
        // The video placeholder is light gray until the first frame arrives.
        background.color = ShowsVideo() ? video.frame < 0 ? Color.black : Color.white : Color.Lerp(Color.white, Color.black, shade);
        outside.color = Color.Lerp(background.color, Color.black, Outside);
        // Loaded images repeat, which would blend their opposite edge into the window border.
        background.sprite.texture.wrapMode = TextureWrapMode.Clamp;
        outside.sprite = background.sprite;
        outside.transform.localScale = transform.localScale;
        background.GetPropertyBlock(properties);
        // Until the song starts, a prepared video replaces the cover with an empty, see-through picture.
        if (background.sprite != defaultSprite && !ShowsVideo())
        {
            properties.SetTexture("_MainTex", background.sprite.texture);
            background.SetPropertyBlock(properties);
        }
        outside.SetPropertyBlock(properties);
    }
}

// Unity's Outline only copies the text to four corners, which leaves dots and notches around small letters.
public sealed class RoundOutline : Shadow
{
    private static readonly List<UIVertex> Vertices = new List<UIVertex>();

    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive()) return;
        mesh.GetUIVertexStream(Vertices);
        int count = Vertices.Count;
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.PI / 4;
            // Each pass keeps the letters last, so they stay on top of every copy.
            ApplyShadowZeroAlloc(Vertices, effectColor, i * count, Vertices.Count,
                effectDistance.x * Mathf.Cos(angle), effectDistance.y * Mathf.Sin(angle));
        }
        mesh.Clear();
        mesh.AddUIVertexTriangleStream(Vertices);
    }
}
