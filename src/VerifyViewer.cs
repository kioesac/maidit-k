// SPDX-License-Identifier: GPL-3.0-or-later
// Runs only in a temporary verification copy of the player.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

public static class VerifyViewer
{
    private static int Frame;
    private static int Phase;
    private static int Checks;
    private static int CompleteAt;
    private static int Run;
    private static int TouchHits;
    private static int TouchHoldHits;
    private static readonly List<string> Hits = new List<string>();
    private static SlideDrop FirstSlide;
    private static SlideDrop ChainFirst;
    private static SlideDrop ChainLast;
    private static WifiDrop Wifi;
    private static GameObject SlideJudgment;
    private static GameObject ChainJudgment;
    private static GameObject WifiJudgment;
    private static int BeforeChainCount;
    private static AudioTimeProvider Clock;
    private static JsonDataLoader Loader;
    private static IEnumerator Background;
    private static RenderTexture Window;
    private static string Result;
    private static float ArtBrightness;
    private static readonly string Only = Environment.GetEnvironmentVariable("MAJDATA_MINE_ONLY") ?? "";
    private static readonly string Directory = Environment.GetEnvironmentVariable("MAJDATA_MINE_VERIFY_DIR");

    private static void Check(bool condition,string description)
    {
        Checks++;
        if (!condition) throw new Exception(description);
    }

    private static T Private<T>(object item,string name)
    {
        return (T)item.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(item);
    }

    public static void RecordHit(int position, bool isBreak)
    {
        Hits.Add(position + (isBreak ? "b" : "n"));
    }

    public static void RecordTouch(NoteDrop drop)
    {
        if (drop is TouchDrop) TouchHits++;
        else TouchHoldHits++;
    }

    private static void At(float time)
    {
        Clock.AudioTime = time;
        CompleteAt = Frame + 3;
        Phase++;
    }

    private static NoteDrop[] Notes()
    {
        return GameObject.Find("Notes").GetComponentsInChildren<NoteDrop>(true);
    }

    private static void CheckTracing(NoteDrop note)
    {
        List<GameObject> bars = Private<List<GameObject>>(note,"slideBars");
        Check(bars.Any(bar => !bar.activeSelf) && bars.Any(bar => bar.activeSelf),"Mine " + note.GetType().Name + " progressively traces (smooth=" + (Run == 0) + ")");
        Check(bars.All(bar => bar.GetComponent<SpriteRenderer>().sprite.name.Contains("mine")),"Traced slide bars keep mine artwork");
    }

