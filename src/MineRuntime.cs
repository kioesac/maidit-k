// SPDX-License-Identifier: GPL-3.0-or-later
// Mine note and break touch support for the supplied MajdataView build.
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

public static class MajdataMineRuntime
{
    private sealed class MineState
    {
        public bool IsBreak;
        public bool Completed;
    }

    private static readonly ConditionalWeakTable<NoteDrop, MineState> States =
        new ConditionalWeakTable<NoteDrop, MineState>();
    private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();
    private static AudioTimeProvider Clock;

    private static bool Flag(object note, string name)
    {
        FieldInfo field = note.GetType().GetField(name);
        return field != null && (bool)field.GetValue(note);
    }

    private static Sprite Skin(string name, bool hold = false)
    {
        Sprite sprite;
        if (Sprites.TryGetValue(name, out sprite)) return sprite;
        string path = Path.Combine(new DirectoryInfo(Application.dataPath).Parent.FullName, "Skin", name + ".png");
        sprite = hold
            ? SpriteLoader.LoadSpriteFromFile(path, new Vector4(0, 58, 0, 58))
            : SpriteLoader.LoadSpriteFromFile(path);
        sprite.name = name;
        Sprites[name] = sprite;
        return sprite;
    }

    private static void Register(NoteDrop drop, bool isBreak)
    {
        MineState state = new MineState { IsBreak = isBreak };
        States.Remove(drop);
        States.Add(drop, state);
    }

    public static void Configure(NoteDrop drop, object note)
    {
        if (!Flag(note, "isMine"))
        {
            if (Flag(note, "isBreak")) ConfigureBreakTouch(drop);
            return;
        }
        Register(drop, false);
        TapDrop tap = drop as TapDrop;
        if (tap != null)
        {
            tap.normalSpr = tap.eachSpr = tap.breakSpr = Skin(Flag(note, "isForceStar") ? "star_mine" : "tap_mine");
            tap.eachLine = tap.breakLine = Skin("Mine");
            tap.isBreak = tap.isEX = tap.isEach = false;
            return;
        }
        HoldDrop hold = drop as HoldDrop;
        if (hold != null)
        {
            hold.tapSpr = hold.eachSpr = hold.breakSpr = Skin("hold_mine", true);
            hold.eachLine = hold.breakLine = Skin("Mine");
            hold.holdEachEnd = hold.holdBreakEnd = Skin("Hold_Mine_End");
            hold.isBreak = hold.isEX = false;
            // Select the guide/end sprites without the normal each-note appearance.
            hold.isEach = true;
            return;
        }
        TouchDrop touch = drop as TouchDrop;
        if (touch != null)
        {
            touch.fanNormalSprite = touch.fanEachSprite = Skin("touch_mine");
            touch.pointNormalSprite = touch.pointEachSprite = Skin("touch_point_mine");
            touch.multTouchNormalSprite = touch.multTouchEachSprite = new[] { Skin("touch_mine_border_2"), Skin("touch_mine_border_3") };
            return;
        }
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        if (touchHold != null)
        {
            for (int i = 0; i < 4; i++) touchHold.TouchHoldSprite[i] = Skin("touchhold_mine_" + i);
            touchHold.TouchHoldSprite[4] = Skin("touchhold_mine_border");
            touchHold.TouchPointSprite = touchHold.TouchPointEachSprite = Skin("touch_point_mine");
        }
    }

    // Majdata draws and plays break touches like ordinary ones, but has them as breaks in the total.
    private static void ConfigureBreakTouch(NoteDrop drop)
    {
        TouchDrop touch = drop as TouchDrop;
        if (touch != null)
        {
            Register(drop, true);
            touch.fanNormalSprite = touch.fanEachSprite = Skin("touch_break");
            touch.pointNormalSprite = touch.pointEachSprite = Skin("touch_break_point");
            touch.multTouchNormalSprite = touch.multTouchEachSprite = new[] { Skin("touch_break_border_2"), Skin("touch_break_border_3") };
        }
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        if (touchHold != null)
        {
            Register(drop, true);
            for (int i = 0; i < 4; i++) touchHold.TouchHoldSprite[i] = Skin("touchhold_break");
            touchHold.TouchHoldSprite[4] = Skin("touchhold_break_border");
            touchHold.TouchPointSprite = touchHold.TouchPointEachSprite = Skin("touch_break_point");
        }
    }

