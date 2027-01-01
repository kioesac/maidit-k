// SPDX-License-Identifier: GPL-3.0-or-later
// Whole-window background, separate circle/outside dimming and outlined info text.
using System.Collections.Generic;
using System.IO;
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
    private static bool Skip;
    private static bool Green;
    private static Sprite Dim;
    private static Sprite Disc;
    private static Vector2 Baked = new Vector2(-1, -1);

    private SpriteRenderer background;
    private SpriteRenderer cover;
    private SpriteRenderer ring;
    private VideoPlayer video;
    private RawImage jacket;
    private RawImage[] panels;
    private Material ringMaterial;
    private Material greenMaterial;
    private GameObject songDetail;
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
    private bool intro;
    private bool introEnds;
    private float shade;
    // The last picture that is not the video, and the video that waits for the intro.
    private Sprite still;
    private Vector3 stillScale;
    private Sprite waiting;
    private Vector3 waitingScale;
    // Scrubbing: the song folder shown, its cover, and where the video has to go.
    private static Sprite Placeholder;
    private string scrubbed;
    private bool hasVideo;
    private Sprite scrubCover;
    private bool scrubSkip;
    // Stop reloads the scene, but the next scroll needs the same cover again.
    private static Sprite Kept;
    private static string KeptFrom;
    private Vector3 scrubScale;
    private bool showsFrame;
    private float time;
    private float moved;
    private float sought;

    public static void Attach(BGManager manager)
    {
        // Stop reloads the scene; the next play request brings the settings again.
        Fill = Green = false;
        Current = manager.gameObject.AddComponent<ViewerBackground>();
    }

    public static void Apply(float inside, float outside, bool fill)
    {
        Inside = Mathf.Clamp01(inside);
        Outside = Mathf.Clamp01(outside);
        Fill = fill;
        Current.Refresh();
    }

    // A green outside can be removed in a video editor. Removing black also takes the black outline of the texts.
    public static void SetGreen(bool green) { Green = green; }
    public static bool IsGreen() { return Green && !Fill; }

    // Set by every request. Record mode and export always show the video.
    public static void SkipVideo(bool skip) { Skip = skip; }
    public static bool SkipsVideo() { return Skip; }

    public static void Scrub(string folder, float time, float inside, float outside, bool fill, bool first)
    {
        first |= folder != Current.scrubbed || Skip != Current.scrubSkip;
        if (first) Current.Open(folder);
        if (first || time != Current.time) Current.moved = Time.realtimeSinceStartup;
        Current.time = time;
        if (!first && inside == Inside && outside == Outside && fill == Fill) return;
        Current.cover.color = new Color(0, 0, 0, inside);
        Apply(inside, outside, fill);
    }

    public static void EndScrub()
    {
        Current.scrubbed = null;
        Current.GetComponent<BGManager>().enabled = true;
    }

    private static string FirstFile(string folder, params string[] names)
    {
        foreach (string name in names) if (File.Exists(folder + "/" + name)) return folder + "/" + name;
        return null;
    }

    // Loads what BGManager would, without its wait for the song, which would start the video.
    private void Open(string folder)
    {
        BGManager manager = GetComponent<BGManager>();
        manager.StopAllCoroutines();
        manager.enabled = false;
        scrubbed = folder;
        scrubSkip = Skip;
        intro = introEnds = false;
        shade = 0;
        waiting = null;
        string picture = FirstFile(folder, "Cover.png", "Cover.jpg", "Cover.jpeg", "bg.png", "bg.jpg", "bg.jpeg");
        string movie = Skip ? null : FirstFile(folder, "pv.mp4", "mv.mp4", "bg.mp4");
        string url = "file://" + movie;
        hasVideo = movie != null;
        // A paused play has this video open already.
        bool open = hasVideo && video.isPrepared && video.url == url;
        showsFrame = open && ShowsVideo() && video.frame >= 0;
        scrubCover = picture == null ? defaultSprite : LoadCover(picture);
        scrubScale = picture == null ? defaultScale : Vector3.one * (1080f / scrubCover.texture.width);
        jacket.texture = scrubCover.texture;
        sought = -1;
        video.playbackSpeed = 1;
        if (open) video.Pause();
        else video.Stop();
        if (!hasVideo || open) return;
        video.url = url;
        video.audioOutputMode = VideoAudioOutputMode.None;
        video.Prepare();
    }

    private static Sprite LoadCover(string path)
    {
        string version = path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
        if (Kept == null || KeptFrom != version) Kept = SpriteLoader.LoadSpriteFromFile(path);
        KeptFrom = version;
        return Kept;
    }

    private void ShowScrubbed()
    {
        if (hasVideo && video.isPrepared)
        {
            float target = Mathf.Clamp(time, 0, Mathf.Max(0, (float)video.length - 0.05f));
            // Seeking takes up to 80 ms, so wait until the scrolling rests. The last frame stays until then.
            if (time > 0 && sought != target && Time.realtimeSinceStartup - moved > 0.15f)
            {
                video.Pause();
                video.time = target;
                sought = target;
            }
            showsFrame |= sought == target && video.frame >= 0 && Mathf.Abs((float)video.time - target) < 0.25f;
        }
        // As in a play, the video starts with the song.
        showsFrame &= time > 0;
        if (Placeholder == null) Placeholder = Sprite.Create(new Texture2D(1080, 1080), new Rect(0, 0, 1080, 1080), new Vector2(0.5f, 0.5f));
        background.sprite = showsFrame ? Placeholder : scrubCover;
        transform.localScale = showsFrame ? new Vector3(1, video.height / (float)video.width) : scrubScale;
    }

    // When the closing circle ends the intro, the cover fades to black and the video starts from there. BGManager
    // starts the video with the song, even while a late intro still runs, so the video waits here for the black.
    private void HoldVideo()
    {
        if (introMask != null && introMask.gameObject.activeInHierarchy)
        {
            bool closing = introMask.transform.localScale.x < 9.9f;
            // Fully open, the closing circle would leave a thin line around the play circle.
            if (Fill) introCover.enabled = closing;
            introEnds |= closing;
        }
        if (songDetail != null && songDetail.activeSelf) intro = true;
        else introEnds |= intro;
        // The frame before has shown the full black, also when frames are slow.
        bool black = shade >= 1;
        if (introEnds && video.isPrepared) shade = Mathf.MoveTowards(shade, 1, Time.deltaTime / 0.5f);
        if (!ShowsVideo())
        {
            still = background.sprite;
            stillScale = transform.localScale;
        }
        // Without a cover there is nothing to keep showing.
        else if (intro && !black && still != defaultSprite)
        {
            waiting = background.sprite;
            waitingScale = transform.localScale;
            background.sprite = still;
            transform.localScale = stillScale;
        }
        if (waiting == null || !black) return;
        background.sprite = waiting;
        transform.localScale = waitingScale;
        waiting = null;
    }

    private void Awake()
    {
        background = GetComponent<SpriteRenderer>();
        video = GetComponent<VideoPlayer>();
        cover = GameObject.Find("BackgroundCover").GetComponent<SpriteRenderer>();
        ring = GameObject.Find("1080Circle_Rev").GetComponent<SpriteRenderer>();
        jacket = GameObject.Find("Jacket").GetComponent<RawImage>();
        songDetail = GameObject.Find("CanvasSongDetail");
        introMask = songDetail.GetComponentInChildren<SpriteMask>();
        introCover = songDetail.GetComponentInChildren<SpriteRenderer>();
        defaultSprite = background.sprite;
        defaultScale = transform.localScale;
        defaultCover = cover.sprite;
        properties = new MaterialPropertyBlock();
        Transform info = GameObject.Find("CanvasInfo").transform;
        panels = info.GetComponentsInChildren<RawImage>();
        ringMaterial = ring.sharedMaterial;
        // The ring is a black picture, which no color can tint. The shader of the texts only uses its shape.
        greenMaterial = new Material(info.GetComponentInChildren<Text>().font.material.shader);
        // On the layer of the black ring, so a firework can show in front of them and the texts stay in front of it.
        foreach (RawImage panel in panels)
        {
            Canvas canvas = panel.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingLayerID = ring.sortingLayerID;
            canvas.sortingOrder = ring.sortingOrder;
        }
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
        if (scrubbed != null) ShowScrubbed();
        HoldVideo();
        bool green = IsGreen();
        ring.sharedMaterial = green ? greenMaterial : ringMaterial;
        ring.color = green ? Color.green : Color.white;
        foreach (RawImage panel in panels) panel.color = green ? Color.green : Color.black;
        // The video placeholder is light gray until the first frame arrives.
        background.color = ShowsVideo() ? video.frame < 0 ? Color.black : Color.white : Color.Lerp(Color.white, Color.black, shade);
        // As soon as a video is ready, its empty, see-through picture replaces the cover.
        Texture picture = ShowsVideo() ? video.texture : background.sprite.texture;
        background.GetPropertyBlock(properties);
        if (picture != null) properties.SetTexture("_MainTex", picture);
        background.SetPropertyBlock(properties);
        if (!Fill) return;
        // The built-in art labels the touch areas, so it stays in the circle with black around it.
        ShowOutside(background.sprite != defaultSprite);
        Fit(Circle * Camera.main.aspect, Circle);
        outside.color = Color.Lerp(background.color, Color.black, Outside);
        // Loaded images repeat, which would blend their opposite edge into the window border.
        background.sprite.texture.wrapMode = TextureWrapMode.Clamp;
        outside.sprite = background.sprite;
        outside.transform.localScale = transform.localScale;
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