    private static void Capture()
    {
        foreach (Camera camera in Camera.allCameras)
        {
            Debug.Log("Mine verification camera: " + camera.name + " enabled=" + camera.enabled + " mask=" + camera.cullingMask + " depth=" + camera.depth);
            RenderTexture target = new RenderTexture(1000,1000,24);
            RenderTexture previous = camera.targetTexture;
            RenderTexture active = RenderTexture.active;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            Texture2D image = new Texture2D(1000,1000,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,1000,1000),0,0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(Directory,"camera-" + camera.name.Replace(' ','_') + ".png"),image.EncodeToPNG());
            camera.targetTexture = previous;
            RenderTexture.active = active;
            UnityEngine.Object.Destroy(target);
            UnityEngine.Object.Destroy(image);
        }
    }

    // Requests go through the real HTTP server. Coroutine-like steps: every yield is one frame.
    private static IEnumerator Send(string control, string settings = "")
    {
        string body = "{\"control\":" + control + ",\"startAt\":" + DateTime.Now.Ticks + ",\"startTime\":0,\"audioSpeed\":1,\"noteSpeed\":7,\"touchSpeed\":7,\"comboStatusType\":0,\"smoothSlideAnime\":true" + settings + "}";
        Task<string> reply = Task.Run(() => new WebClient().UploadString("http://localhost:8013/",body));
        while (!reply.IsCompleted) yield return null;
        Check(reply.Result.Contains("Hello"),"Viewer answers request " + control);
        for (int i = 0; i < 10; i++) yield return null;
    }

    private static IEnumerator Play(string control, string song, string settings)
    {
        for (IEnumerator send = Send(control,",\"jsonPath\":\"" + Path.Combine(Directory,song,"chart.json").Replace('\\','/') + "\"" + settings); send.MoveNext();) yield return null;
        int limit = Frame + 600;
        while (song == "video" && GameObject.Find("Background").GetComponent<VideoPlayer>().frame < 1)
        {
            if (Frame > limit) throw new Exception("Test video never played");
            yield return null;
        }
        while (song == "both" && !GameObject.Find("Background").GetComponent<VideoPlayer>().isPrepared)
        {
            if (Frame > limit) throw new Exception("Test video was never prepared");
            yield return null;
        }
        for (int i = 0; i < 30; i++) yield return null;
        Check(!GameObject.Find("ErrText").GetComponent<Text>().text.StartsWith("Line "),"Background chart loads without errors");
    }

    private static Color32[] Render(int width, int height, string name)
    {
        Camera.main.Render();
        RenderTexture active = RenderTexture.active;
        RenderTexture.active = Window;
        Texture2D image = new Texture2D(width,height,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,width,height),0,0);
        image.Apply();
        RenderTexture.active = active;
        File.WriteAllBytes(Path.Combine(Directory,"window-" + name + "-" + width + "x" + height + ".png"),image.EncodeToPNG());
        Color32[] pixels = image.GetPixels32();
        UnityEngine.Object.Destroy(image);
        return pixels;
    }

    private static bool Between(float value, float a, float b)
    {
        return value >= Mathf.Min(a,b) - 8 && value <= Mathf.Max(a,b) + 8;
    }

    // The test media are gray ramps: left to right in the upper half, top to bottom in the lower half.
    // That gives the expected brightness of every pixel, so a wrong scale, offset, dim or edge shows up.
    private static IEnumerator CheckWindow(string name, int width, int height, float media, bool fill, float inside, float outside, bool intro = false)
    {
        Window = new RenderTexture(width,height,24);
        for (int i = 0; i < 3; i++) yield return null;
        Color32[] pixels = Render(width,height,name);
        float covered = fill ? Mathf.Max(10.8f * width / height,10.8f * media) : 10.8f;
        int compared = 0, edge = 0;
        for (int py = 0; py < height; py++)
            for (int px = 0; px < width; px++)
            {
                float x = (px + 0.5f - width / 2f) * 10.8f / height, y = (py + 0.5f - height / 2f) * 10.8f / height;
                float radius = Mathf.Sqrt(x * x + y * y), near = 2.5f * 10.8f / height;
                bool interfaceArea = radius > 4.5f && radius < 5.05f || x > 5.55f && x < 12 && y < 0.6f
                    || x > -5.4f && x < -2.2f && y < -4.4f || x > 4.4f && x < 5.7f && y > 3.7f;
                float across = x / covered + 0.5f, down = 0.5f - y * media / covered;
                if (interfaceArea || intro && radius < 5.4f + near || Mathf.Abs(down - 0.5f) < 0.03f || !fill && Mathf.Abs(Mathf.Abs(down - 0.5f) - 0.5f) < 0.01f) continue;
                float source = down < 0 || down > 1 ? 0 : 255 * (down < 0.5f ? across : down);
                float dimIn = source * (1 - inside), dimOut = fill ? source * (1 - outside) : 0;
                bool onEdge = Mathf.Abs(radius - 5.4f) < near;
                float value = pixels[py * width + px].g;
                if (!Between(value,onEdge || radius < 5.4f ? dimIn : dimOut,onEdge || radius > 5.4f ? dimOut : dimIn))
                    throw new Exception(name + " " + width + "x" + height + ": pixel " + px + "," + py + " is " + value + ", expected inside " + dimIn + " or outside " + dimOut);
                compared++;
                if (onEdge) edge++;
            }
        Check(compared > width * height / 4 && (intro || edge > height / 4),name + " " + width + "x" + height + " matches the expected picture");
    }

    private static IEnumerator CheckOutline(int width, int height)
    {
        foreach (string name in new[] {"ObjectRate","ObjectCount","TimeText","TimeText (1)"})
        {
            Text text = GameObject.Find("CanvasInfo").transform.Find(name).GetComponent<Text>();
            Check(text.color == Color.white && text.GetComponents<RoundOutline>().Length == 1,name + " is white with one outline");
        }
        Window = new RenderTexture(width,height,24);
        for (int i = 0; i < 3; i++) yield return null;
        Color32[] pixels = Render(width,height,"outline");
        List<int> widths = new List<int>();
        // Straight left edges in the object counts, over a light background.
        for (int py = (int)(0.08f * height); py < 0.3f * height; py++)
        {
            int dark = 0;
            for (int px = (int)(width / 2 + 0.515f * height); px < width / 2 + 0.6f * height; px++)
            {
                byte value = pixels[py * width + px].g;
                if (value < 64) dark++;
                else if (value > 250 && dark > 0) { widths.Add(dark); break; }
            }
        }
        widths.Sort();
        Check(widths.Count > height / 12,"Outlined letters are found at " + width + "x" + height);
        float middle = widths[widths.Count / 2], wanted = height / 360f;
        Check(Mathf.Abs(middle - wanted) <= 1,"Text outline is " + middle + " px at " + height + "p, expected about " + wanted);
    }

    // The built-in picture shown while nothing is loaded.
    private static IEnumerator MeasureArt()
    {
        Window = new RenderTexture(720,720,24);
        for (int i = 0; i < 3; i++) yield return null;
        Color32[] pixels = Render(720,720,"art");
        Check(pixels[5 * 720 + 5].g < 8 && pixels[715 * 720 + 5].g < 8,"Nothing loaded: the corners stay black");
        ArtBrightness = 0;
        for (int y = 260; y < 460; y++) for (int x = 260; x < 460; x++) ArtBrightness += pixels[y * 720 + x].g;
    }

    private static IEnumerator Wait() { yield return null; }

    // The intro ends with a pink circle that closes and opens again, inside the play circle only.
    private static IEnumerator CheckIntroEnd(bool hasVideo)
    {
        AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        Window = new RenderTexture(1280,720,24);
        while (clock.AudioTime < -0.8f) yield return null;
        // The first opening after the viewer starts runs a little behind the song.
        Color32[] pixels;
        do { yield return null; pixels = Render(1280,720,"intro-closed-" + hasVideo); }
        while (pixels[360 * 1280 + 640].r <= pixels[360 * 1280 + 640].g + 20 && clock.AudioTime < -0.5f);
        foreach (int x in new[] {300,640,980})
            Check(pixels[360 * 1280 + x].r > pixels[360 * 1280 + x].g + 20,"The closing circle covers the play circle at " + x);
        foreach (int x in new[] {5,250,1030,1275})
            Check(Mathf.Abs(pixels[500 * 1280 + x].r - pixels[500 * 1280 + x].g) < 9,"The closing circle stays out of the outside at " + x);
        while (clock.AudioTime < -0.2f) yield return null;
        pixels = Render(1280,720,"intro-over-" + hasVideo);
        Check(clock.AudioTime < 0,"Finished intro is checked before the song starts");
        foreach (int x in new[] {100,250,500,780,1030,1275})
            Check(pixels[500 * 1280 + x].g < 8 == hasVideo,(hasVideo ? "The cover faded to black before the video at " : "A cover without a video stays at ") + x);
    }

    // A neighbour must not change the timer ring of a touch hold.
    private static IEnumerator CheckTouchHolds()
    {
        AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        Window = new RenderTexture(720,720,24);
        while (clock.AudioTime < 4) yield return null;
        TouchHoldDrop[] holds = Notes().OfType<TouchHoldDrop>().ToArray();
        Check(holds.Length == 2 && holds.All(h => h.mask.enabled),"Two neighbouring touch holds are held");
        Color32[] together = Render(720,720,"touchholds");
        for (int i = 0; i < 2; i++)
        {
            Vector3 self = holds[i].transform.position, other = holds[1 - i].transform.position;
            holds[1 - i].mask.enabled = false;
            Check(Different(together,Render(720,720,"touchhold-" + i),self,other) == 0,"Touch hold " + i + " ignores its neighbour");
            holds[1 - i].mask.enabled = true;
            holds[i].mask.enabled = false;
            Check(Different(together,Render(720,720,"touchhold-full-" + i),self,other) > 100,"Touch hold " + i + " shows its own progress");
            holds[i].mask.enabled = true;
        }
    }

    // Counts the changed pixels around one note, on its own side of the middle between both notes.
    private static int Different(Color32[] a, Color32[] b, Vector3 self, Vector3 other)
    {
        int count = 0;
        for (int i = 0; i < a.Length; i++)
        {
            Vector3 point = new Vector3(i % 720 - 359.5f,i / 720 - 359.5f) * 10.8f / 720;
            // Rings touch in the middle, so leave a narrow strip out.
            if ((point - self).magnitude < 1 && (point - self).magnitude < (point - other).magnitude - 0.4f && Mathf.Abs(a[i].g - b[i].g) > 8) count++;
        }
        return count;
    }

    private static IEnumerator Stopped()
    {
        GameObject before = GameObject.Find("Background");
        for (IEnumerator send = Send("1"); send.MoveNext();) yield return null;
        Check(before == null && GameObject.Find("Background") != null,"Stop reloads the scene");
    }

    private static IEnumerable<IEnumerator> BackgroundSteps()
    {
        if (Only != "")
        {
            yield return Stopped();
            foreach (IEnumerator step in Only == "sensors" ? SensorSteps() : Only == "mines" ? MineSteps() : Only == "fireworks" ? new[] { CheckFireworks(), CheckBigFirework() } : Only == "export" ? new[] { CheckPart(), CheckEnding(), CheckExport() } : Only == "green" ? new[] { CheckGreen() } : TouchSlideSteps()) yield return step;
            yield break;
        }
        const float video = 16f / 9, image = 0.75f;
        // Start from a clean scene, without leftovers of the note checks.
        yield return Stopped();
        yield return MeasureArt();
        float undimmed = ArtBrightness;
        yield return Play("0","video",",\"backgroundCover\":0.3,\"backgroundCoverOutside\":0.5,\"videoFillsWindow\":false");
        yield return CheckWindow("off",1280,720,video,false,0.3f,1);
        yield return Play("0","video",",\"backgroundCover\":0.65,\"backgroundCoverOutside\":0.1,\"videoFillsWindow\":true");
        yield return CheckWindow("dark-circle",1280,720,video,true,0.65f,0.1f);
        yield return CheckWindow("dark-circle",720,720,video,true,0.65f,0.1f);
        yield return CheckWindow("dark-circle",3840,720,video,true,0.65f,0.1f);
        yield return CheckWindow("dark-circle",500,900,video,true,0.65f,0.1f);
        yield return Send("3");
        yield return CheckWindow("paused",1280,720,video,true,0.65f,0.1f);
        yield return Send("4");
        yield return CheckWindow("continued",1280,720,video,true,0.65f,0.1f);
        // Equal dims must make the circle edge disappear.
        yield return Play("0","video",",\"backgroundCover\":0.6,\"backgroundCoverOutside\":0.6,\"videoFillsWindow\":true");
        yield return CheckWindow("equal",1280,720,video,true,0.6f,0.6f);
        yield return Play("0","video",",\"backgroundCover\":0,\"backgroundCoverOutside\":0,\"videoFillsWindow\":true");
        yield return CheckWindow("no-dim",1280,720,video,true,0,0);
        yield return CheckOutline(1280,720);
        yield return CheckOutline(2560,1440);
        yield return Stopped();
        yield return Play("0","image",",\"backgroundCover\":0,\"backgroundCoverOutside\":0,\"videoFillsWindow\":true");
        yield return CheckOutline(1280,720);
        yield return Play("0","image",",\"backgroundCover\":0.2,\"backgroundCoverOutside\":0.75,\"videoFillsWindow\":true");
        yield return CheckWindow("image",1280,720,image,true,0.2f,0.75f);
        yield return CheckWindow("image",720,720,image,true,0.2f,0.75f);
        yield return CheckWindow("image",3840,720,image,true,0.2f,0.75f);
        yield return Stopped();
        yield return MeasureArt();
        Check(Mathf.Abs(ArtBrightness / undimmed - 1) < 0.01f,"Stop returns to the undimmed picture, got " + ArtBrightness / undimmed);
        yield return Play("2","video",",\"backgroundCover\":0.5,\"backgroundCoverOutside\":0.5,\"videoFillsWindow\":true");
        yield return CheckWindow("intro",1280,720,video,true,0.5f,0.5f,true);
        yield return Stopped();
        // During the opening the video is ready but still empty, so the cover must fill the outside.
        yield return Play("2","both",",\"backgroundCover\":0.2,\"backgroundCoverOutside\":0.25,\"videoFillsWindow\":true,\"startAt\":" + DateTime.Now.AddSeconds(5).Ticks);
        Check(GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>().AudioTime < 0,"Opening is checked before the song starts");
        yield return CheckWindow("opening",1280,720,image,true,0.2f,0.25f,true);
        yield return CheckIntroEnd(true);
        while (GameObject.Find("Background").GetComponent<VideoPlayer>().frame < 5) yield return Wait();
        yield return CheckWindow("after-opening",1280,720,video,true,0.2f,0.25f);
        yield return Stopped();
        yield return Play("2","image",",\"backgroundCover\":0.2,\"backgroundCoverOutside\":0.25,\"videoFillsWindow\":true,\"startAt\":" + DateTime.Now.AddSeconds(5).Ticks);
        yield return CheckIntroEnd(false);
        yield return CheckWindow("after-opening-image",1280,720,image,true,0.2f,0.25f);
        yield return Stopped();
        yield return Play("0","touchholds",",\"backgroundCover\":0,\"videoFillsWindow\":false");
        yield return CheckTouchHolds();
        yield return Stopped();
        // An older editor does not send the new fields.
        yield return Play("0","image",",\"backgroundCover\":0.2");
        yield return CheckWindow("old-request",1280,720,image,false,0.2f,1);
        yield return Stopped();
        yield return CheckVideoStart(true);
        yield return Stopped();
        yield return CheckVideoStart(false);
        foreach (IEnumerator step in ScrubSteps()) yield return step;
        foreach (IEnumerator step in TouchSlideSteps()) yield return step;
        foreach (IEnumerator step in SensorSteps()) yield return step;
        foreach (IEnumerator step in MineSteps()) yield return step;
        yield return CheckFireworks();
        yield return CheckBigFirework();
        yield return CheckPart();
        yield return CheckEnding();
        yield return CheckExport();
        yield return CheckGreen();
    }

    // The cover has to fade to black before the video shows, also when the intro runs late: load hitches delay it,
    // but not the song. With the circle only, the intro hides all of that, but not the start of an on-time video.
    private static IEnumerator CheckVideoStart(bool fill)
    {
        string name = fill ? "late-fill" : "circle";
        int rate = Application.targetFrameRate;
        for (IEnumerator send = Send("2",",\"jsonPath\":\"" + Path.Combine(Directory,"both","chart.json").Replace('\\','/') + "\",\"backgroundCover\":0,\"backgroundCoverOutside\":0,\"videoFillsWindow\":" + (fill ? "true" : "false") + ",\"startAt\":" + DateTime.Now.AddSeconds(fill ? 2.5f : 5).Ticks); send.MoveNext();) yield return null;
        AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        VideoPlayer video = GameObject.Find("Background").GetComponent<VideoPlayer>();
        GameObject detail = GameObject.Find("CanvasSongDetail");
        Window = new RenderTexture(1280,720,24);
        if (fill)
        {
            while (clock.AudioTime < 0.5f) yield return null;
            Check(detail.activeInHierarchy && video.frame > 0,"The song starts while the intro still runs");
            for (IEnumerator window = CheckWindow(name,1280,720,0.75f,true,0,0,true); window.MoveNext();) yield return null;
            Window = new RenderTexture(1280,720,24);
            // Slow frames must not skip the black either.
            Application.targetFrameRate = 10;
        }
        yield return null;
        // Right of the middle in the lower half: the cover is brighter than 90 there, and the video is about 190.
        bool black = false, closed = false;
        int limit = Frame + 900;
        for (Color32 pixel = new Color32(); pixel.g < 180 || !black;)
        {
            Camera.main.Render();
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = Window;
            Texture2D image = new Texture2D(1,1,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(fill ? 1150 : 800,180,1,1),0,0);
            pixel = image.GetPixels32()[0];
            RenderTexture.active = active;
            UnityEngine.Object.Destroy(image);
            // With the circle only, the intro covers this place until it opens again.
            closed |= detail == null || pixel.g < 190 && pixel.r > pixel.g + 20;
            bool open = fill || closed && Mathf.Abs(pixel.r - pixel.g) < 9;
            if (open && pixel.g < 4) black = true;
            Check(!open || black || pixel.g < 180,"The " + name + " video waits for the black, got " + pixel.g);
            Check(!open || !black || pixel.g < 4 || pixel.g > 180,"Nothing shows between the black and the " + name + " video, got " + pixel.g);
            if (Frame > limit) throw new Exception("The " + name + " video never showed");
            yield return null;
        }
        Application.targetFrameRate = rate;
    }

    // One visible sprite of a note.
    private struct Shape
    {
        public string Name;
        public Vector3 Position, Angles, Scale;
        public Vector2 Size;
        public Color Color;
        public int Layer, Order;
        public float Turn;
    }

    private static List<Shape> Shapes()
    {
        Transform notes = GameObject.Find("Notes").transform;
        List<Shape> shapes = new List<Shape>();
        foreach (SpriteRenderer sprite in notes.GetComponentsInChildren<SpriteRenderer>())
        {
            if (!sprite.enabled || sprite.forceRenderingOff || sprite.color.a == 0 || sprite.sprite == null || sprite.transform.lossyScale.x < 0.03f || sprite.transform.position.magnitude > 9) continue;
            StarDrop star = sprite.GetComponentInParent<StarDrop>();
            shapes.Add(new Shape { Name = sprite.name + " " + sprite.sprite.name + " " + sprite.sprite.rect.size, Position = sprite.transform.position, Angles = sprite.transform.eulerAngles, Scale = sprite.transform.lossyScale, Size = sprite.size, Color = sprite.color, Layer = SortingLayer.GetLayerValueFromID(sprite.sortingLayerID), Order = sprite.sortingOrder,
                // A play turns stars frame by frame, so it is up to one frame off.
                Turn = star != null ? 180f / 60 / star.rotateSpeed + 1 : 0.2f });
        }
        // The glow of holds.
        foreach (Renderer glow in notes.GetComponentsInChildren<Renderer>())
            if (!(glow is SpriteRenderer) && !(glow is SpriteMask)) shapes.Add(new Shape { Name = glow.name, Position = glow.transform.position });
        foreach (SpriteMask mask in notes.GetComponentsInChildren<SpriteMask>())
            if (mask.enabled) shapes.Add(new Shape { Name = "mask", Position = mask.transform.position, Size = new Vector2(mask.alphaCutoff,0) });
        return shapes;
    }

    private static bool Same(Shape a, Shape b, bool exact)
    {
        return a.Name == b.Name && (a.Position - b.Position).magnitude < 0.005f && (a.Scale - b.Scale).magnitude < 0.005f && (a.Size - b.Size).magnitude < 0.005f
            && Mathf.Abs(Mathf.DeltaAngle(a.Angles.z,b.Angles.z)) <= (exact ? 0.2f : Mathf.Max(a.Turn,b.Turn)) && Mathf.Abs(a.Color.r - b.Color.r) + Mathf.Abs(a.Color.g - b.Color.g) + Mathf.Abs(a.Color.b - b.Color.b) + Mathf.Abs(a.Color.a - b.Color.a) < 0.02f;
    }

    // Both pictures have to show the same sprites, in the same order from back to front.
    private static void Compare(List<Shape> played, List<Shape> scrubbed, string name, bool exact = false)
    {
        List<Shape> left = scrubbed.ToList(), matched = new List<Shape>();
        foreach (Shape shape in played)
        {
            int found = left.FindIndex(other => Same(shape,other,exact));
            if (found < 0) throw new Exception(name + ": scrubbing lacks " + shape.Name + " at " + shape.Position + " angle " + shape.Angles.z + " size " + shape.Size + " scale " + shape.Scale.x + " color " + shape.Color + "; it has " + string.Join(", ",left.Where(o => o.Name == shape.Name).Select(o => o.Position + " angle " + o.Angles.z + " size " + o.Size + " scale " + o.Scale.x + " color " + o.Color).ToArray()));
            matched.Add(left[found]);
            left.RemoveAt(found);
        }
        Check(left.Count == 0,name + " shows the " + played.Count + " sprites of a play" + (left.Count == 0 ? "" : ", but also " + left[0].Name + " at " + left[0].Position));
        for (int i = 0; i < played.Count; i++)
            for (int j = 0; j < played.Count; j++)
                if (played[i].Layer != played[j].Layer ? played[i].Layer < played[j].Layer != matched[i].Layer < matched[j].Layer : played[i].Order < played[j].Order != matched[i].Order < matched[j].Order)
                    throw new Exception(name + ": " + played[i].Name + " and " + played[j].Name + " changed places");
        Check(true,name + " keeps the layers of a play");
        foreach (WifiDrop wifi in Notes().OfType<WifiDrop>())
            Check(Private<GameObject[]>(wifi,"star_slide").Select(star => star.GetComponent<SpriteRenderer>().sortingOrder).Distinct().Count() == 3,name + " keeps the stars of a wifi apart");
    }

    // Shine runs on real time, so every picture is taken in the same moment of it, and without the moving glow of
    // holds. Hit effects do not belong to it.
    private static void Freeze()
    {
        foreach (DestroySelf effect in UnityEngine.Object.FindObjectsOfType<DestroySelf>()) effect.gameObject.SetActive(false);
        foreach (GameObject effect in SceneManager.GetActiveScene().GetRootGameObjects()) if (effect.name.EndsWith("(Clone)")) effect.SetActive(false);
        foreach (Renderer glow in GameObject.Find("Notes").GetComponentsInChildren<Renderer>()) if (!(glow is SpriteRenderer) && !(glow is SpriteMask)) glow.enabled = false;
        foreach (Animator animator in GameObject.Find("Notes").GetComponentsInChildren<Animator>())
        {
            if (!animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) continue;
            animator.speed = 1;
            animator.Play(0,-1,0.25f);
            animator.Update(0);
            animator.speed = 0;
        }
    }

    private static int[] Counts()
    {
        ObjectCounter counter = GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>();
        return new[] {counter.tapCount,counter.holdCount,counter.slideCount,counter.touchCount,counter.breakCount,counter.tapSum,counter.holdSum,counter.slideSum,counter.touchSum,counter.breakSum};
    }

    private static IEnumerator Scrub(float time, string song = null, string settings = ",\"backgroundCover\":0.4")
    {
        string body = "{\"control\":6,\"jsonPath\":\"" + Path.Combine(Directory,song ?? Song,"chart.json").Replace('\\','/') + "\",\"startTime\":" + time.ToString("R",System.Globalization.CultureInfo.InvariantCulture) + ",\"audioSpeed\":1,\"noteSpeed\":7,\"touchSpeed\":7,\"comboStatusType\":1,\"smoothSlideAnime\":" + (Smooth ? "true" : "false") + settings + Settings + "}";
        Task<string> reply = Task.Run(() => new WebClient().UploadString("http://localhost:8013/",body));
        while (!reply.IsCompleted) yield return null;
        // The picture glides there. This runs before the picture of this frame is made, so look at the next one.
        int limit = Frame + 600;
        do yield return null; while (Now() != time && Frame < limit);
        Check(Now() == time,"Scrubbing arrives at " + time + ", now at " + Now() + (reply.IsFaulted ? ", request failed: " + reply.Exception.InnerException : ""));
    }

    private static void Post(float time, string control = "6", string settings = "")
    {
        string body = "{\"control\":" + control + ",\"jsonPath\":\"" + Path.Combine(Directory,"scrub","chart.json").Replace('\\','/') + "\",\"startAt\":" + DateTime.Now.Ticks + ",\"startTime\":" + time.ToString("R",System.Globalization.CultureInfo.InvariantCulture) + ",\"audioSpeed\":1,\"noteSpeed\":7,\"touchSpeed\":7,\"comboStatusType\":1,\"smoothSlideAnime\":true" + settings + "}";
        Task.Run(() => new WebClient().UploadString("http://localhost:8013/",body));
    }

    // Collects the time of every picture until it stands still at the end.
    private static IEnumerator Watch(float end, List<float> times)
    {
        int limit = Frame + 600;
        for (int rest = 0; rest < 10 && Frame < limit;)
        {
            if (times.Count == 0 || Now() != times[times.Count - 1]) times.Add(Now());
            rest = Now() == end ? rest + 1 : 0;
            yield return null;
        }
    }

    private static IEnumerator CheckGlide()
    {
        for (IEnumerator scrub = Scrub(12.9f); scrub.MoveNext();) yield return null;
        foreach (float end in new[] {13.9f,12.9f})
        {
            List<float> times = new List<float>();
            float begin = Time.realtimeSinceStartup;
            Post(end);
            for (IEnumerator watch = Watch(end,times); watch.MoveNext();) yield return null;
            Check(times.Count > 4 && times[times.Count - 1] == end,"The picture glides to " + end + " in " + times.Count + " steps and arrives exactly");
            float[] steps = times.Zip(times.Skip(1),(a,b) => (b - a) * Mathf.Sign(end - 13.4f)).ToArray();
            Check(steps.All(step => step > 0) && steps.Max() < 0.7f,"The picture never jumps or turns back on its way, longest step " + steps.Max());
            Check(Time.realtimeSinceStartup - begin < 0.5f,"The picture arrives soon, after " + (Time.realtimeSinceStartup - begin) + " s with waiting");
        }
        // Far away is a jump.
        List<float> jump = new List<float>();
        Post(20);
        for (IEnumerator watch = Watch(20,jump); watch.MoveNext();) yield return null;
        Check(jump.Count == 2,"A long way is one jump, not " + jump.Count + " pictures");
        // A new position during a glide.
        List<float> turn = new List<float>();
        Post(21);
        for (int limit = Frame + 60; Now() == 20 && Frame < limit;) yield return null;
        Post(19.5f);
        for (IEnumerator watch = Watch(19.5f,turn); watch.MoveNext();) yield return null;
        Check(turn[turn.Count - 1] == 19.5f && turn.All(time => time >= 19.5f && time <= 21),"A new position turns a glide around");
        // A play during a glide.
        Post(20.5f);
        for (int limit = Frame + 60; Now() == 19.5f && Frame < limit;) yield return null;
        for (IEnumerator play = Send("0",",\"jsonPath\":\"" + Path.Combine(Directory,"scrub","chart.json").Replace('\\','/') + "\",\"startTime\":12.9"); play.MoveNext();) yield return null;
        AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        Check(clock.isStart && Now() > 12.8f && Now() < 13.9f && Notes().All(note => note.enabled),"A play ends a glide and starts at its own time, now " + Now());
        // Stop during a glide.
        for (IEnumerator scrub = Scrub(15); scrub.MoveNext();) yield return null;
        Post(16);
        for (int limit = Frame + 60; Now() == 15 && Frame < limit;) yield return null;
        for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
        Check(Notes().Length == 0,"Stop ends a glide");
    }

    // Every slide that the viewer refuses gets a short English text.
    private static void CheckProblems()
    {
        JsonDataLoader loader = UnityEngine.Object.FindObjectOfType<JsonDataLoader>();
        MethodInfo shape = typeof(JsonDataLoader).GetMethod("detectShapeFromText",BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        foreach (string slide in new[] {"1-2","1^5","1v5","1s4","1z4","1w4","1V31","1V21"})
        {
            string text = "";
            try { shape.Invoke(shape.IsStatic ? null : loader,new object[] {slide + "[4:1]"}); }
            catch (TargetInvocationException error) { text = MajdataMineRuntime.Problem(error.InnerException); }
            Check(text.StartsWith("\"" + slide[1] + "\" ") && text.All(c => c < 128),"The text for " + slide + " is English: " + text);
        }
        foreach (string chain in new[] {"组合星星有错误\nSLIDE CHAIN ERROR","组合星星有错误\nwSLIDE CHAIN ERROR"})
            Check(MajdataMineRuntime.Problem(new Exception(chain)).StartsWith("a slide chain "),"The text for a wrong chain is English");
        Check(MajdataMineRuntime.Problem(new IndexOutOfRangeException()) == "this note cannot be read","A system error gets a plain text");
    }

    private static string Message() { return GameObject.Find("ErrText").GetComponent<Text>().text; }

    private static float Now() { return GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>().AudioTime; }

    private static int Objects()
    {
        return Resources.FindObjectsOfTypeAll<GameObject>().Length + Resources.FindObjectsOfTypeAll<Sprite>().Length + Resources.FindObjectsOfTypeAll<Texture2D>().Length + Resources.FindObjectsOfTypeAll<Material>().Length;
    }

    private static string Song = "scrub";
    private static string Settings = "";
    private static float[] Stops = {0.4f,1.6f,1.95f,2.15f,2.4f,3.3f,3.75f,4.75f,5.6f,6.6f,7.45f,8.15f,8.8f,11.7f,12.02f,12.12f,12.35f,12.7f,13.75f,14.9f,15.6f,15.96f,17.3f,18.1f,18.9f,20.3f,21.95f,22.5f,24.6f,25.7f,28.7f,30.8f,31.9f,32.5f,33.8f,36.8f,38.6f,41.2f,41.95f,42.2f,42.45f,42.6f,43.7f,46.7f,48.6f,53,54.02f,63};

    private static IEnumerable<IEnumerator> ScrubSteps()
    {
        foreach (bool smooth in new[] {false,true})
        {
            Smooth = smooth;
            yield return Stopped();
            List<List<Shape>> played = new List<List<Shape>>(), scrubbed = new List<List<Shape>>();
            List<int[]> counts = new List<int[]>();
            List<Color32[]> pictures = new List<Color32[]>();
            List<float> times = new List<float>();
            yield return PlayAndPause(played,counts,pictures,times);
            yield return Stopped();
            yield return CompareAll(played,counts,pictures,times,scrubbed);
            yield return CompareBack(scrubbed,times);
        }
        yield return CheckScroll();
        yield return CheckGlide();
        yield return CheckScrubStates();
        yield return CheckScrubVideo();
        yield return CheckVideoSetting();
    }

    // The real thing to compare with: a play in the fixed steps of a recording, paused at every stop.
    private static IEnumerator PlayAndPause(List<List<Shape>> played, List<int[]> counts, List<Color32[]> pictures, List<float> times)
    {
        Loader = GameObject.Find("DataLoader").GetComponent<JsonDataLoader>();
        AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        FieldInfo start = typeof(AudioTimeProvider).GetField("startTime",BindingFlags.NonPublic|BindingFlags.Instance);
        Loader.noteSpeed = (float)(107.25 / (71.4184491 * Mathf.Pow(7.9975f,-0.985558604f)));
        Loader.touchSpeed = 7;
        Loader.smoothSlideAnime = Smooth;
        GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>().ComboSetActive(true);
        GameObject.Find("BackgroundCover").GetComponent<SpriteRenderer>().color = new Color(0,0,0,0.4f);
        // Hit effects are not part of the comparison.
        GameObject.Find("NoteEffects").transform.position += new Vector3(1000,0);
        ViewerScrub.Load(Path.Combine(Directory,Song,"chart.json"));
        ViewerAutoplay.Avoids = Settings.Contains("avoidMines");
        Loader.LoadJson(File.ReadAllText(Path.Combine(Directory,Song,"chart.json")),0);
        Application.targetFrameRate = -1;
        clock.SetStartTime(0,0,1,true);
        start.SetValue(clock,Time.time + 1);
        foreach (float stop in Stops)
        {
            while (clock.AudioTime < stop) yield return null;
            clock.isStart = false;
            float paused = Time.time;
            yield return null;
            Freeze();
            yield return null;
            Window = new RenderTexture(720,720,24);
            yield return null;
            times.Add(clock.AudioTime);
            played.Add(Shapes());
            counts.Add(Counts());
            pictures.Add(Render(720,720,Song + "-" + stop + "-played"));
            start.SetValue(clock,(float)start.GetValue(clock) + Time.time - paused);
            clock.isStart = true;
        }
        Time.captureFramerate = 0;
        Application.targetFrameRate = 120;
    }

    private static IEnumerator CompareAll(List<List<Shape>> played, List<int[]> counts, List<Color32[]> pictures, List<float> times, List<List<Shape>> scrubbed)
    {
        for (int i = 0; i < times.Count; i++)
        {
            string name = "Scrubbing to " + times[i];
            for (IEnumerator scrub = Scrub(times[i]); scrub.MoveNext();) yield return null;
            Check(Now() == times[i] && !GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>().isStart,name + " stands still");
            Freeze();
            yield return null;
            Window = new RenderTexture(720,720,24);
            yield return null;
            Compare(played[i],Shapes(),name);
            scrubbed.Add(Shapes());
            Check(Counts().SequenceEqual(counts[i]),name + " counts " + string.Join(" ",Counts()) + ", a play " + string.Join(" ",counts[i]));
            Color32[] picture = Render(720,720,Song + "-" + Stops[i] + "-scrubbed");
            int different = 0;
            for (int p = 0; p < picture.Length; p++) if (Mathf.Abs(picture[p].r - pictures[i][p].r) + Mathf.Abs(picture[p].g - pictures[i][p].g) + Mathf.Abs(picture[p].b - pictures[i][p].b) > 60) different++;
            Worst = Mathf.Max(Worst,different);
            if (different > 0) Debug.Log("Picture " + times[i] + ": " + different + " pixels differ");
            // A star head up to one frame off in its turn, see Shapes, makes 2600.
            Check(different < 3000,name + " looks like a paused play, " + different + " pixels differ");
            Check(!Message().StartsWith("Line "),name + " loads without errors");
        }
        Debug.Log("Scrub pictures: " + times.Count + ", most different pixels: " + Worst);
    }

    private static int Worst;

    private static IEnumerator CompareBack(List<List<Shape>> scrubbed, List<float> times)
    {
        for (int i = times.Count - 1; i >= 0; i--)
        {
            for (IEnumerator scrub = Scrub(times[i]); scrub.MoveNext();) yield return null;
            Freeze();
            yield return null;
            Compare(scrubbed[i],Shapes(),"Scrubbing back to " + times[i],true);
        }
    }

    // Scrolls from 12 to 18 and back while something is always on the screen.
    private static IEnumerator CheckScroll()
    {
        for (IEnumerator scrub = Scrub(12.9f); scrub.MoveNext();) yield return null;
        for (int i = 0; i < 5; i++) yield return null;
        int objects = Objects(), fewest = int.MaxValue;
        int[] total = Counts().Skip(5).ToArray();
        for (int i = 1; i <= 200; i++)
        {
            float time = 12.9f + (i <= 100 ? i : 200 - i) * 0.03f;
            for (IEnumerator scrub = Scrub(time); scrub.MoveNext();)
            {
                fewest = Mathf.Min(fewest,Shapes().Count);
                yield return null;
            }
            fewest = Mathf.Min(fewest,Shapes().Count);
            Check(Counts().Skip(5).SequenceEqual(total),"Totals stay the same at step " + i);
        }
        for (int i = 0; i < 5; i++) yield return null;
        Check(fewest > 0,"No frame of the scroll is empty, the emptiest has " + fewest + " sprites");
        Check(Objects() <= objects,"200 steps leave no objects behind: " + objects + " before, " + Objects() + " after");
        Debug.Log("Scroll: fewest sprites " + fewest + ", objects " + objects + " to " + Objects());
    }

    // A request can arrive at any moment of a frame. Here they arrive while the handler looks for one again and again.
    private static IEnumerator CheckScrubArrival()
    {
        for (IEnumerator scrub = Scrub(12.9f); scrub.MoveNext();) yield return null;
        HttpHandler handler = UnityEngine.Object.FindObjectOfType<HttpHandler>();
        FieldInfo waiting = typeof(HttpHandler).GetField("request",BindingFlags.NonPublic|BindingFlags.Instance);
        Action update = (Action)Delegate.CreateDelegate(typeof(Action),handler,typeof(HttpHandler).GetMethod("Update",BindingFlags.NonPublic|BindingFlags.Instance));
        int lost = 0;
        for (int i = 0; i < 300; i++)
        {
            // Too far apart to glide.
            float time = i % 2 == 0 ? 20 : 12.9f;
            string body = "{\"control\":6,\"jsonPath\":\"" + Path.Combine(Directory,Song,"chart.json").Replace('\\','/') + "\",\"startTime\":" + time.ToString("R",System.Globalization.CultureInfo.InvariantCulture) + ",\"noteSpeed\":7,\"touchSpeed\":7,\"comboStatusType\":1}";
            Task arrival = Task.Run(() => { System.Threading.Thread.SpinWait(2000); waiting.SetValue(handler,body); });
            while (!arrival.IsCompleted || (string)waiting.GetValue(handler) != "") for (int k = 0; k < 100; k++) update();
            if (Now() != time) lost++;
            if (i % 10 == 9) yield return null;
        }
        Check(lost == 0,"No scroll request gets lost, " + lost + " of 300 did");
        // While the viewer starts, its scene is not there yet.
        GameObject clock = GameObject.Find("AudioTimeProvider");
        clock.SetActive(false);
        waiting.SetValue(handler,"{\"control\":6,\"jsonPath\":\"" + Path.Combine(Directory,Song,"chart.json").Replace('\\','/') + "\",\"startTime\":20,\"noteSpeed\":7,\"touchSpeed\":7,\"comboStatusType\":1}");
        try { update(); } catch (NullReferenceException) { }
        clock.SetActive(true);
        Check((string)waiting.GetValue(handler) != "","A scroll request waits for the scene");
        update();
        Check((string)waiting.GetValue(handler) == "" && Now() == 20,"A scroll request is drawn when the scene is there, at " + Now());
    }

    private static IEnumerator CheckScrubStates()
    {
        for (IEnumerator scrub = Scrub(-5); scrub.MoveNext();) yield return null;
        Check(Counts().Take(5).Sum() == 0 && Now() == -5,"Scrubbing before the first note counts nothing");
        for (IEnumerator scrub = Scrub(500); scrub.MoveNext();) yield return null;
        Check(Notes().Length == 0 && Counts().Take(5).SequenceEqual(Counts().Skip(5)),"Scrubbing past the last note counts everything");
        for (int i = 0; i < 20; i++) yield return null;
        Check(GameObject.Find("CanvasAllPerfect") == null,"Scrubbing past the end plays no All Perfect");
        for (IEnumerator scrub = Scrub(3,"empty"); scrub.MoveNext();) yield return null;
        Check(Notes().Length == 0 && Counts().Sum() == 0 && Now() == 3,"An empty chart can be scrubbed");
        // A slide with an error shows its message at its own time only, and an edited file is read again.
        for (IEnumerator scrub = Scrub(2.9f,"broken"); scrub.MoveNext();) yield return null;
        Check(Message().StartsWith("Line ") && Message().EndsWith(": \"-\" needs at least one button between its start and its end") && Notes().OfType<TapDrop>().Count() == 1,"A chart with an error shows its other notes: " + Message());
        CheckProblems();
        for (IEnumerator scrub = Scrub(1,"broken"); scrub.MoveNext();) yield return null;
        Check(Message() == "" && Notes().Length == 0,"The message goes away with its note");
        File.WriteAllText(Path.Combine(Directory,"broken","chart.json"),File.ReadAllText(Path.Combine(Directory,"broken","chart.json")).Replace("1-1[","1-5["));
        for (IEnumerator scrub = Scrub(2.9f,"broken"); scrub.MoveNext();) yield return null;
        Check(Message() == "" && Notes().OfType<StarDrop>().Count() == 1,"An edited chart is read again");
        // At its very end a slide has traced all but its last arrow, as in the frame before.
        SlideDrop path = null;
        foreach (float left in new[] {0.0001f,0})
        {
            for (IEnumerator scrub = Scrub(path == null ? 3.2f : path.time + path.LastFor - left,"broken"); scrub.MoveNext();) yield return null;
            path = Notes().OfType<SlideDrop>().Single();
            for (IEnumerator scrub = Scrub(path.time + path.LastFor - left,"broken"); scrub.MoveNext();) yield return null;
            path = Notes().OfType<SlideDrop>().SingleOrDefault();
            Check(path != null && Private<List<GameObject>>(path,"slideBars").Count(bar => bar.activeSelf) <= 5 && path.star_slide.transform.position.magnitude > 4,"A slide is traced at its end, " + left + " s left, " + (path == null ? "but it is gone" : Private<List<GameObject>>(path,"slideBars").Count(bar => bar.activeSelf) + " arrows, star at " + path.star_slide.transform.position));
        }
        for (IEnumerator scrub = Scrub(13.75f); scrub.MoveNext();) yield return null;
        Freeze();
        List<Shape> fresh = Shapes();
        int[] totals = Counts().Skip(5).ToArray();
        // While something plays, after a pause, and after the opening.
        foreach (string control in new[] {"0","3","2"})
        {
            for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
            for (IEnumerator play = Play(control == "2" ? "2" : "0","scrub",",\"backgroundCover\":0.4,\"startTime\":12.9"); play.MoveNext();) yield return null;
            Check(Notes().Any(n => n is TapDrop),"A play has notes before scrubbing (" + control + ")");
            if (control == "3") for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
            for (IEnumerator scrub = Scrub(13.75f); scrub.MoveNext();) yield return null;
            int hits = Hits.Count;
            Check(GameObject.Find("CanvasSongDetail") == null,"Scrubbing ends the opening (" + control + ")");
            for (int i = 0; i < 30; i++) yield return null;
            Freeze();
            Compare(fresh,Shapes(),"Scrubbing after request " + control,true);
            Check(Now() == 13.75f && Counts().Skip(5).SequenceEqual(totals),"Scrubbing stops a play (" + control + ")");
            for (int i = 0; i < 10; i++)
                for (IEnumerator scrub = Scrub(13.75f + i * 0.2f); scrub.MoveNext();) yield return null;
            Check(Hits.Count == hits,"Scrubbing plays no hit effects");
        }
        // The editor stops before it plays again; a play without that must not keep scrubbed notes either.
        foreach (bool stops in new[] {true,false})
        {
            if (stops) for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
            else for (IEnumerator scrub = Scrub(13.75f); scrub.MoveNext();) yield return null;
            for (IEnumerator play = Play("0","scrub",",\"backgroundCover\":0.4"); play.MoveNext();) yield return null;
            Check(Now() > 0 && Now() < 5 && Counts().Skip(5).SequenceEqual(totals) && Notes().All(n => n.enabled),"A play works after scrubbing (stop " + stops + ")");
        }
        for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
        // Plays from the middle get the guides of notes that are already on their way.
        for (IEnumerator play = Send("0",",\"jsonPath\":\"" + Path.Combine(Directory,"scrub","chart.json").Replace('\\','/') + "\",\"startTime\":19.7"); play.MoveNext();) yield return null;
        TapDrop[] running = Notes().OfType<TapDrop>().Where(t => t.speed > 0 && (Now() - t.time) * t.speed + 4.8f > 1.3f && t.time > Now() + 0.05f).ToArray();
        Check(running.Length > 1 && running.All(t => t.tapLine.activeSelf),"A play from the middle shows the guides of " + running.Length + " notes");
        EachLineDrop[] lines = GameObject.Find("Notes").GetComponentsInChildren<EachLineDrop>().Where(l => l.speed > 0 && (Now() - l.time) * l.speed + 4.8f > 1.3f).ToArray();
        Check(lines.Length > 0 && lines.All(l => !l.GetComponent<SpriteRenderer>().forceRenderingOff),"A play from the middle shows its connectors");
    }

    private static bool Smooth;

    private static IEnumerator CheckScrubVideo()
    {
        const string dims = ",\"comboStatusType\":0,\"backgroundCover\":0.2,\"backgroundCoverOutside\":0.6,\"videoFillsWindow\":true";
        foreach (string settings in new[] {dims,dims.Replace("true","false")})
        {
            bool fill = settings == dims;
            float outside = fill ? 0.6f : 1;
            string name = fill ? "scrub-fill-" : "scrub-circle-";
            for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
            for (IEnumerator scrub = Scrub(10,"image",settings); scrub.MoveNext();) yield return null;
            for (IEnumerator window = CheckWindow(name + "image",1280,720,0.75f,fill,0.2f,outside); window.MoveNext();) yield return null;
            // Another song in the same scene.
            for (IEnumerator scrub = Scrub(0,"both",settings); scrub.MoveNext();) yield return null;
            for (int i = 0; i < 60; i++) yield return null;
            for (IEnumerator window = CheckWindow(name + "before-video",1280,720,0.75f,fill,0.2f,outside); window.MoveNext();) yield return null;
            VideoPlayer video = GameObject.Find("Background").GetComponent<VideoPlayer>();
            foreach (float time in new[] {10f,3f,29.9f,100f,0.5f})
            {
                for (IEnumerator scrub = Scrub(time,"both",settings); scrub.MoveNext();) yield return null;
                for (float limit = Time.realtimeSinceStartup + 1; Time.realtimeSinceStartup < limit;) yield return null;
                float wanted = Mathf.Min(time,29.95f) * 30;
                Check(!video.isPlaying && Mathf.Abs(video.frame - wanted) <= 1.5f,"Scrubbing to " + time + " shows video frame " + video.frame + ", expected " + wanted);
                for (IEnumerator window = CheckWindow(name + "video",1280,720,16f / 9,fill,0.2f,outside); window.MoveNext();) yield return null;
            }
            long before = video.frame;
            int rested = 0;
            for (int i = 0; i < 60; i++)
            {
                bool paused = i == 0;
                float shown = Now(), moved = Time.realtimeSinceStartup;
                for (IEnumerator scrub = Scrub(5 + i * 0.05f,"both",settings); scrub.MoveNext();)
                {
                    yield return null;
                    paused |= Time.realtimeSinceStartup - moved > 0.12f;
                    if (Now() == shown) continue;
                    shown = Now();
                    moved = Time.realtimeSinceStartup;
                }
                if (!paused)
                {
                    Check(video.frame == before,"The video rests while the chart scrolls");
                    rested++;
                    continue;
                }
                // The first step comes after a break. When the computer stutters, the video takes that as a break too. Let it arrive.
                for (float limit = Time.realtimeSinceStartup + 1; Time.realtimeSinceStartup < limit;) yield return null;
                before = video.frame;
            }
            Check(rested > 30,"The chart scrolls without a break " + rested + " times");
            for (IEnumerator scrub = Scrub(-1,"both",settings); scrub.MoveNext();) yield return null;
            for (IEnumerator window = CheckWindow(name + "back",1280,720,0.75f,fill,0.2f,outside); window.MoveNext();) yield return null;
        }
        // A play after it starts the video as always, and a scrub after a pause keeps it on the screen.
        for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
        for (IEnumerator play = Play("0","video",dims); play.MoveNext();) yield return null;
        for (IEnumerator window = CheckWindow("play-after-scrub",1280,720,16f / 9,true,0.2f,0.6f); window.MoveNext();) yield return null;
        for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
        for (IEnumerator scrub = Scrub(20,"video",dims); scrub.MoveNext();) yield return null;
        for (IEnumerator window = CheckWindow("scrub-after-pause",1280,720,16f / 9,true,0.2f,0.6f); window.MoveNext();) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        Check(GameObject.Find("Background").GetComponent<VideoPlayer>().frame == 600,"Scrubbing after a pause moves the video");
    }

    // The setting hides the video in a normal play and while scrolling, but not in record mode.
    // Slides from, over and to touch areas, one group every second. VerifyEditor writes this chart.
    private static IEnumerable<IEnumerator> TouchSlideSteps()
    {
        Song = "touchslides";
        Stops = new[] {1.4f,1.9f,2.03f,2.7f,2.97f,3.03f,3.8f,4.03f,4.75f,5.02f,5.8f,6.02f,6.8f,7.02f,7.75f,8.9f,9.02f,9.85f,10.6f,11.02f,11.7f,12.02f,12.9f,13.8f,14.02f,14.98f,15.7f,16.03f,16.9f,17.03f,17.8f,18.02f,18.3f,18.9f,19.02f,19.4f,19.52f,19.9f,20.7f,20.95f,21.02f,21.8f,22.3f,23.2f,23.7f,23.95f,24.4f,24.6f};
        foreach (bool smooth in new[] {false,true})
        {
            Smooth = smooth;
            yield return Stopped();
            List<List<Shape>> played = new List<List<Shape>>(), scrubbed = new List<List<Shape>>();
            List<int[]> counts = new List<int[]>();
            List<Color32[]> pictures = new List<Color32[]>();
            List<float> times = new List<float>();
            yield return PlayAndPause(played,counts,pictures,times);
            yield return Stopped();
            yield return CompareAll(played,counts,pictures,times,scrubbed);
            yield return CompareBack(scrubbed,times);
        }
        yield return CheckTouchSlides();
        yield return CheckScrubArrival();
        yield return Stopped();
    }

    private static Vector3 Touch(float angle, float distance) { return Quaternion.Euler(0,0,angle) * Vector3.right * distance; }

    private static string Parts(GameObject[] fans)
    {
        return string.Join(" ",fans.Take(6).Select(fan => fan.GetComponent<SpriteRenderer>().sprite.name).ToArray());
    }

    private static IEnumerator CheckTouchSlides()
    {
        // The start: five equal parts around the middle of B1, still open.
        for (IEnumerator scrub = Scrub(1.6f); scrub.MoveNext();) yield return null;
        TouchDrop start = Notes().OfType<TouchDrop>().Single();
        Transform[] fans = start.fans.Where((fan,i) => i < 4 || i == 7).Select(fan => fan.transform).ToArray();
        Check((start.transform.position - Touch(67.5f,2.3f)).magnitude < 0.01f && start.startPosition == 1 && start.areaPosition == 'B',"A touch slide starts on its area, " + start.transform.position);
        Check(fans.Length == 5 && fans.All(fan => fan.localPosition.magnitude > 0.35f && Mathf.Abs(fan.localPosition.magnitude - fans[0].localPosition.magnitude) < 0.001f) && fans.Select((fan,i) => Vector3.Angle(fan.localPosition,fans[(i + 1) % 5].localPosition)).All(angle => Mathf.Abs(angle - 72) < 0.1f),"The start has five equal parts");
        Check(fans.All(fan => fan.GetComponent<SpriteRenderer>().sprite.texture == GameObject.Find("Outline").GetComponent<CustomSkin>().Touch.texture),"The start uses the touch picture of the skin");
        float open = fans[0].localPosition.magnitude;
        for (IEnumerator scrub = Scrub(1.99f); scrub.MoveNext();) yield return null;
        Check(Notes().OfType<TouchDrop>().First(t => t.time == 2).fans[0].transform.localPosition.magnitude < open - 0.1f,"The start closes like a touch");
        // The arrows: the first of B1-5 is just behind B1 on the way to button 5, the result text is at the end.
        SlideDrop slide = Notes().OfType<SlideDrop>().First(s => s.timeStar == 2);
        Vector3 from = Touch(67.5f,2.3f), to = Touch(-112.5f,4.8f), first = slide.transform.GetChild(0).position, last = slide.transform.GetChild(slide.transform.childCount - 1).position;
        Check((first - from).magnitude < 0.55f && (last - to).magnitude < 0.55f && Vector3.Angle(last - first,to - from) < 0.1f,"The arrows go from B1 to 5, " + first + " to " + last);
        Vector3 text = Private<GameObject>(slide,"slideOK").transform.position;
        Check((text - to).magnitude > 1.8f && (text - to).magnitude < 2.8f,"The result text is at the end, " + text);
        for (IEnumerator scrub = Scrub(2.501f); scrub.MoveNext();) yield return null;
        slide = Notes().OfType<SlideDrop>().First(s => s.timeStar == 2);
        Check((slide.star_slide.transform.position - from).magnitude < 0.06f,"The star begins at B1, " + slide.star_slide.transform.position);
        // Arrows of one sensor go together.
        Smooth = false;
        List<int> gone = new List<int>();
        for (int i = 0; i <= 24; i++)
        {
            for (IEnumerator scrub = Scrub(2.5f + i * 0.02f); scrub.MoveNext();) yield return null;
            gone.Add(Private<List<GameObject>>(Notes().OfType<SlideDrop>().First(s => s.timeStar == 2),"slideBars").Count(bar => !bar.activeSelf));
        }
        Check(gone.Distinct().Count() == 4 && gone.SequenceEqual(gone.OrderBy(n => n)),"The arrows of B1, C, B5 and A5 disappear in steps: " + string.Join(" ",gone.Distinct().Select(n => n.ToString()).ToArray()));
        // Connectors between notes that come together: only between buttons.
        foreach (var sample in new[] { new { Time = 7f, Lines = 0 }, new { Time = 14f, Lines = 1 }, new { Time = 15f, Lines = 0 } })
        {
            for (IEnumerator scrub = Scrub(sample.Time - 0.02f); scrub.MoveNext();) yield return null;
            int lines = GameObject.Find("Notes").GetComponentsInChildren<EachLineDrop>().Count(l => l.time == sample.Time);
            Check(lines == sample.Lines,"Notes at " + sample.Time + " have " + lines + " connectors");
        }
        // Break touches use their own pictures, also together with other notes and as the start of a slide.
        foreach (float time in new[] {3.97f,16.97f,17.97f,18.97f})
        {
            for (IEnumerator scrub = Scrub(time); scrub.MoveNext();) yield return null;
            NoteDrop[] touches = Notes().Where(n => n.time == Mathf.Round(time) && (n is TouchDrop || n is TouchHoldDrop)).ToArray();
            Check(touches.Length == (time > 18.5f ? 3 : 1),"Break touches at " + time + ": " + touches.Length);
            foreach (NoteDrop note in touches)
            {
                TouchDrop touch = note as TouchDrop;
                string names = Parts(touch != null ? touch.fans : ((TouchHoldDrop)note).fans);
                Check(names == (touch != null ? "touch_break touch_break touch_break touch_break touch_break_point touch_break_border_2" : "touchhold_break touchhold_break touchhold_break touchhold_break touch_break_point touchhold_break_border"),"A break touch at " + time + " uses " + names);
            }
        }
        // Mines have their own pictures, and b has no effect on them.
        const string touchMine = "touch_mine touch_mine touch_mine touch_mine touch_point_mine touch_mine_border_2", holdMine = "touchhold_mine_0 touchhold_mine_1 touchhold_mine_2 touchhold_mine_3 touch_point_mine touchhold_mine_border";
        foreach (var sample in new[] { new { Time = 20f, Touches = 1, Holds = 0, Wifis = 0 }, new { Time = 21f, Touches = 2, Holds = 0, Wifis = 0 }, new { Time = 22f, Touches = 0, Holds = 2, Wifis = 0 }, new { Time = 23f, Touches = 0, Holds = 0, Wifis = 2 } })
        {
            for (IEnumerator scrub = Scrub(sample.Time - 0.03f); scrub.MoveNext();) yield return null;
            string[] touches = Notes().OfType<TouchDrop>().Where(n => n.time == sample.Time).Select(n => Parts(n.fans)).ToArray();
            string[] holds = Notes().OfType<TouchHoldDrop>().Where(n => n.time == sample.Time).Select(n => Parts(n.fans)).ToArray();
            string[] wifis = Notes().OfType<WifiDrop>().Where(n => n.timeStart == sample.Time).Select(n => n.normalSlide[0].name + " " + n.normalSlide[10].name).ToArray();
            Check(touches.Length == sample.Touches && touches.All(n => n == touchMine),"Mine touches at " + sample.Time + " use " + string.Join(", ",touches));
            Check(holds.Length == sample.Holds && holds.All(n => n == holdMine),"Mine touch holds at " + sample.Time + " use " + string.Join(", ",holds));
            Check(wifis.Length == sample.Wifis && wifis.All(n => n == "wifi_mine_0 wifi_mine_10"),"Mine wifi slides at " + sample.Time + " use " + string.Join(", ",wifis));
        }
        // B1 and button 1 are not the same start.
        for (IEnumerator scrub = Scrub(6.99f); scrub.MoveNext();) yield return null;
        StarDrop star = Notes().OfType<StarDrop>().Single(s => s.time == 7 && !s.isNoHead);
        Check(!star.isDouble && star.isEach,"1-4 next to B1-5 is no double star");
        Check(Notes().OfType<TouchDrop>().Single(t => t.time == 7).isEach,"B1-5 next to 1-4 is yellow");
        for (IEnumerator scrub = Scrub(500); scrub.MoveNext();) yield return null;
        Check(string.Join(" ",Counts().Skip(5).Select(n => n.ToString()).ToArray()) == "12 4 20 16 7","The notes are counted, touch slides start with a touch: " + string.Join(" ",Counts().Skip(5).Select(n => n.ToString()).ToArray()));
        // A play from the middle counts what came before. As for button slides, the original viewer counts a running slide as done.
        for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
        for (IEnumerator play = Play("0",Song,",\"startTime\":9.2"); play.MoveNext();) yield return null;
        for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
        int[] counts = Counts();
        for (IEnumerator scrub = Scrub(Now()); scrub.MoveNext();) yield return null;
        Check(new[] {0,1,3,4}.All(i => Counts()[i] == counts[i]) && Counts().Skip(5).SequenceEqual(counts.Skip(5)),"A play from the middle counts like a play from the start: " + string.Join(" ",counts.Select(n => n.ToString()).ToArray()) + ", " + string.Join(" ",Counts().Select(n => n.ToString()).ToArray()));
    }

    private sealed class Burst
    {
        public float Time;
        public float Size;
        public string Places;
    }

    private static int Differ(Color32 a, Color32 b) { return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b); }

    // The fireworks of a paused play, whose clock the check moves by hand.
    private static IEnumerator CheckFireworks()
    {
        const float big = 2, small = 1.35f;
        // Touches start theirs 0.05 seconds after their time. 0.4 seconds later the rays are at their longest.
        Burst[] bursts = {
            new Burst { Time=1.9f,Places="" }, new Burst { Time=2.45f,Size=big,Places="C" }, new Burst { Time=2.96f,Places="" }, new Burst { Time=4.45f,Size=small,Places="B1 B5" },
            new Burst { Time=6.45f,Size=big,Places="B2" }, new Burst { Time=7.05f,Size=big,Places="B6" }, new Burst { Time=9.4f,Places="" }, new Burst { Time=9.9f,Size=big,Places="C" },
            new Burst { Time=12.45f,Size=big,Places="A3" }, new Burst { Time=14.45f,Size=big,Places="D7" }, new Burst { Time=16.45f,Size=big,Places="mine" },
            new Burst { Time=18.45f,Size=big,Places="E3" }, new Burst { Time=19.34f,Size=big,Places="E7" }, new Burst { Time=20.45f,Size=big,Places="C" }, new Burst { Time=23.22f,Size=big,Places="C" },
            // Other touches of the same moment do not count. Two within a tenth of a second do, also the end of a touch hold and a touch.
            new Burst { Time=25.45f,Size=big,Places="E8" }, new Burst { Time=27.45f,Size=small,Places="A7 E7" }, new Burst { Time=29.95f,Size=small,Places="C E3" } };
        foreach (bool avoids in new[] {false,true})
            foreach (bool fills in new[] {false,true})
            {
                for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
                for (IEnumerator play = Play("0","fireworks",",\"backgroundCover\":0.4,\"backgroundCoverOutside\":0.6,\"videoFillsWindow\":" + (fills ? "true" : "false") + ",\"smallFirework\":true,\"avoidMines\":" + (avoids ? "true" : "false")); play.MoveNext();) yield return null;
                for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
                AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
                MeshRenderer picture = GameObject.Find("Fireworks").GetComponent<MeshRenderer>(), outer = GameObject.Find("FireworksOutside").GetComponent<MeshRenderer>();
                Canvas combo = GameObject.Find("CanvasCombo").GetComponent<Canvas>();
                SpriteRenderer dim = GameObject.Find("BackgroundCover").GetComponent<SpriteRenderer>();
                Check(picture.sortingLayerID == combo.sortingLayerID && picture.sortingOrder < combo.sortingOrder,"The combo is in front of the firework");
                Check(SortingLayer.GetLayerValueFromID(picture.sortingLayerID) > SortingLayer.GetLayerValueFromID(dim.sortingLayerID) || picture.sortingLayerID == dim.sortingLayerID && picture.sortingOrder > dim.sortingOrder + 2,"The background and the sensors are behind the firework");
                Window = new RenderTexture(1280,720,24);
                foreach (Burst burst in bursts)
                {
                    // Every note has to appear before it ends.
                    while (clock.AudioTime < burst.Time - 0.2f) { clock.AudioTime += 0.2f; yield return null; }
                    clock.AudioTime = burst.Time;
                    for (int i = 0; i < 3; i++) yield return null;
                    string[] places = burst.Places == "mine" ? avoids ? new string[0] : new[] {"C"} : burst.Places.Split(new[] {' '},StringSplitOptions.RemoveEmptyEntries);
                    string what = "at " + burst.Time + ", avoids mines: " + avoids + ", fills: " + fills;
                    Check(picture.enabled == places.Length > 0,"A firework shows only after its note, " + what);
                    if (places.Length == 0) continue;
                    Vector2[] centers = places.Select(place => MajdataSlidePath.Position(place)).Select(at => new Vector2(at[0],at[1])).ToArray();
                    Bounds wanted = new Bounds(centers[0],Vector2.one * 3.45f * burst.Size);
                    foreach (Vector2 center in centers) wanted.Encapsulate(new Bounds(center,Vector2.one * 3.45f * burst.Size));
                    Check((picture.bounds.min - wanted.min).magnitude < 0.25f && (picture.bounds.max - wanted.max).magnitude < 0.25f,"The firework has its size and place " + what + ": " + picture.bounds + ", expected " + wanted);
                    Color32[] with = Render(1280,720,"firework-" + burst.Time + "-" + fills);
                    picture.forceRenderingOff = outer.forceRenderingOff = true;
                    Color32[] without = Render(1280,720,"firework-off");
                    if (burst.Time == 25.45f)
                    {
                        // The touch at 25.6 is on the place of this firework.
                        Renderer[] next = Notes().OfType<TouchDrop>().Single(t => t.time == 25.6f).GetComponentsInChildren<Renderer>();
                        foreach (Renderer part in next) part.forceRenderingOff = true;
                        Color32[] bare = Render(1280,720,"firework-off-no-note");
                        picture.forceRenderingOff = outer.forceRenderingOff = false;
                        Color32[] behind = Render(1280,720,"firework-no-note");
                        foreach (Renderer part in next) part.forceRenderingOff = false;
                        int covered = 0, over = 0;
                        for (int i = 0; i < with.Length; i++)
                        {
                            // Only the solid parts of the note, where it hides what is behind it.
                            if (Differ(behind[i],bare[i]) < 60 || Differ(without[i],bare[i]) < 60) continue;
                            if (Differ(with[i],without[i]) < 12) covered++;
                            else if (Differ(with[i],behind[i]) < 12) over++;
                        }
                        Check(covered > 80 && over < covered / 20,"The note is in front of the firework " + what + ": " + covered + ", " + over);
                    }
                    picture.forceRenderingOff = outer.forceRenderingOff = false;
                    int inside = 0, outside = 0;
                    for (int i = 0; i < with.Length; i++)
                    {
                        if (Differ(with[i],without[i]) < 24) continue;
                        Vector2 at = new Vector2(i % 1280 - 639.5f,i / 1280 - 359.5f) * 0.015f;
                        Check(centers.Any(center => (at - center).magnitude < 1.9f * burst.Size),"Nothing flashes far from the note " + what + ", " + at);
                        // The letters next to the circle.
                        Check(without[i].g < 250 || at.x < 5.6f,"The texts stay in front " + what + ", " + at);
                        if (at.magnitude > 5.45f) outside++;
                        else inside++;
                    }
                    Check(inside > 1000,"The rays can be seen " + what + ": " + inside);
                    float far = centers.Max(center => center.magnitude) + 1.6f * burst.Size;
                    Check(far < 5.2f ? outside == 0 : far < 6 || outside > 300,"The rays go on outside the circle " + what + ": " + outside);
                }
                // A scrolled picture has the same fireworks, whichever way it is reached.
                string settings = ",\"backgroundCover\":0.4,\"smallFirework\":true,\"avoidMines\":" + (avoids ? "true" : "false");
                foreach (float time in new[] {20.4f,29.9f,27.3f,16.4f,4.3f,1.9f})
                {
                    clock.isStart = false;
                    clock.AudioTime = time;
                    yield return null;
                    yield return null;
                    bool shows = picture.enabled;
                    Vector3[] points = picture.GetComponent<MeshFilter>().sharedMesh.vertices;
                    for (IEnumerator scrub = Scrub(time == 1.9f ? 1 : time - 8,"fireworks",settings); scrub.MoveNext();) yield return null;
                    for (IEnumerator scrub = Scrub(time,"fireworks",settings); scrub.MoveNext();) yield return null;
                    yield return null;
                    Check(picture.enabled == shows && shows == (time != 1.9f && !(avoids && time == 16.4f)),"Scrolling shows a firework like a play at " + time + ", avoids mines: " + avoids + ": " + picture.enabled + ", " + shows);
                    Vector3[] scrolled = picture.GetComponent<MeshFilter>().sharedMesh.vertices;
                    Check(!shows || points.Length == scrolled.Length && points.Zip(scrolled,(a,b) => (a - b).magnitude).Max() < 0.001f,"The scrolled firework has the shape of the played one at " + time);
                }
            }
    }

    // The one with rays over the whole circle.
    private static IEnumerator CheckBigFirework()
    {
        foreach (bool fills in new[] {false,true})
        {
            for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
            string settings = ",\"avoidMines\":true,\"backgroundCover\":0.4,\"backgroundCoverOutside\":0.6,\"videoFillsWindow\":" + (fills ? "true" : "false");
            for (IEnumerator play = Play("0","fireworks",settings); play.MoveNext();) yield return null;
            for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
            AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
            ViewerFirework firework = GameObject.Find("Fireworks").GetComponent<ViewerFirework>();
            MeshRenderer picture = firework.GetComponent<MeshRenderer>(), outer = GameObject.Find("FireworksOutside").GetComponent<MeshRenderer>();
            Window = new RenderTexture(1280,720,24);
            // The firework of C starts at 2.05, two start at 4.05, that of A3 at 12.05. The one at 16.05 is from an avoided mine.
            foreach (float time in new[] {2,2.1f,2.45f,3.1f,3.2f,4.45f,12.45f,16.45f})
            {
                while (clock.AudioTime < time - 0.2f) { clock.AudioTime += 0.2f; yield return null; }
                clock.AudioTime = time;
                for (int i = 0; i < 3; i++) yield return null;
                string what = "at " + time + ", fills: " + fills;
                Check(picture.enabled == (time != 2 && time != 3.2f && time != 16.45f) && !outer.enabled,"A big firework shows after its note " + what);
                if (!picture.enabled) continue;
                Color32[] with = Render(1280,720,"big-firework-" + time + "-" + fills);
                picture.forceRenderingOff = true;
                Color32[] without = Render(1280,720,"big-firework-off");
                picture.forceRenderingOff = false;
                int[] around = new int[8];
                int middle = 0;
                for (int i = 0; i < with.Length; i++)
                {
                    if (Differ(with[i],without[i]) < 24) continue;
                    Vector2 at = new Vector2(i % 1280 - 639.5f,i / 1280 - 359.5f);
                    Check(at.magnitude < 362,"The big firework ends at the circle " + what + ", " + at);
                    if (at.magnitude > 250) around[(int)((Mathf.Atan2(at.y,at.x) / Mathf.PI + 1) * 3.999f)]++;
                    else if (at.magnitude > 60 && at.magnitude < 100) middle++;
                }
                if (time == 2.1f) Check(middle > 10000,"It starts with a light in the middle: " + middle);
                else if (time == 3.1f) Check(middle == 0,"The middle opens at the end: " + middle);
                // From A3 they do not reach the other side.
                else Check((time == 12.45f ? around.Max() : around.Min()) > 2000,"The rays fill the circle " + what + ": " + string.Join(" ",around.Select(n => n.ToString()).ToArray()));
                if (time != 4.45f) continue;
                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 50; i++) firework.SendMessage("LateUpdate");
                Check(watch.ElapsedMilliseconds < 50 * 8,"Two big fireworks take " + watch.ElapsedMilliseconds / 50f + " ms in a picture");
                File.AppendAllText(Path.Combine(Directory,"firework-time.txt"),watch.ElapsedMilliseconds / 50f + " ms\r\n");
                Vector3[] played = picture.GetComponent<MeshFilter>().sharedMesh.vertices;
                // A scrolled picture has the same rays, and the setting switches them.
                foreach (bool small in new[] {false,true,false})
                {
                    for (IEnumerator scrub = Scrub(1,"fireworks",settings); scrub.MoveNext();) yield return null;
                    for (IEnumerator scrub = Scrub(time,"fireworks",settings + ",\"smallFirework\":" + (small ? "true" : "false")); scrub.MoveNext();) yield return null;
                    yield return null;
                    Vector3[] scrolled = picture.GetComponent<MeshFilter>().sharedMesh.vertices;
                    bool same = played.Length == scrolled.Length && played.Zip(scrolled,(a,b) => (a - b).magnitude).Max() < 0.02f;
                    Check(same == !small && outer.enabled == small,"Scrolling shows the chosen firework, small: " + small);
                }
                // A newer firework takes the place of both. It stays in this chart, so only the last round adds it.
                if (!fills) continue;
                ViewerFirework.Add(time - 0.1f,MajdataSlidePath.Position("E3"),false);
                yield return null;
                Vector3[] newer = picture.GetComponent<MeshFilter>().sharedMesh.vertices;
                float[] place = MajdataSlidePath.Position("E3");
                Check(((Vector2)(newer[0] + newer[3]) / 2 - new Vector2(place[0],place[1])).magnitude < 0.01f,"Only the newest big firework shows");
            }
        }
    }

    // Green outside the circle, and nothing else changes.
    private static IEnumerator CheckGreen()
    {
        const string dims = ",\"smallFirework\":true,\"backgroundCover\":0.4,\"backgroundCoverOutside\":0.6,\"videoFillsWindow\":";
        foreach (bool fills in new[] {false,true})
            foreach (bool scrolls in new[] {false,true})
            {
                Color32[] black = null;
                foreach (string green in new[] {"false","true"})
                {
                    for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
                    string settings = dims + (fills ? "true" : "false") + ",\"greenOutside\":" + green;
                    for (IEnumerator show = scrolls ? Scrub(12.45f,"fireworks",settings) : Play("0","fireworks",settings); show.MoveNext();) yield return null;
                    if (!scrolls)
                    {
                        for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
                        AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
                        // The firework of A3 goes past the circle.
                        while (clock.AudioTime < 12.25f) { clock.AudioTime += 0.2f; yield return null; }
                        clock.AudioTime = 12.45f;
                    }
                    Window = new RenderTexture(1280,720,24);
                    for (int i = 0; i < 3; i++) yield return null;
                    Color32[] pixels = Render(1280,720,"green-" + green + "-" + fills + "-" + scrolls);
                    if (black == null) { black = pixels; continue; }
                    string what = "fills: " + fills + ", scrolls: " + scrolls;
                    int keyed = 0, outlined = 0;
                    float[] place = MajdataSlidePath.Position("A3");
                    Vector2 hit = new Vector2(place[0],place[1]) / 0.015f;
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        float x = i % 1280 - 639.5f, y = i / 1280 - 359.5f, radius = Mathf.Sqrt(x * x + y * y);
                        // The smooth edge of the circle mixes both sides.
                        if (Mathf.Abs(radius - 360) < 3) continue;
                        // The hit effects of a play move by themselves. The window buttons are not in a video.
                        if (!scrolls && (radius < 95 || (new Vector2(x,y) - hit).magnitude < 95) || x > 290 && x < 380 && y > 245) continue;
                        bool texts = x > 370 && y < 40 || x < -140 && y < -290;
                        bool same = Mathf.Abs(pixels[i].r - black[i].r) + Mathf.Abs(pixels[i].g - black[i].g) + Mathf.Abs(pixels[i].b - black[i].b) < 12;
                        if (fills || radius < 360) Check(same,"Green changes nothing here, " + what + ", " + x + "," + y);
                        else if (pixels[i].r < 3 && pixels[i].g > 252 && pixels[i].b < 3) keyed++;
                        else
                        {
                            Check(texts,"Everything outside except the texts is green, " + what + ", " + x + "," + y + ": " + pixels[i]);
                            if (pixels[i].g < 40) outlined++;
                        }
                    }
                    Check(fills || keyed > 400000 && outlined > 3000,"The outside is green and the texts keep their outline, " + what + ": " + keyed + ", " + outlined);
                }
                for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
                Check(!ViewerBackground.IsGreen(),"Stop ends the green, as it ends the other settings");
            }
    }

    // The first picture of a part shows what a play from the beginning shows at that time, also long notes that began much earlier.
    private static IEnumerator CheckPart()
    {
        const float from = 12.5f;
        List<Shape> played = null;
        string counts = null;
        foreach (bool part in new[] {false,true})
        {
            for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
            Window = null;
            string settings = ",\"backgroundCover\":0.4,\"avoidMines\":true";
            if (part) for (IEnumerator record = Send("5",",\"jsonPath\":\"" + Path.Combine(Directory,"long","chart.json").Replace('\\','/') + "\",\"startTime\":12.5,\"exportEnd\":14,\"exportHeight\":720,\"exportRate\":60" + settings); record.MoveNext();) yield return null;
            else for (IEnumerator play = Play("0","long",settings); play.MoveNext();) yield return null;
            AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
            if (!part)
            {
                for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
                while (clock.AudioTime < from - 0.1f) { clock.AudioTime += 0.1f; yield return null; }
            }
            int limit = Frame + 3000;
            while (part && clock.AudioTime < from - 0.05f)
            {
                if (Frame > limit) throw new Exception("The part never started");
                yield return null;
            }
            clock.isStart = false;
            clock.AudioTime = from;
            for (int i = 0; i < 3; i++) yield return null;
            Freeze();
            ObjectCounter counter = GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>();
            string now = counter.tapCount + " " + counter.holdCount + " " + counter.slideCount + " " + counter.touchCount + " " + counter.breakCount + " of " + counter.tapSum + " " + counter.holdSum + " " + counter.slideSum + " " + counter.touchSum + " " + counter.breakSum + ", combo " + ViewerAutoplay.Combo(counter.tapCount + counter.holdCount + counter.slideCount + counter.touchCount + counter.breakCount);
            Check(GameObject.Find("Fireworks").GetComponent<MeshRenderer>().enabled,"The firework before the part is still there");
            if (!part)
            {
                played = Shapes();
                counts = now;
                Check(Notes().Count(note => note.time < 6) == 5,"Five long notes run: " + Notes().Count());
                Check(ViewerAutoplay.Combo(100) < 100,"The mine before the part was touched: " + counts);
                continue;
            }
            Check(now == counts,"A part has the counts of a play: " + now + ", expected " + counts);
            Compare(played,Shapes(),"The first picture of a part");
        }
        for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
    }

    // ALL PERFECT at the end of a song ended the recording before the video had all of its pictures.
    private static IEnumerator CheckEnding()
    {
        for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
        Window = null;
        string folder = Path.Combine(Directory,"long");
        for (IEnumerator record = Send("5",",\"jsonPath\":\"" + Path.Combine(folder,"chart.json").Replace('\\','/') + "\",\"startTime\":20,\"exportHeight\":720,\"exportRate\":30,\"avoidMines\":false"); record.MoveNext();) yield return null;
        bool perfect = false, ended = false;
        int made = 0, wanted = 100, limit = Frame + 3000;
        while (made < wanted - 15)
        {
            GameObject canvas = GameObject.Find("CanvasAllPerfect");
            perfect |= canvas != null;
            ended |= perfect && (canvas == null || canvas.GetComponentsInChildren<DestroySelf>().Any(end => end.ifStopRecording));
            string[] parts = ViewerExport.Reply().Split('/');
            Check(parts.Length == 2,"The export goes on after ALL PERFECT, at " + Now() + ", " + made + " of " + wanted);
            made = int.Parse(parts[0]);
            wanted = int.Parse(parts[1]);
            if (Frame > limit) throw new Exception("The export never ended");
            yield return null;
        }
        Check(perfect && ended && File.Exists(Path.Combine(folder,"out.tmp.mp4")),"ALL PERFECT was over before the end of the video: " + perfect + ", " + ended);
        for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
    }

    // Starts exports and cancels them. A finished one would open a folder on the screen.
    private static IEnumerator CheckExport()
    {
        string folder = Path.Combine(Directory,"fireworks"), video = Path.Combine(folder,"out.mp4"), unfinished = Path.Combine(folder,"out.tmp.mp4");
        File.WriteAllText(video,"old video");
        int width = Screen.width, before = Screen.height;
        Screen.SetResolution(1281,721,false);
        for (int i = 0; i < 10; i++) yield return null;
        Check(Screen.width == 1281 && Screen.height == 721,"The window has odd numbers: " + Screen.width + "x" + Screen.height);
        foreach (int height in new[] {0,720,1080})
        {
            int rate = height == 720 ? 30 : 60;
            for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
            Window = null;
            Check(ViewerExport.Reply() == "Hello!!!","No export is running");
            for (IEnumerator record = Send("5",",\"jsonPath\":\"" + Path.Combine(folder,"chart.json").Replace('\\','/') + "\",\"startTime\":2,\"exportEnd\":22,\"exportHeight\":" + height + ",\"exportRate\":" + rate); record.MoveNext();) yield return null;
            RenderTexture shot = Camera.main.targetTexture;
            Check(shot != null && shot.height == (height > 0 ? height : Screen.height & ~1) && shot.width == (height > 0 ? height * 16 / 9 : Screen.width & ~1),"The video has its own size: " + (shot == null ? "none" : shot.width + "x" + shot.height));
            Check(Time.captureFramerate == rate,"The video has its own frame rate: " + Time.captureFramerate);
            int made = 0;
            for (float limit = Time.realtimeSinceStartup + 20; made < 20 && Time.realtimeSinceStartup < limit;)
            {
                Task<string> reply = Task.Run(() => new WebClient().UploadString("http://localhost:8013/","{\"control\":7}"));
                while (!reply.IsCompleted) yield return null;
                string[] parts = reply.Result.Trim().Split('/');
                Check(parts.Length == 2 && parts[1] == (20 * rate).ToString() && int.Parse(parts[0]) >= made,"The viewer tells how far the export is: " + reply.Result);
                made = int.Parse(parts[0]);
            }
            Check(made >= 20 && File.Exists(unfinished),"Pictures are made: " + made);
            for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
            Check(!File.Exists(unfinished) && File.ReadAllText(video) == "old video","A cancelled export leaves only the video before");
            Check(ViewerExport.Reply() == "Hello!!!" && Time.captureFramerate == 0 && Camera.main.targetTexture == null,"After an export the viewer is as before");
        }
        Screen.SetResolution(width,before,false);
        for (int i = 0; i < 10; i++) yield return null;
    }

    private static IEnumerable<IEnumerator> SensorSteps()
    {
        CheckPresses();
        CheckWays();
        yield return CheckStars("sensors");
        yield return Stopped();
        yield return CheckStars("touchslides");
        yield return Stopped();
        yield return CheckOverlay();
        yield return Stopped();
        yield return CheckSleep();
        yield return Stopped();
        yield return CheckHeldGlow();
        yield return Stopped();
        yield return CheckEarlyStop();
    }

    private static string Named(IEnumerable<int> sensors) { return string.Join(" ",sensors.OrderBy(i => i).Select(i => MajdataSlidePath.Sensors[i]).ToArray()); }
    private static IEnumerable<int> Held(float time) { return ViewerAutoplay.Plan.Held(time,false).Select((held,i) => held ? i : -1).Where(i => i >= 0); }

    private static void CheckPresses()
    {
        ViewerScrub.Load(Path.Combine(Directory,"broken","chart.json"));
        ViewerScrub.Load(Path.Combine(Directory,"presses","chart.json"));
        // Shortly after the start of a group, later, and while its slide runs.
        string[][] wanted = { new[] {"A1","",""}, new[] {"A2","A2",""}, new[] {"B3","",""}, new[] {"C","C",""}, new[] {"","",""}, new[] {"","",""}, new[] {"","",""}, new[] {"","",""}, new[] {"","",""}, new[] {"D3 E2","",""}, new[] {"A1","",""}, new[] {"","","C"} };
        for (int i = 0; i < wanted.Length; i++)
            for (int k = 0; k < 3; k++)
                Check(Named(Held(2 + i + new[] {0.06f,0.2f,0.75f}[k])) == wanted[i][k],"Group " + i + " holds \"" + wanted[i][k] + "\", got \"" + Named(Held(2 + i + new[] {0.06f,0.2f,0.75f}[k])) + "\"");
        Check(!Held(1.99f).Any() && !Held(100).Any(),"Nothing is held outside the chart");
    }

    // The points between which the viewer moves the star of a button slide: the start and then every arrow.
    private static Vector2[] Way(MajdataSlidePath.Segment part)
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
        JsonDataLoader loader = GameObject.Find("DataLoader").GetComponent<JsonDataLoader>();
        string shape = (string)typeof(JsonDataLoader).GetMethod("detectShapeFromText",Hidden).Invoke(loader,new object[] {part.From + part.Shape + part.Via + part.To});
        bool mirrored = shape.StartsWith("-");
        Transform model = loader.slidePrefab[(int)((IDictionary)typeof(JsonDataLoader).GetField("SLIDE_PREFAB_MAP",Hidden).GetValue(null))[shape.TrimStart('-')]].transform;
        Quaternion turn = Quaternion.Euler(0,0,-45 * (mirrored ? part.Position : part.Position - 1));
        float[] start = MajdataSlidePath.Position(part.From);
        // The last child is the result text.
        return new[] {new Vector2(start[0],start[1])}.Concat(Enumerable.Range(0,model.childCount - 1).Select(i => model.GetChild(i).localPosition).Select(at => (Vector2)(turn * new Vector3(mirrored ? -at.x : at.x,at.y)))).ToArray();
    }

    // The editor has no slide models, so the ways in Autoplay.cs must say the same as those of the viewer.
    private static void CheckWays()
    {
        Dictionary<string,string> shapes = new Dictionary<string,string> { {"-","34567"}, {"v","1234678"}, {"^","234678"}, {"<","12345678"}, {">","12345678"}, {"p","12345678"}, {"q","12345678"}, {"pp","12345678"}, {"qq","12345678"}, {"s","5"}, {"z","5"}, {"V3","5678"}, {"V7","2345"} };
        int checkedWays = 0;
        for (int start = 1; start <= 8; start++)
            foreach (KeyValuePair<string,string> shape in shapes)
                foreach (char to in shape.Value)
                {
                    Func<char,string> button = steps => ((start + steps - '0' - 2) % 8 + 1).ToString();
                    string text = start + (shape.Key[0] == 'V' ? "V" + button(shape.Key[1]) : shape.Key) + button(to);
                    // One second for each of 200 steps.
                    MajdataSlidePath.Segment part = MajdataSlidePath.GetSegments(text + "[0##200]",0,200,120).Single();
                    Vector2[] way = Way(part);
                    MajdataAutoplay.Press[] presses = MajdataAutoplay.Way(part).ToArray();
                    Check(presses[0].From == 0 && presses.Last().To == 200,text + " is held all the way");
                    for (int i = 0; i <= 200; i++)
                    {
                        float place = (way.Length - 1) * i / 200f;
                        int from = Mathf.Min((int)place,way.Length - 2);
                        Vector2 at = Vector2.Lerp(way[from],way[from + 1],place - from);
                        int sensor = MajdataSlidePath.Closest(at.x,at.y);
                        Check(presses.Any(press => press.Sensor == sensor && i >= press.From - 1 && i <= press.To + 1),text + " at step " + i + " is over " + MajdataSlidePath.Sensors[sensor]);
                    }
                    checkedWays++;
                }
        Debug.Log("Compared " + checkedWays + " slides");
    }

    private static string List() { return Private<Text>(GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>(),"table").text; }

    private static IEnumerable<IEnumerator> MineSteps()
    {
        Song = "mines";
        Smooth = true;
        Stops = new[] {1.5f,1.95f,2.5f,3.4f,4.2f,5.04f,5.3f,6.6f,7.5f,7.95f,9.2f,9.55f,9.8f,11.7f,13.7f,14.8f,15.3f,16.8f,18.7f,19.75f,20.9f,21.2f,22f};
        foreach (string settings in new[] {"",",\"avoidMines\":true"})
        {
            Settings = settings;
            yield return Stopped();
            if (settings != "")
            {
                List<List<Shape>> played = new List<List<Shape>>(), scrubbed = new List<List<Shape>>();
                List<int[]> counts = new List<int[]>();
                List<Color32[]> pictures = new List<Color32[]>();
                List<float> times = new List<float>();
                yield return PlayAndPause(played,counts,pictures,times);
                yield return Stopped();
                yield return CompareAll(played,counts,pictures,times,scrubbed);
            }
            yield return CheckMineList();
            yield return Stopped();
            yield return CheckMinePlay(0);
            yield return Stopped();
        }
        // From the middle, all notes before count as hit or avoided, and the combo starts after the last miss.
        yield return CheckMinePlay(8.5f);
        Settings = "";
        yield return Stopped();
    }

    private static IEnumerator CheckMineList()
    {
        bool avoids = Settings != "";
        for (IEnumerator scrub = Scrub(500); scrub.MoveNext();) yield return null;
        yield return null;
        string wanted = "TAP: 7 / 7\nHOD: 1 / 1\nSLD: 2 / 2\nTOH: 0 / 0\nBRK: 1 / 1\nMIN: " + (avoids ? 13 : 17) + " / 17\nALL: " + (avoids ? 24 : 28) + " / 28";
        Text list = Private<Text>(GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>(),"table");
        Check(list.cachedTextGenerator.lineCount == 7,"All lines of the list are drawn: " + list.cachedTextGenerator.lineCount);
        Check(List() == wanted,"The list of counts is " + List().Replace("\n",", "));
        Check(ViewerAutoplay.Combo(avoids ? 24 : 28) == (avoids ? 10 : 28),"The combo starts again after a miss: " + ViewerAutoplay.Combo(28));
    }

    // Whether the effect of a touch shows at a button.
    private static bool HasEffect(int button)
    {
        float[] place = MajdataSlidePath.Position("A" + button);
        Vector2 at = new Vector2(place[0],place[1]).normalized * 4.8f;
        return UnityEngine.Object.FindObjectsOfType<DestroySelf>().Any(effect => effect.name == "TouchEffect(Clone)" && ((Vector2)effect.transform.position - at).magnitude < 0.1f);
    }

    // Follows a real play, and writes down what happens to the mines.
    private static IEnumerator CheckMinePlay(float from)
    {
        bool avoids = Settings != "";
        for (IEnumerator play = Play("0",Song,",\"startTime\":" + from + ",\"backgroundCover\":0.4" + Settings); play.MoveNext();) yield return null;
        // The viewer only turns this on for an opening or an export.
        PlayAllPerfect perfect = GameObject.Find("Notes").GetComponent<PlayAllPerfect>();
        perfect.enabled = true;
        List<string> happened = new List<string>();
        List<float> late = new List<float>();
        // The mine on C ends 0.05 seconds after its time, like every touch.
        float[] due = avoids ? new[] {3.5f,6.82f,10,14}.Where(time => time > from).ToArray() : new float[0];
        HashSet<int> seen = new HashSet<int>();
        HashSet<string> captured = new HashSet<string>();
        List<float> lit = new List<float>();
        bool faded = false, waits = false;
        SortedSet<string> followed = new SortedSet<string>();
        while (Now() < 22)
        {
            foreach (NoteLongDrop path in Notes().OfType<NoteLongDrop>().Where(n => (n is SlideDrop || n is WifiDrop) && MajdataMineRuntime.IsMine(n) && Now() > n.time + n.LastFor / 2))
            {
                if (path.transform.Cast<Transform>().Any(arrow => !arrow.gameObject.activeSelf)) followed.Add(path.time.ToString("0.0"));
                waits |= Now() > path.time + path.LastFor + 0.1f;
            }
            foreach (Transform miss in GameObject.Find("Notes").transform.Cast<Transform>().Where(t => t.name == "Miss"))
                if (seen.Add(miss.GetInstanceID()))
                {
                    if (late.Count < due.Length) late.Add(Now() - due[late.Count]);
                    happened.Add("miss " + MajdataSlidePath.Sensors[MajdataSlidePath.Closest(miss.position.x * 1.05f,miss.position.y * 1.05f)]);
                }
            foreach (HoldDrop hold in Notes().OfType<HoldDrop>().Where(h => h.time == 9 && Now() > 9.05f && Now() < 9.95f)) if (hold.holdEffect.activeInHierarchy) lit.Add(Now());
            if (Now() > 2.02f && Now() < 2.1f && HasEffect(1) != !avoids) happened.Add("effect on button 1 at " + Now());
            faded |= GameObject.Find("Notes").GetComponentsInChildren<ViewerFade>().Any();
            foreach (float at in new[] {2.06f,3.6f,6.9f,14.1f})
                if (Now() > at && Now() < at + 0.1f && captured.Add(at.ToString()))
                {
                    Window = new RenderTexture(1280,720,24);
                    yield return null;
                    Render(1280,720,"mines-" + (avoids ? "avoid-" : "off-") + at);
                }
            yield return null;
        }
        string misses = avoids ? from > 0 ? "miss A6,miss A6" : "miss A2,miss C,miss A6,miss A6" : "";
        Check(string.Join(",",happened.ToArray()) == misses,"What the mines do from " + from + ": " + string.Join(",",happened.ToArray()));
        Check(late.All(time => time > -0.001f && time < 0.15f),"The mines go off on time, late by " + string.Join(" ",late.Select(time => time.ToString("0.000")).ToArray()));
        Check(lit.Count > 0 && (avoids ? lit.Min() > 9.48f && lit.Max() < 9.65f : lit.Min() < 9.2f && lit.Max() > 9.8f),"A mine hold is lit from " + lit.DefaultIfEmpty().Min() + " to " + lit.DefaultIfEmpty().Max());
        Check(faded == avoids,"Avoided mines fade out");
        Check(string.Join(" ",followed.ToArray()) == (avoids ? "13.5" : "11.5 13.5 18.5 19.5 20.5 21.0"),"Only mine slides that the player follows lose their arrows: " + string.Join(" ",followed.ToArray()));
        Check(waits == avoids,"The first arrows of an avoided chain wait for its end");
        Check(Private<GameObject>(perfect,"Allperfect").activeSelf == !avoids,"ALL PERFECT only shows when no mine went off");
        Check(!GameObject.Find("Notes").GetComponentsInChildren<ViewerFade>().Any() && Notes().Length == 0,"Nothing is left at the end");
        int[] counts = Counts();
        Check(counts.Take(5).Sum() == (avoids ? 24 : 28) && ViewerAutoplay.Combo(counts.Take(5).Sum()) == (avoids ? 10 : 28),"The counts after a play from " + from + ": " + List().Replace("\n",", ") + ", combo " + ViewerAutoplay.Combo(counts.Take(5).Sum()));
        for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
    }

    // A slide holds the sensor that is closest to its star, in every picture of a play.
    private static IEnumerator CheckStars(string song)
    {
        ViewerScrub.Load(Path.Combine(Directory,song,"chart.json"));
        AudioTimeProvider clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        Loader = GameObject.Find("DataLoader").GetComponent<JsonDataLoader>();
        Loader.LoadJson(File.ReadAllText(Path.Combine(Directory,song,"chart.json")),0);
        Application.targetFrameRate = -1;
        clock.SetStartTime(0,0,1,true);
        typeof(AudioTimeProvider).GetField("startTime",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(clock,Time.time);
        int stars = 0;
        HashSet<int> used = new HashSet<int>();
        Vector2[] middles = MajdataSlidePath.Sensors.Select(sensor => { float[] at = MajdataSlidePath.Position(sensor); return new Vector2(at[0],at[1]); }).ToArray();
        while (true)
        {
            yield return null;
            if (Notes().Length == 0) break;
            float now = clock.AudioTime;
            HashSet<int> under = new HashSet<int>();
            List<Vector2> places = new List<Vector2>();
            foreach (NoteLongDrop slide in Notes().OfType<NoteLongDrop>().Where(n => n is SlideDrop || n is WifiDrop).Where(n => n.isActiveAndEnabled && now > n.time - 0.001f && now < n.time + n.LastFor && !MajdataMineRuntime.IsMine(n)))
                foreach (GameObject star in slide is SlideDrop ? new[] { ((SlideDrop)slide).star_slide } : Private<GameObject[]>(slide,"star_slide"))
                {
                    places.Add(star.transform.position);
                    under.Add(MajdataSlidePath.Closest(star.transform.position.x,star.transform.position.y));
                }
            stars += under.Count;
            used.UnionWith(under);
            // Where sensors meet, two are almost equally close.
            Func<Vector2,int,bool> close = (star,sensor) => (star - middles[sensor]).magnitude < middles.Min(middle => (star - middle).magnitude) + 0.05f;
            int[] near = Held(now - 0.01f).Union(Held(now)).Union(Held(now + 0.01f)).ToArray(), sure = Held(now - 0.01f).Intersect(Held(now)).Intersect(Held(now + 0.01f)).ToArray();
            Check(places.All(star => near.Any(sensor => close(star,sensor))),song + " at " + now + ": stars are over " + Named(under) + ", held are " + Named(near));
            // Taps and touches at the start of the group hold theirs for a moment.
            if (now % 1 > 0.55f && now % 1 < 0.95f) Check(sure.All(sensor => places.Any(star => close(star,sensor))),song + " at " + now + ": held are " + Named(sure) + ", stars are over " + Named(under));
            if (now > 200) throw new Exception(song + " does not end, left: " + Notes()[0].name);
        }
        Check(stars > 400 && used.Count > 20,song + " has stars in " + stars + " places over " + used.Count + " sensors");
        Time.captureFramerate = 0;
        Application.targetFrameRate = 120;
    }

    private static IEnumerator CheckOverlay()
    {
        Song = "sensors";
        List<Color32[]> pictures = new List<Color32[]>();
        foreach (string settings in new[] {"",",\"showSensors\":true",",\"showSensors\":false"})
            foreach (float time in new[] {2.05f,2.75f,38.8f})
            {
                for (IEnumerator scrub = Scrub(time,null,",\"backgroundCover\":0.4" + settings); scrub.MoveNext();) yield return null;
                Freeze();
                yield return null;
                Window = new RenderTexture(720,720,24);
                yield return null;
                pictures.Add(Render(720,720,"sensors-" + pictures.Count));
                ViewerSensors overlay = UnityEngine.Object.FindObjectOfType<ViewerSensors>();
                Check(overlay != null == settings.Contains("true"),"The sensors show only when they are on");
                if (overlay == null) continue;
                bool[] lit = overlay.GetComponentsInChildren<MeshRenderer>().Skip(1).Select(sensor => sensor.enabled).ToArray();
                bool[] held = ViewerAutoplay.Plan.Held(time,false);
                Check(held.Any(on => on) && held.Select((on,i) => !on || lit[i]).All(right => right),"The held sensors are lit at " + time);
                Check(lit.Select((on,i) => !on || held[i] || ViewerAutoplay.Plan.Presses.Any(p => p.Sensor == i && p.To <= time && p.To > time - 0.3f)).All(right => right),"Other sensors are only lit while they fade out at " + time);
            }
        // The combo covers C. The light of a touch gets weaker after it, in a play and while scrolling. Without the light, the sensors look the same all the time.
        for (IEnumerator scrub = Scrub(1,"fireworks",""); scrub.MoveNext();) yield return null;
        MajdataAutoplay.Press last = ViewerAutoplay.Plan.Presses.First(p => MajdataSlidePath.Sensors[p.Sensor] != "C" && ViewerAutoplay.Plan.Presses.All(other => other.From > p.To + 0.4f || other.From < p.To - 0.05f && (other == p || other.Sensor != p.Sensor || other.To < p.To - 0.5f)));
        float[] middle = MajdataSlidePath.Position(MajdataSlidePath.Sensors[last.Sensor]);
        foreach (bool lights in new[] {true,false})
        {
            List<float> light = new List<float>();
            foreach (float after in new[] {-0.02f,0.1f,0.2f,0.35f})
            {
                for (IEnumerator scrub = Scrub((float)last.To + after,"fireworks",",\"backgroundCover\":1,\"showSensors\":true" + (lights ? "" : ",\"lightSensors\":false")); scrub.MoveNext();) yield return null;
                Freeze();
                foreach (Renderer other in UnityEngine.Object.FindObjectsOfType<Renderer>()) if (other.name != "Sensor" && other.name != "BackgroundCover") other.forceRenderingOff = true;
                yield return null;
                Window = new RenderTexture(720,720,24);
                yield return null;
                Color32[] picture = Render(720,720,"sensors-" + lights + after);
                int x = (int)(359.5f + middle[0] / 0.015f), y = (int)(359.5f + middle[1] / 0.015f);
                light.Add(Enumerable.Range(0,100).Average(i => (float)picture[(y - 5 + i / 10) * 720 + x - 5 + i % 10].b));
                foreach (Renderer other in UnityEngine.Object.FindObjectsOfType<Renderer>()) other.forceRenderingOff = false;
            }
            string what = MajdataSlidePath.Sensors[last.Sensor] + " at " + last.To + ": " + string.Join(" ",light.Select(b => b.ToString("0")).ToArray());
            Check(lights ? light[0] > light[1] + 8 && light[1] > light[2] + 8 && light[2] > light[3] + 8 : light.Max() - light.Min() < 3,"The light of a sensor fades out, lights: " + lights + ", " + what);
        }
        for (int i = 0; i < 3; i++)
        {
            int again = i;
            Check(pictures[i].Where((pixel,p) => Mathf.Abs(pixel.r - pictures[again + 3][p].r) > 8).Count() > 5000,"The sensors can be seen");
            Check(pictures[i].Where((pixel,p) => Mathf.Abs(pixel.r - pictures[again + 6][p].r) + Mathf.Abs(pixel.b - pictures[again + 6][p].b) > 60).Count() < 50,"Without the sensors the picture is as before");
        }
    }

    // Stop right after Play arrives while the notes load.
    private static IEnumerator CheckEarlyStop()
    {
        for (int i = 0; i < 5; i++)
        {
            GameObject before = GameObject.Find("Background");
            string play = "{\"control\":0,\"jsonPath\":\"" + Path.Combine(Directory,"sensors","chart.json").Replace('\\','/') + "\",\"startAt\":" + DateTime.Now.Ticks + ",\"startTime\":0,\"audioSpeed\":1,\"noteSpeed\":7,\"touchSpeed\":7}";
            Task both = Task.Run(() => { new WebClient().UploadString("http://localhost:8013/",play); new WebClient().UploadString("http://localhost:8013/","{\"control\":1}"); });
            while (!both.IsCompleted) yield return null;
            for (int k = 0; k < 20; k++) yield return null;
            Check(before == null && !GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>().isStart,"Stop right after Play stops");
        }
    }

    // Notes that are not due yet are switched off in a play. Every picture must still be complete.
    private static IEnumerator CheckSleep()
    {
        Song = "scrub";
        Smooth = true;
        int sync = QualitySettings.vSyncCount;
        foreach (float from in new[] {0f,11f,30f})
        {
            for (IEnumerator play = Play("0",Song,",\"startTime\":" + from); play.MoveNext();) yield return null;
            int sleeping = GameObject.Find("Notes").transform.Cast<Transform>().Count(note => !note.gameObject.activeSelf && note.GetComponent<SlideDrop>() == null && note.GetComponent<WifiDrop>() == null && note.GetComponent<NoteDrop>() != null);
            Check(sleeping > (from > 20 ? 5 : 20),"Notes that are not due sleep after a start at " + from + ": " + sleeping);
            foreach (float wait in new[] {1.3f,2.2f,1.1f})
            {
                for (float until = Now() + wait; Now() < until;) yield return null;
                Check(UnityEngine.Rendering.OnDemandRendering.renderFrameInterval == 1 && QualitySettings.vSyncCount == sync,"A play draws every picture");
                for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
                Freeze();
                yield return null;
                List<Shape> played = Shapes();
                float time = Now();
                for (float until = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < until;) yield return null;
                bool glows = GameObject.Find("Notes").GetComponentsInChildren<Animator>().Any(a => a.enabled) || GameObject.Find("Notes").GetComponentInChildren<ParticleSystem>() != null;
                Check(UnityEngine.Rendering.OnDemandRendering.renderFrameInterval == (glows ? 1 : 10) && QualitySettings.vSyncCount == (glows ? sync : 0),"A paused play rests unless a note glows: " + glows);
                if (wait != 1.1f)
                {
                    for (IEnumerator resume = Send("4",",\"startTime\":" + time.ToString("R",System.Globalization.CultureInfo.InvariantCulture)); resume.MoveNext();) yield return null;
                    foreach (Animator animator in GameObject.Find("Notes").GetComponentsInChildren<Animator>()) animator.speed = 1;
                    continue;
                }
                for (IEnumerator scrub = Scrub(time); scrub.MoveNext();) yield return null;
                Check(UnityEngine.Rendering.OnDemandRendering.renderFrameInterval == 1 && QualitySettings.vSyncCount == sync,"Scrolling wakes the viewer");
                Freeze();
                yield return null;
                Compare(played,Shapes(),"A play from " + from + " to " + time);
            }
        }
    }

    // The glow of a held note goes on in a paused play. Six pictures a second would make it stutter.
    private static IEnumerator CheckHeldGlow()
    {
        int sync = QualitySettings.vSyncCount;
        Smooth = true;
        for (IEnumerator play = Play("0","touchholds",""); play.MoveNext();) yield return null;
        while (Now() < 2) yield return null;
        for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
        foreach (bool scrolled in new[] {false,true})
        {
            if (scrolled) for (IEnumerator scrub = Scrub(3,"touchholds"); scrub.MoveNext();) yield return null;
            for (float until = Time.realtimeSinceStartup + 2.5f; Time.realtimeSinceStartup < until;) yield return null;
            ParticleSystem glow = GameObject.Find("Notes").GetComponentInChildren<ParticleSystem>();
            Check(glow != null && glow.isPlaying,"A held touch hold glows in a paused play");
            Check(UnityEngine.Rendering.OnDemandRendering.renderFrameInterval == 1 && QualitySettings.vSyncCount == sync,"The viewer draws every picture of a glow, scrolled: " + scrolled);
        }
        for (IEnumerator play = Play("0","touchholds",",\"startTime\":12"); play.MoveNext();) yield return null;
        for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
        foreach (bool scrolled in new[] {false,true})
        {
            if (scrolled)
            {
                for (IEnumerator scrub = Scrub(20,"touchholds"); scrub.MoveNext();) yield return null;
                Check(UnityEngine.Rendering.OnDemandRendering.renderFrameInterval == 1 && QualitySettings.vSyncCount == sync,"Scrolling wakes a resting viewer");
            }
            for (float until = Time.realtimeSinceStartup + 2.5f; Time.realtimeSinceStartup < until;) yield return null;
            Check(UnityEngine.Rendering.OnDemandRendering.renderFrameInterval == 10 && QualitySettings.vSyncCount == 0,"The viewer rests without a glow, scrolled: " + scrolled);
        }
    }

    private static IEnumerator CheckVideoSetting()
    {
        const string dims = ",\"comboStatusType\":0,\"backgroundCover\":0.2,\"backgroundCoverOutside\":0.6,\"videoFillsWindow\":true,\"videoOnlyWhenRecording\":true";
        string shown = dims.Replace("Recording\":true","Recording\":false");
        for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
        for (IEnumerator play = Send("0",",\"jsonPath\":\"" + Path.Combine(Directory,"both","chart.json").Replace('\\','/') + "\"" + dims); play.MoveNext();) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        VideoPlayer video = GameObject.Find("Background").GetComponent<VideoPlayer>();
        Check(!video.isPlaying && !video.isPrepared,"A normal play does not open the video");
        for (IEnumerator window = CheckWindow("hidden-play",1280,720,0.75f,true,0.2f,0.6f); window.MoveNext();) yield return null;
        for (IEnumerator pause = Send("3"); pause.MoveNext();) yield return null;
        for (IEnumerator resume = Send("4"); resume.MoveNext();) yield return null;
        for (IEnumerator window = CheckWindow("hidden-resumed",1280,720,0.75f,true,0.2f,0.6f); window.MoveNext();) yield return null;
        // Changing the setting while scrolling the same song.
        foreach (string settings in new[] {dims,shown,dims})
        {
            for (IEnumerator scrub = Scrub(10,"both",settings); scrub.MoveNext();) yield return null;
            for (float limit = Time.realtimeSinceStartup + 1; Time.realtimeSinceStartup < limit;) yield return null;
            for (IEnumerator window = CheckWindow("hidden-scrub",1280,720,settings == dims ? 0.75f : 16f / 9,true,0.2f,0.6f); window.MoveNext();) yield return null;
        }
        for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
        for (IEnumerator play = Play("2","both",dims + ",\"startAt\":" + DateTime.Now.AddSeconds(5).Ticks); play.MoveNext();) yield return null;
        while (GameObject.Find("Background").GetComponent<VideoPlayer>().frame < 5) yield return null;
        for (int i = 0; i < 30; i++) yield return null;
        for (IEnumerator window = CheckWindow("recording-video",1280,720,16f / 9,true,0.2f,0.6f); window.MoveNext();) yield return null;
        // Scrolling again after the scene was loaded again uses the kept cover.
        for (IEnumerator stop = Stopped(); stop.MoveNext();) yield return null;
        for (IEnumerator scrub = Scrub(10,"both",dims); scrub.MoveNext();) yield return null;
        for (IEnumerator window = CheckWindow("kept-cover",1280,720,0.75f,true,0.2f,0.6f); window.MoveNext();) yield return null;
    }

    private static IEnumerator CheckBackground()
    {
        foreach (IEnumerator step in BackgroundSteps())
            while (step.MoveNext()) yield return null;
    }

    public static void Tick()
    {
        if (Directory == null) return;
        try
        {
            Frame++;
            if (Phase == 0 && Frame > 20 && Only != "")
            {
                Background = CheckBackground();
                Phase = 50;
            }
            else if (Phase == 0 && Frame > 20)
            {
                Clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
                Loader = GameObject.Find("DataLoader").GetComponent<JsonDataLoader>();
                Loader.smoothSlideAnime = Run == 0;
                Clock.isStart = false;
                Clock.AudioTime = 0;
                Hits.Clear();
                TouchHits = TouchHoldHits = 0;
                Loader.LoadJson(File.ReadAllText(Path.Combine(Directory,"chart.json")),0);
                Phase = 1;
                return;
            }
            if (Phase == 1 && Frame > 25)
            {
                NoteDrop[] notes = Notes();
                Check(notes.Length >= 19,"All mine and normal chart objects load");
                Check(notes.OfType<TapDrop>().Count(MajdataMineRuntime.IsMine) == 3,"Mine taps and forced stars are recognized");
                Check(notes.OfType<HoldDrop>().Count(MajdataMineRuntime.IsMine) == 2,"Mine holds are recognized");
                Check(notes.OfType<TouchDrop>().Count(MajdataMineRuntime.IsMine) == 2,"Mine touches are recognized");
                Check(notes.OfType<TouchHoldDrop>().Count(MajdataMineRuntime.IsMine) == 2,"Mine touch holds are recognized");
                Check(notes.OfType<StarDrop>().Count(MajdataMineRuntime.IsMine) >= 3,"Mine slide heads are recognized");
                Check(notes.OfType<SlideDrop>().Count(MajdataMineRuntime.IsMine) >= 3,"Mine slide chains are recognized");
                Check(notes.OfType<WifiDrop>().Count(MajdataMineRuntime.IsMine) == 1,"Mine wifi is recognized");
                NoteDrop[] layered = notes.Where(n => !(n is SlideDrop) && !(n is WifiDrop)).ToArray();
                Check(layered.All(a => layered.All(b => a.time >= b.time || a.noteSortOrder > b.noteSortOrder)),"Earlier notes lie on top of later ones");
                foreach (TapDrop tap in notes.OfType<TapDrop>().Where(MajdataMineRuntime.IsMine))
                {
                    Check(tap.GetComponent<SpriteRenderer>().sprite.name.Contains("mine"),"Mine tap uses the mine sprite");
                    Check(tap.tapLine.GetComponent<SpriteRenderer>().sprite.name == "Mine","Mine tap uses the mine guide");
                    Check(!tap.isEX && !tap.isBreak,"Mine has no EX or break shine");
                }
                foreach (HoldDrop hold in notes.OfType<HoldDrop>().Where(MajdataMineRuntime.IsMine))
                    Check(hold.GetComponent<SpriteRenderer>().sprite.name.Contains("mine"),"Mine hold uses the mine sprite");
                // Only mine tracing is under test in stepped mode; avoid the original normal-slide seek bug.
                foreach (SlideDrop slide in notes.OfType<SlideDrop>().Where(n => !MajdataMineRuntime.IsMine(n))) slide.smoothSlideAnime = true;
                Check(!GameObject.Find("ErrText").GetComponent<Text>().text.Contains("Exception"),"Loader has no chart exceptions");
                if (Run == 2) { Phase = 15; At(12f); }
                else At(1.9f);
            }
            else if (Phase == 2 && Frame > CompleteAt)
            {
                if (Run == 0 && Environment.GetEnvironmentVariable("MAJDATA_MINE_CAPTURE") == "1")
                    Capture();
                At(2.2f);
            }
            else if (Phase == 3 && Frame > CompleteAt)
            {
                NoteDrop[] notes = Notes();
                Check(!notes.OfType<TapDrop>().Any(n => MajdataMineRuntime.IsMine(n) && n.time == 2),"Mine taps expire at their timestamp");
                Check(Hits.Count(h => h == "1n") == 1 && Hits.Count(h => h == "2n") == 1 && Hits.Count(h => h == "3n") == 1,"Mine tap, mine with b, and forced star call the normal hit effect once");
                Check(new[] {1,2,3}.All(HasEffect) && Private<GameObject[]>(GameObject.Find("NoteEffects").GetComponent<NoteEffectManager>(),"tapEffects").All(effect => !effect.activeSelf),"Notes end with the effect of a touch");
                foreach (HoldDrop hold in notes.OfType<HoldDrop>().Where(MajdataMineRuntime.IsMine))
                    Check(hold.holdEffect.activeSelf,"Mine holds show the normal hold glow");
                At(2.7f);
            }
            else if (Phase == 4 && Frame > CompleteAt)
            {
                Check(TouchHits == 1,"Mine touch creates the ordinary touch hit effect");
                foreach (HoldDrop hold in Notes().OfType<HoldDrop>().Where(MajdataMineRuntime.IsMine))
                    Check(hold.GetComponent<SpriteRenderer>().sprite.name.Contains("mine"),"Hold shine preserves the mine sprite");
                Check(Notes().OfType<TouchHoldDrop>().Any(n => MajdataMineRuntime.IsMine(n) && n.holdEffect.activeSelf),"Mine touch hold shows the normal holding effect");
                At(3.7f);
            }
            else if (Phase == 5 && Frame > CompleteAt)
            {
                NoteDrop[] notes = Notes();
                Check(!notes.OfType<HoldDrop>().Any(MajdataMineRuntime.IsMine),"Mine holds expire at their end");
                Check(Hits.Count(h => h == "3n") == 2 && Hits.Count(h => h == "4n") == 1,"Mine holds, also with b, play their normal completion effects once");
                Check(TouchHoldHits == 1,"Mine touch hold creates the ordinary completion effect");
                FirstSlide = notes.OfType<SlideDrop>().First(n => MajdataMineRuntime.IsMine(n) && n.time < 4);
                CheckTracing(FirstSlide);
                SlideJudgment = Private<GameObject>(FirstSlide,"slideOK");
                Check(!SlideJudgment.activeSelf,"Mine slide judgment waits for completion");
                At(4.2f);
            }
            else if (Phase == 6 && Frame > CompleteAt)
            {
                Check(FirstSlide == null && SlideJudgment != null && SlideJudgment.activeSelf,"Mine slide completes with the ordinary slide judgment");
                At(4.7f);
            }
            else if (Phase == 7 && Frame > CompleteAt)
            {
                CheckTracing(Notes().OfType<SlideDrop>().First(n => MajdataMineRuntime.IsMine(n) && n.time < 5));
                At(5.7f);
            }
            else if (Phase == 8 && Frame > CompleteAt)
            {
                ChainFirst = Notes().OfType<SlideDrop>().Where(MajdataMineRuntime.IsMine).OrderBy(n => n.time).First();
                ChainLast = Notes().OfType<SlideDrop>().Where(MajdataMineRuntime.IsMine).OrderBy(n => n.time).Last();
                At(6.7f);
            }
            else if (Phase == 9 && Frame > CompleteAt)
            {
                CheckTracing(ChainFirst);
                int firstStar = ChainFirst.star_slide.GetComponent<SpriteRenderer>().sortingOrder, lastStar = ChainLast.star_slide.GetComponent<SpriteRenderer>().sortingOrder;
                // A chain is built from its end, so its first segment lies on top.
                Check(2 < lastStar && ChainFirst.sortIndex - ChainLast.sortIndex == firstStar - lastStar && lastStar < firstStar,"Moving stars lie in the order of their slides, above the notes");
                BeforeChainCount = GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>().slideCount;
                Check(Private<List<GameObject>>(ChainLast,"slideBars").All(bar => bar.activeSelf),"Later chain segments stay visible before their turn");
                At(7.2f);
            }
            else if (Phase == 10 && Frame > CompleteAt)
            {
                Check(ChainFirst == null && ChainLast != null,"Completed mine chain segments disappear at their own ends");
                CheckTracing(ChainLast);
                Check(GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>().slideCount == BeforeChainCount,"Intermediate chain segments do not add another slide count");
                ChainJudgment = Private<GameObject>(ChainLast,"slideOK");
                At(7.7f);
            }
            else if (Phase == 11 && Frame > CompleteAt)
            {
                Check(ChainLast == null && ChainJudgment != null && ChainJudgment.activeSelf,"Mine chain ends with one normal slide judgment");
                Check(GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>().slideCount == BeforeChainCount + 1,"Mine chain counts once at its final segment");
                At(8.3f);
            }
            else if (Phase == 12 && Frame > CompleteAt)
            {
                Check(TouchHits == 2,"Another mine touch also creates the ordinary touch effect after a seek");
                At(8.7f);
            }
            else if (Phase == 13 && Frame > CompleteAt)
            {
                Wifi = Notes().OfType<WifiDrop>().Single(MajdataMineRuntime.IsMine);
                CheckTracing(Wifi);
                Check(Private<GameObject[]>(Wifi,"star_slide").All(star => star.activeSelf && star.GetComponent<SpriteRenderer>().sprite.name.Contains("mine")),"Wifi traces with three mine stars");
                WifiJudgment = Private<GameObject>(Wifi,"slideOK");
                At(9.2f);
            }
            else if (Phase == 14 && Frame > CompleteAt)
            {
                Check(Wifi == null && WifiJudgment != null && WifiJudgment.activeSelf,"Mine wifi completes with the normal judgment");
                Check(TouchHoldHits == 2,"Another mine touch hold creates the ordinary completion effect");
                Phase = 15;
                At(12f);
            }
            else if (Phase == 16 && Frame > CompleteAt)
            {
                NoteDrop[] notes = Notes();
                Check(!notes.Any(MajdataMineRuntime.IsMine),"All mine objects clean up after their ends");
                ObjectCounter counter = GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>();
                Check(counter.tapCount == counter.tapSum && counter.holdCount == counter.holdSum && counter.slideCount == counter.slideSum && counter.breakCount == counter.breakSum && counter.touchCount == counter.touchSum,"Mine counts equal chart totals");
                if (++Run < 3)
                {
                    Phase = 0;
                    return;
                }
                Result = " Unity viewer checks (normal visual effects, smooth/stepped slide and wifi tracing, chain completion, forward seek); TAP=" + counter.tapCount + "/" + counter.tapSum + ", HOLD=" + counter.holdCount + "/" + counter.holdSum + ", SLIDE=" + counter.slideCount + "/" + counter.slideSum + ", TOUCH=" + counter.touchCount + "/" + counter.touchSum + ", BREAK=" + counter.breakCount + "/" + counter.breakSum;
                Phase = 50;
                if (Environment.GetEnvironmentVariable("MAJDATA_MINE_CAPTURE") == "1") Background = CheckBackground();
            }
            else if (Phase == 50)
            {
                // Stop reloads the scene and its camera.
                if (Window != null) Camera.main.targetTexture = Window;
                if (Background != null && Background.MoveNext()) return;
                File.WriteAllText(Path.Combine(Directory,"result.txt"),"PASS: " + Checks + Result + (Background != null ? "; window background, dimming and text outline; late opening; scrubbing" : ""));
                Phase = 99;
                Application.Quit();
            }
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(Directory,"result.txt"),"FAIL at run " + Run + " phase " + Phase + ": " + error);
            Phase = 99;
            Application.Quit();
        }
    }
}
