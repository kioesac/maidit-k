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
                File.WriteAllText(Path.Combine(Directory,"result.txt"),"PASS: " + Checks + Result + (Background != null ? "; window background, dimming and text outline" : ""));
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