    public static void ConfigureSlide(StarDrop head, NoteDrop path, object note)
    {
        if (Flag(note, "isMine"))
        {
            Register(head, false);
            head.tapSpr = head.eachSpr = head.breakSpr = Skin("star_mine");
            head.tapSpr_Double = head.eachSpr_Double = head.breakSpr_Double = Skin("star_mine_double");
            head.eachLine = head.breakLine = Skin("Mine");
            head.isBreak = head.isEX = head.isEach = false;
        }
        if (!Flag(note, "isSlideMine")) return;
        Register(path, false);
        SlideDrop slide = path as SlideDrop;
        if (slide != null)
        {
            slide.spriteNormal = slide.spriteEach = slide.spriteBreak = Skin("slide_mine");
            slide.star_slide.GetComponent<SpriteRenderer>().sprite = Skin("star_mine");
            slide.isBreak = slide.isEach = false;
            return;
        }
        WifiDrop wifi = path as WifiDrop;
        if (wifi != null)
        {
            wifi.normalStar = wifi.eachStar = wifi.breakStar = Skin("star_mine");
            for (int i = 0; i < 11; i++) wifi.normalSlide[i] = wifi.eachSlide[i] = wifi.breakSlide[i] = Skin("wifi_mine_" + i);
            wifi.isBreak = wifi.isEach = false;
        }
    }

