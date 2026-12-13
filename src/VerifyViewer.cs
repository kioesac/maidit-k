// SPDX-License-Identifier: GPL-3.0-or-later
// Runs only in a temporary verification copy of the player.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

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
                File.WriteAllText(Path.Combine(Directory,"result.txt"),"PASS: " + Checks + " Unity viewer checks (normal visual effects, smooth/stepped slide and wifi tracing, chain completion, forward seek); TAP=" + counter.tapCount + "/" + counter.tapSum + ", HOLD=" + counter.holdCount + "/" + counter.holdSum + ", SLIDE=" + counter.slideCount + "/" + counter.slideSum + ", TOUCH=" + counter.touchCount + "/" + counter.touchSum + ", BREAK=" + counter.breakCount + "/" + counter.breakSum);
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
