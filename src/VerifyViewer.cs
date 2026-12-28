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
        Check(!GameObject.Find("ErrText").GetComponent<Text>().text.Contains("发现问题"),"Background chart loads without errors");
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
        Color32[] pixels = Render(1280,720,"intro-closed-" + hasVideo);
        Check(clock.AudioTime < -0.65f,"Closed intro is checked in time");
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

    private static IEnumerator Scrub(float time, string song = "scrub", string settings = ",\"backgroundCover\":0.4")
    {
        string body = "{\"control\":6,\"jsonPath\":\"" + Path.Combine(Directory,song,"chart.json").Replace('\\','/') + "\",\"startTime\":" + time.ToString("R",System.Globalization.CultureInfo.InvariantCulture) + ",\"audioSpeed\":1,\"noteSpeed\":7,\"touchSpeed\":7,\"comboStatusType\":1,\"smoothSlideAnime\":" + (Smooth ? "true" : "false") + settings + "}";
        Task<string> reply = Task.Run(() => new WebClient().UploadString("http://localhost:8013/",body));
        while (!reply.IsCompleted) yield return null;
        // This runs before the picture of this frame is made, so look at the next one.
        yield return null;
    }

    private static string Message() { return GameObject.Find("ErrText").GetComponent<Text>().text; }

    private static float Now() { return GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>().AudioTime; }

    private static int Objects()
    {
        return Resources.FindObjectsOfTypeAll<GameObject>().Length + Resources.FindObjectsOfTypeAll<Sprite>().Length + Resources.FindObjectsOfTypeAll<Texture2D>().Length + Resources.FindObjectsOfTypeAll<Material>().Length;
    }

    private static readonly float[] Stops = {0.4f,1.6f,1.95f,2.15f,2.4f,3.3f,3.75f,4.75f,5.6f,6.6f,7.45f,8.15f,8.8f,11.7f,12.02f,12.12f,12.35f,12.7f,13.75f,14.9f,15.6f,15.96f,17.3f,18.1f,18.9f,20.3f,21.95f,22.5f,24.6f,25.7f,28.7f,30.8f,31.9f,32.5f,33.8f,36.8f,38.6f,41.2f,41.95f,42.2f,42.45f,42.6f,43.7f,46.7f,48.6f,53,54.02f,63};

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
        yield return CheckScrubStates();
        yield return CheckScrubVideo();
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
        Loader.LoadJson(File.ReadAllText(Path.Combine(Directory,"scrub","chart.json")),0);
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
            pictures.Add(Render(720,720,"scrub-" + stop + "-played"));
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
            Color32[] picture = Render(720,720,"scrub-" + Stops[i] + "-scrubbed");
            int different = 0;
            for (int p = 0; p < picture.Length; p++) if (Mathf.Abs(picture[p].r - pictures[i][p].r) + Mathf.Abs(picture[p].g - pictures[i][p].g) + Mathf.Abs(picture[p].b - pictures[i][p].b) > 60) different++;
            Worst = Mathf.Max(Worst,different);
            if (different > 0) Debug.Log("Picture " + times[i] + ": " + different + " pixels differ");
            // A star head up to one frame off in its turn, see Shapes, makes 2600.
            Check(different < 3000,name + " looks like a paused play, " + different + " pixels differ");
            Check(!Message().Contains("\u53D1\u73B0"),name + " loads without errors");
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
        Check(Message() != "" && Notes().OfType<TapDrop>().Count() == 1,"A chart with an error shows its other notes");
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
            for (int i = 0; i < 60; i++)
            {
                for (IEnumerator scrub = Scrub(5 + i * 0.05f,"both",settings); scrub.MoveNext();) yield return null;
                Check(video.frame == before,"The video rests while the chart scrolls");
            }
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
            if (Phase == 0 && Frame > 20)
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
                Check(notes.OfType<TouchDrop>().Count(MajdataMineRuntime.IsMine) == 2,"Mine touch and break mine touch are recognized");
                Check(notes.OfType<TouchHoldDrop>().Count(MajdataMineRuntime.IsMine) == 2,"Mine touch hold and break mine touch hold are recognized");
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
                Check(Hits.Count(h => h == "1n") == 1 && Hits.Count(h => h == "2b") == 1 && Hits.Count(h => h == "3n") == 1,"Mine tap, break tap, and forced star call the normal hit effect once");
                Check(Private<GameObject[]>(GameObject.Find("NoteEffects").GetComponent<NoteEffectManager>(),"tapEffects").Any(effect => effect.activeSelf),"Normal hit effect objects activate for mines");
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
                Check(Hits.Count(h => h == "3n") == 2 && Hits.Count(h => h == "4b") == 1,"Mine hold and break hold play their normal completion effects once");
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
                Check(TouchHits == 2,"Break mine touch also creates the ordinary touch effect after a seek");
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
                Check(TouchHoldHits == 2,"Break mine touch hold creates the ordinary completion effect");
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