    private static T Private<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    }

    private static void PlayHit(int position)
    {
        GameObject.Find("NoteEffects").GetComponent<NoteEffectManager>().PlayEffect(position, false);
    }

    private static void PlayTouchEffect(NoteDrop drop, GameObject tapEffect, bool isFirework)
    {
        UnityEngine.Object.Instantiate(tapEffect, drop.transform.position, drop.transform.rotation);
        if (!isFirework) return;
        GameObject firework = GameObject.Find("FireworkEffect");
        firework.GetComponent<Animator>().SetTrigger("Fire");
        firework.transform.position = drop.transform.position;
    }

    // All moving stars share one layer, so overlapping ones cover each other at random; follow the order of
    // their slides instead. Slides count up from -10000, and the other notes use layers up to 2.
    private static void LayerStar(GameObject star, int slideLayer)
    {
        star.GetComponent<SpriteRenderer>().sortingOrder = Mathf.Min(slideLayer + 10003, short.MaxValue);
    }

    public static void AfterStart(NoteDrop drop)
    {
        // Every touch hold has a mask for its timer ring, which would also hide the rings next to it.
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        if (touchHold != null) ViewerBackground.Limit(touchHold.mask, touchHold.fans[5].GetComponent<SpriteRenderer>());
        SlideDrop slide = drop as SlideDrop;
        if (slide != null)
        {
            LayerStar(slide.star_slide, slide.sortIndex);
            ViewerTouchSlide.AfterStart(slide);
        }
        WifiDrop wifi = drop as WifiDrop;
        // The next slide is 5 layers up, which leaves room to keep the three stars apart.
        if (wifi != null) for (int i = 0; i < 3; i++) LayerStar(Private<GameObject[]>(wifi, "star_slide")[i], wifi.sortIndex + i);
        MineState state;
        if (!States.TryGetValue(drop, out state)) return;
        TapDrop tap = drop as TapDrop;
        StarDrop star = drop as StarDrop;
        HoldDrop hold = drop as HoldDrop;
        GameObject line = tap != null ? tap.tapLine : star != null ? star.tapLine : hold != null ? hold.tapLine : null;
        if (line != null) line.GetComponent<SpriteRenderer>().sprite = Skin("Mine");
        if (hold != null) Private<SpriteRenderer>(hold, "holdEndRender").sprite = Skin("Hold_Mine_End");
    }

    private static void Count(MineState state, string normal)
    {
        if (state.Completed) return;
        state.Completed = true;
        ObjectCounter counter = GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>();
        if (state.IsBreak) counter.breakCount++;
        else if (normal == "hold" || normal == "touchhold") counter.holdCount++;
        else if (normal == "slide") counter.slideCount++;
        else if (normal == "touch") counter.touchCount++;
        else counter.tapCount++;
    }

    // Notes switch their guide on while they are still small in the middle. After a start or a scroll into
    // the middle of a chart, notes that are already further out would never get theirs.
    private static bool MissedGuide(float time, float speed)
    {
        if (Clock == null) Clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        return speed > 0 && (Clock.AudioTime - time) * speed + 4.8f >= 1.225f;
    }

    private static void ShowGuide(NoteDrop drop)
    {
        TapDrop tap = drop as TapDrop;
        StarDrop star = drop as StarDrop;
        HoldDrop hold = drop as HoldDrop;
        GameObject line = tap != null ? tap.tapLine : star != null && !star.isNoHead ? star.tapLine : hold != null ? hold.tapLine : null;
        if (line == null || line.activeSelf) return;
        if (MissedGuide(drop.time, tap != null ? tap.speed : star != null ? star.speed : hold.speed)) line.SetActive(true);
    }

    public static void ShowEachLine(EachLineDrop line)
    {
        if (MissedGuide(line.time, line.speed)) line.GetComponent<SpriteRenderer>().forceRenderingOff = false;
    }

    public static bool BeforeUpdate(NoteDrop drop)
    {
        ShowGuide(drop);
        MineState state;
        if (!States.TryGetValue(drop, out state)) return false;
        if (Clock == null) Clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        float elapsed = Clock.AudioTime - drop.time;
        TapDrop tap = drop as TapDrop;
        StarDrop star = drop as StarDrop;
        HoldDrop hold = drop as HoldDrop;
        if (tap != null || star != null)
        {
            if (elapsed <= 0) return false;
            if (star == null || !star.isNoHead)
            {
                PlayHit(star == null ? tap.startPosition : star.startPosition);
                Count(state, "tap");
            }
            if (star != null && !star.slide.activeSelf) star.slide.SetActive(true);
            UnityEngine.Object.Destroy(tap != null ? tap.tapLine : star.tapLine);
            UnityEngine.Object.Destroy(drop.gameObject);
            return true;
        }
        if (hold != null)
        {
            if (elapsed <= hold.LastFor) return false;
            PlayHit(hold.startPosition);
            Count(state, "hold");
            UnityEngine.Object.Destroy(hold.tapLine);
            UnityEngine.Object.Destroy(hold.holdEffect);
            UnityEngine.Object.Destroy(hold.gameObject);
            return true;
        }
        TouchDrop touch = drop as TouchDrop;
        if (touch != null)
        {
            if (elapsed <= 0.05f) return false;
            // A seek can skip the brief registration window entirely.
            if (Private<bool>(touch, "isStarted"))
                Private<MultTouchHandler>(touch, "multTouchHandler").cancelTouch(touch);
            PlayTouchEffect(touch, touch.tapEffect, touch.isFirework);
            Count(state, "touch");
            UnityEngine.Object.Destroy(touch.gameObject);
            return true;
        }
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        if (touchHold != null)
        {
            if (elapsed <= touchHold.LastFor) return false;
            PlayTouchEffect(touchHold, touchHold.tapEffect, touchHold.isFirework);
            Count(state, "touchhold");
            UnityEngine.Object.Destroy(touchHold.holdEffect);
            UnityEngine.Object.Destroy(touchHold.gameObject);
            return true;
        }
        SlideDrop slide = drop as SlideDrop;
        WifiDrop wifi = drop as WifiDrop;
        NoteLongDrop longNote = drop as NoteLongDrop;
        if (longNote != null && (slide != null || wifi != null))
        {
            float finish = drop.time + longNote.LastFor;
            if (Clock.AudioTime <= finish) return false;
            bool last = slide != null ? slide.isGroupPartEnd : wifi.isGroupPartEnd;
            if (last) Count(state, "slide");
            GameObject slideOk = Private<GameObject>(drop, "slideOK");
            if (last) slideOk.SetActive(true);
            else UnityEngine.Object.Destroy(slideOk);
            if (slide != null) UnityEngine.Object.Destroy(slide.star_slide);
            else foreach (GameObject movingStar in Private<GameObject[]>(wifi, "star_slide")) UnityEngine.Object.Destroy(movingStar);
            UnityEngine.Object.Destroy(drop.gameObject);
            return true;
        }
        return false;
    }

    public static bool IsMine(NoteDrop drop) { return States.TryGetValue(drop, out _); }

}
